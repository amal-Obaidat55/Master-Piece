using System.Net.Http.Headers;
using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.RegularExpressions;
using SpeakUp.Localization;

namespace SpeakUp.Ai;

public sealed partial class LocalTranscription(HttpClient http, IConfiguration configuration, IHostEnvironment environment, ILogger<LocalTranscription> logger)
{
    private readonly Uri? endpoint = ParseEndpoint(configuration["Whisper:Endpoint"]);
    private readonly string executable = configuration["Whisper:Executable"] ?? Path.Combine(environment.ContentRootPath,
        ".venv", "whisper", "Release", OperatingSystem.IsWindows() ? "whisper-cli.exe" : "whisper-cli");
    private readonly string model = configuration["Whisper:Model"] ?? DefaultModel(environment.ContentRootPath);
    private readonly string? arabicModel = configuration["Whisper:ArabicModel"] ?? configuration["Whisper:Model"] ?? ArabicModel(environment.ContentRootPath);
    public bool Enabled => endpoint is not null || File.Exists(executable) && (File.Exists(model) || File.Exists(arabicModel));

    public async Task<string?> Transcribe(byte[] audio, string mediaType, string? language, CancellationToken token,
        string? question, bool preview)
    {
        if (mediaType != "audio/wav") return null;
        var languageCode = language?.Split('-', 2)[0].ToLowerInvariant();
        languageCode = languageCode is "ar" or "en" ? languageCode : "auto";
        if (!HasAudibleSpeech(audio)) return null;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(preview ? 12 : languageCode == "ar" ? 105 : 60));
        var prompt = languageCode == "ar" ? ArabicPrompt(question) : null;
        if (endpoint is null)
        {
            if (!Enabled) return null;
            var selectedModel = languageCode == "ar" && !preview && File.Exists(arabicModel) ? arabicModel! : model;
            if (!File.Exists(selectedModel)) return null;
            var transcript = await TranscribeFile(audio, languageCode, prompt, selectedModel, preview, token, deadline.Token);
            if (Finish(transcript) is { } accepted) return accepted;
            if (selectedModel != model && File.Exists(model) && !deadline.IsCancellationRequested)
                transcript = await TranscribeFile(audio, languageCode, prompt, model, preview, token, deadline.Token);
            else return null;
            return Finish(transcript);
        }

        try
        {
            using var form = new MultipartFormDataContent();
            using var file = new ByteArrayContent(audio);
            file.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
            form.Add(file, "file", "answer.wav");
            form.Add(new StringContent("json"), "response_format");
            form.Add(new StringContent(languageCode), "language");
            if (prompt is not null) form.Add(new StringContent(prompt), "prompt");
            using var response = await http.PostAsync(endpoint, form, deadline.Token);
            response.EnsureSuccessStatusCode();
            using var json = await response.Content.ReadFromJsonAsync<JsonDocument>(deadline.Token);
            if (json is null || json.RootElement.ValueKind != JsonValueKind.Object ||
                !json.RootElement.TryGetProperty("text", out var property) || property.ValueKind != JsonValueKind.String) return null;
            var text = property.GetString()?.Trim();
            return Finish(text);
        }
        catch (OperationCanceledException)
        { if (!token.IsCancellationRequested && !preview) logger.LogWarning("Local audio transcription timed out."); }
        catch (Exception error) when (error is HttpRequestException or IOException or JsonException)
        { logger.LogWarning("Local audio transcription was unavailable."); }
        return null;

