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
            _ when baseCode == "ar" => "ar-EG-SalmaNeural",
            _ when baseCode == "en" => "en-US-JennyNeural",
            _ => null
        });
        if (voice is null) return [];
        if (!UiLanguage.IsArabic(language)) return [new(question, voice, "+0%")];

        var prepared = ArabicPronunciation(ArabicSpeechTashkeel.Apply(question));
        var bilingualVoice = configuration["EdgeTts:ArabicMixedVoice"] ?? "en-US-AvaMultilingualNeural";
        var backupBilingual = configuration["EdgeTts:ArabicMixedFallbackVoice"] ?? "en-US-EmmaMultilingualNeural";
        // A native Arabic voice reads the whole question; multilingual voices are English speakers whose Arabic is
        // much less clear, so they are only the fallback. Never split English terms into separate clips.
        var rate = configuration["EdgeTts:ArabicRate"] ?? "-6%";
        return new[] { voice, bilingualVoice, backupBilingual }.Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(name => new SpeechOption(prepared, name, rate)).ToArray();
    }

    // Arabic voices garble Latin technical terms, so the audio (not the text on screen) spells how they sound.
    private static readonly Dictionary<string, string> SpokenTerms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ASP.NET"] = "إيه إس بي دوت نت", [".NET"] = "دوت نت", ["Node.js"] = "نود جي إس", ["C#"] = "سي شارب",
        ["C++"] = "سي بلس بلس", ["JavaScript"] = "جافا سكريبت", ["TypeScript"] = "تايب سكريبت", ["Java"] = "جافا",
        ["Python"] = "بايثون", ["React"] = "رياكت", ["Angular"] = "أنجيولار", ["HTML"] = "إتش تي إم إل",
        ["CSS"] = "سي إس إس", ["SQL Server"] = "إس كيو إل سيرفر", ["SQL"] = "إس كيو إل", ["API"] = "إيه بي آي",
        ["APIs"] = "إيه بي آيز", ["REST"] = "ريست", ["JSON"] = "جيسون", ["HTTP"] = "إتش تي تي بي",
        ["HTTPS"] = "إتش تي تي بي إس", ["INNER JOIN"] = "إنَر جوين", ["LEFT JOIN"] = "لِفت جوين", ["JOIN"] = "جوين",
        ["SELECT"] = "سيلِكت", ["WHERE"] = "وير", ["GROUP BY"] = "جروب باي", ["ORDER BY"] = "أوردر باي",
        ["NULL"] = "نَل", ["Git"] = "غيت", ["GitHub"] = "غيت هَب", ["Docker"] = "دوكر", ["Azure"] = "آزور",
        ["Linux"] = "لينُكس", ["Excel"] = "إكسِل", ["Entity Framework"] = "إنتيتي فريم وورك",
        ["Framework"] = "فريم وورك", ["Frontend"] = "فرونت إند", ["Backend"] = "باك إند", ["Agile"] = "أجايل",
        ["Scrum"] = "سكرَم", ["STAR"] = "ستار"
    };

    private static readonly Regex SpokenTechnicalTerm = new(@"(?<![A-Za-z0-9.])(?:" +
        string.Join('|', SpokenTerms.Keys.OrderByDescending(term => term.Length).Select(term => Regex.Escape(term).Replace(@"\ ", @"\s+"))) +
        @")(?![A-Za-z0-9+#]|\.[A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly string[] LetterNames =
        "إيه بي سي دي إي إف جي إتش آي جيه كيه إل إم إن أو بي كيو آر إس تي يو في دبليو إكس واي زد".Split(' ');

    private static string ArabicPronunciation(string question)
    {
        var spoken = SpokenTechnicalTerm.Replace(question, match => SpokenTerms[Regex.Replace(match.Value, @"\s+", " ")]);
        // Any other short acronym is read letter by letter.
        return Acronym().Replace(spoken, match => string.Join(' ', match.Value.Select(letter => LetterNames[letter - 'A'])));
    }

    private sealed record SpeechOption(string Text, string Voice, string Rate);

    [GeneratedRegex(@"(?<![A-Za-z0-9.])[A-Z]{2,4}(?![A-Za-z0-9+#]|\.[A-Za-z])")]
    private static partial Regex Acronym();
}
