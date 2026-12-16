using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SpeakUp.Localization;

namespace SpeakUp.Ai;

public sealed partial class EdgeTts(IConfiguration configuration, IHostEnvironment environment, ILogger<EdgeTts> logger)
{
    private const string SynthesizeQuestion = """
        import asyncio, json, sys, edge_tts

        async def synthesize(option):
            audio = bytearray()
            request = edge_tts.Communicate(option['text'], option['voice'], rate=option['rate'],
                                           connect_timeout=5, receive_timeout=8)
            async for chunk in request.stream():
                if chunk['type'] == 'audio':
                    audio.extend(chunk['data'])
            if not audio:
                raise RuntimeError('EmptyAudio')
            return audio

        async def main():
            for option in json.load(sys.stdin):
                try:
                    audio = await asyncio.wait_for(synthesize(option), timeout=9)
                    sys.stdout.buffer.write(audio)
                    return
                except Exception as error:
                    print(option['voice'] + ': ' + type(error).__name__, file=sys.stderr)
            sys.exit(1)

        asyncio.run(main())
        """;

    public async Task<byte[]?> Synthesize(string question, string? language, CancellationToken cancellationToken)
    {
        language = string.IsNullOrWhiteSpace(language) ? "en" : language;
        if (string.IsNullOrWhiteSpace(question) || cancellationToken.IsCancellationRequested) return null;
        var voices = SpeechOptions(question.Trim(), language);
        if (voices.Count == 0) return null;

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stopRegistration = deadline.Token.Register(() => stopped.TrySetResult());

        var localPython = Path.Combine(environment.ContentRootPath, ".venv",
            OperatingSystem.IsWindows() ? Path.Combine("Scripts", "python.exe") : Path.Combine("bin", "python"));
        var startInfo = new ProcessStartInfo(configuration["EdgeTts:Python"] ?? (File.Exists(localPython) ? localPython : "python"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false)
        };
        foreach (var argument in new[] { "-X", "utf8", "-c", SynthesizeQuestion })
            startInfo.ArgumentList.Add(argument);

        try
        {
            using var process = Process.Start(startInfo);
            if (process is null) return null;
            using var audio = new MemoryStream();
            var errors = process.StandardError.ReadToEndAsync();
            try
            {
                var render = Task.WhenAll(
                    process.StandardOutput.BaseStream.CopyToAsync(audio),
                    errors,
                    WriteInput(process.StandardInput, JsonSerializer.Serialize(voices, JsonSerializerOptions.Web)),
                    process.WaitForExitAsync());

                if (await Task.WhenAny(render, stopped.Task) != render)
                {
                    Stop(process);
                    try { await render; }
                    catch (IOException) { }
                    if (!cancellationToken.IsCancellationRequested) logger.LogWarning("Edge TTS timed out.");
                    return null;
                }

                await render;
                if (cancellationToken.IsCancellationRequested) return null;

                if (process.ExitCode == 0 && audio.Length > 0) return audio.ToArray();
                logger.LogWarning("Edge TTS produced no playable audio (exit code {ExitCode}): {Details}",
                    process.ExitCode, (await errors).Trim());
            }
            finally
            {
                Stop(process);
            }
        }
        catch (Exception error) when (error is Win32Exception or IOException)
        {
            logger.LogWarning("Edge TTS could not run Python ({ErrorType}).", error.GetType().Name);
        }

        return null;
    }

    private static void Stop(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
    }

    private static async Task WriteInput(StreamWriter input, string payload)
    {
        using (input)
            await input.WriteAsync(payload);
    }

    private IReadOnlyList<SpeechOption> SpeechOptions(string question, string language)
    {
        var normalized = language.ToLowerInvariant();
        var baseCode = normalized.Split('-', 2)[0];
        var voice = configuration[$"EdgeTts:Voices:{language}"] ?? configuration[$"EdgeTts:Voices:{baseCode}"] ?? (normalized switch
        {
            "ar-eg" => "ar-EG-SalmaNeural",
            "ar-sa" => "ar-SA-ZariyahNeural",
            "ar-ae" => "ar-AE-FatimaNeural",
            _ when baseCode == "ar" => "ar-SA-ZariyahNeural",
            _ when baseCode == "en" => "en-US-JennyNeural",
            _ => null
        });
        if (voice is null) return [];
        if (!UiLanguage.IsArabic(language)) return [new(question, voice, "+0%")];

        var prepared = SpokenTechnicalTerm().Replace(question, match => match.Value.ToLowerInvariant() switch
        {
            "c#" => "C sharp",
            "c++" => "C plus plus",
            "asp.net" => "A S P dot net",
            ".net" => "dot net",
            "node.js" => "Node JS",
            _ => match.Value
        });
        var bilingualVoice = configuration["EdgeTts:ArabicMixedVoice"] ?? "en-US-AvaMultilingualNeural";
        var backupBilingual = configuration["EdgeTts:ArabicMixedFallbackVoice"] ?? "en-US-EmmaMultilingualNeural";
        // One synthesis request for the entire utterance: multilingual voices switch languages internally.
        // Never split English terms into separate clips, which introduces gaps or stops playback.
        var selected = Regex.IsMatch(question, "[A-Za-z]")
            ? new[] { bilingualVoice, backupBilingual, voice }
            : new[] { voice, bilingualVoice, backupBilingual };
        return selected.Distinct(StringComparer.OrdinalIgnoreCase).Select(name => new SpeechOption(prepared, name, "-3%")).ToArray();
    }

    private sealed record SpeechOption(string Text, string Voice, string Rate);

    [GeneratedRegex(@"(?<![A-Za-z0-9.])(?:ASP\.NET|Node\.js|\.NET|C\+\+|C#)(?![A-Za-z0-9+#]|\.[A-Za-z])", RegexOptions.IgnoreCase)]
    private static partial Regex SpokenTechnicalTerm();
}