        string? Finish(string? transcript)
        {
            if (!KeepsSpokenLanguage(transcript, languageCode)) return null;
            if (languageCode == "ar" && question is { Length: > 0 })
                transcript = NormalizeSpokenTerms(transcript, question);
            return transcript[..Math.Min(transcript.Length, 12_000)];
        }
    }

    public static bool KeepsSpokenLanguage([NotNullWhen(true)] string? transcript, string? language) =>
        !string.IsNullOrWhiteSpace(transcript) &&
        (!UiLanguage.IsArabic(language) || UiLanguage.HasArabicLetters(transcript));

    private async Task<string?> TranscribeFile(byte[] audio, string language, string? prompt, string selectedModel, bool preview,
        CancellationToken request, CancellationToken deadline)
    {
        var directory = Directory.CreateTempSubdirectory("speakup-whisper-");
        var wave = Path.Combine(directory.FullName, "answer.wav");
        var result = Path.Combine(directory.FullName, "transcript");
        try
        {
            await File.WriteAllBytesAsync(wave, audio, deadline);
            var start = new ProcessStartInfo(Path.GetFullPath(executable))
            {
                WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(executable))!,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            var threads = language == "ar" && !preview ? Math.Clamp(Environment.ProcessorCount / 2, 2, 8).ToString() : "4";
            foreach (var arg in new[] { "-m", Path.GetFullPath(selectedModel), "-f", wave, "-l", language, "-ng", "-nt", "-np", "-sns", "-t", threads, "-oj", "-of", result })
                start.ArgumentList.Add(arg);
            if (preview)
            {
                start.ArgumentList.Add("-bs");
                start.ArgumentList.Add("1");
            }
            if (prompt is not null)
            {
                start.ArgumentList.Add("--prompt");
                start.ArgumentList.Add(prompt);
            }

            using var process = Process.Start(start);
            if (process is null) return null;
            var stdout = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
            var stderr = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
            try { await process.WaitForExitAsync(deadline); }
            finally
            {
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
                await Task.WhenAll(stdout, stderr);
            }
            if (process.ExitCode != 0 || !File.Exists(result + ".json")) return null;
            await using var file = File.OpenRead(result + ".json");
            using var response = await JsonDocument.ParseAsync(file, cancellationToken: deadline);
            if (!response.RootElement.TryGetProperty("transcription", out var segments) || segments.ValueKind != JsonValueKind.Array)
                return null;
            var transcript = string.Join(' ', segments.EnumerateArray().Select(segment =>
                segment.ValueKind == JsonValueKind.Object && segment.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String
                    ? text.GetString()?.Trim() : null)).Trim();
            return transcript.Length == 0 ? null : transcript[..Math.Min(12000, transcript.Length)];
        }
        catch (OperationCanceledException)
        {
            if (!request.IsCancellationRequested && !preview) logger.LogWarning("Local audio transcription timed out.");
        }
        catch (Exception error) when (error is Win32Exception or IOException or JsonException)
        {
            logger.LogWarning("Local audio transcription was unavailable ({ErrorType}).", error.GetType().Name);
        }
        finally
        {
            try
            {
                File.Delete(wave);
                File.Delete(result + ".json");
                directory.Delete();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning("Could not remove temporary transcription files ({ErrorType}).", error.GetType().Name);
            }
        }
        return null;
    }

    private static string? ArabicModel(string contentRoot)
    {
        var file = new FileInfo(Path.Combine(contentRoot, ".venv", "whisper", "ggml-large-v3-turbo-q5_0.bin"));
        return file.Exists && file.Length >= 500_000_000 ? file.FullName : null;
    }

    private static bool HasAudibleSpeech(ReadOnlySpan<byte> pcmWave)
    {
        if (pcmWave.Length <= 44 || !pcmWave[..4].SequenceEqual("RIFF"u8) || !pcmWave[36..40].SequenceEqual("data"u8)) return true;
        // Practice recordings are 16-bit mono PCM. Skip silence and single clicks without pushing the microphone level up.
        const int frameBytes = 640;
        var active = 0;
        for (var offset = 44; offset + frameBytes <= pcmWave.Length; offset += frameBytes)
        {
            long energy = 0;
            for (var sample = offset; sample < offset + frameBytes; sample += 2)
            {
                var value = BinaryPrimitives.ReadInt16LittleEndian(pcmWave[sample..]);
                energy += (long)value * value;
            }
            if (energy >= 320 * 32 * 32 && ++active >= 4) return true;
        }
        return false;
    }

    private static string DefaultModel(string contentRoot)
    {
        var directory = Path.Combine(contentRoot, ".venv", "whisper");
        var small = new FileInfo(Path.Combine(directory, "ggml-small-q5_1.bin"));
        return small.Exists && small.Length == 190_085_487 ? small.FullName : Path.Combine(directory, "ggml-base-q5_1.bin");
    }

    private static string? ArabicPrompt(string? question)
    {
        var terms = EnglishTerm().Matches(question ?? "").Select(match => match.Value.TrimEnd('.'))
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(8).ToArray();
        var guidance = "اكتب الكلام العربي المحكي بالعربية كما قيل، وباللهجة نفسها. لا تترجمه إلى الإنجليزية ولا تحوّله إلى الفصحى. احتفظ بالكلمات والأسماء التقنية التي نُطقت بالإنجليزية بحروف لاتينية.";
        return terms.Length == 0 ? guidance : $"{guidance} أسماء قد تظهر كما هي: {string.Join(", ", terms)}";
    }

    private static string NormalizeSpokenTerms(string transcript, string question) => SpokenArabicTechnicalTerm().Replace(transcript, match =>
    {
        var term = match.Groups["rest"].Success ? "REST API" : match.Groups["sharp"].Success ? "C#" :
            match.Groups["net"].Success ? ".NET" : "SQL";
        return question.Contains(term, StringComparison.OrdinalIgnoreCase) ? term : match.Value;
    });

    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?:(?<rest>ريست\s+[إأا]ي\s+بي\s+[إأا]ي|REST\s*API)|(?<sharp>سي\s+شارب)|(?<net>دوت\s+نت)|(?<sql>[إأا]س\s*(?:[إأا]ي|كيو)\s*(?:كيو\s*)?[إأا]ل|سيكوال))(?![\p{L}\p{N}])", RegexOptions.IgnoreCase)]
    private static partial Regex SpokenArabicTechnicalTerm();

    [GeneratedRegex(@"\.?[A-Za-z][A-Za-z0-9.+#_-]{0,24}")]
    private static partial Regex EnglishTerm();

    private static Uri? ParseEndpoint(string? value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        uri.IsLoopback && uri.Scheme is "http" or "https" && string.IsNullOrEmpty(uri.UserInfo) ? uri : null;
}
