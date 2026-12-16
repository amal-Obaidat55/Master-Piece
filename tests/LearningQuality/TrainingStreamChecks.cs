using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Hosting.Internal;
using SpeakUp.Ai;
using SpeakUp.Controllers;
using SpeakUp.Models;

static class TrainingStreamChecks
{
    private static void Check(bool condition, string text)
    { if (!condition) throw new Exception(text); Console.WriteLine("PASS " + text); }

    public static async Task Run(string[] args)
    {
        if (Array.IndexOf(args, "--voice-review") is var audioIndex && audioIndex >= 0)
            await LiveVoice(args[audioIndex + 1]);
        if (!args.Contains("--stream")) return;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        using var memory = new MemoryCache(new MemoryCacheOptions());
        const string reference = "STAR answers explain the situation and responsibility, the candidate's individual action and an honest outcome. Interview practice uses real examples and realistic follow-up questions. Explain your own contribution without inventing achievements. Use brief and specific examples in interview answers.";
        var lesson = new TrainingLesson("Practise explaining your personal contribution.",
            "Explain your own responsibility, the action you took and an honest outcome from a real example.",
            ["State your responsibility in one sentence.", "Explain a concrete action and an honest outcome."],
            "Hypothetical example: I owned validation, added checks and confirmed the tests passed.",
            "An interviewer asks about a problem in a team project.", "Tell me about a problem you helped solve. What did you do and what happened?",
            [new(0, "State your responsibility"), new(0, "Explain your own action"), new(0, "Give an honest outcome")],
            "Interview practice uses real examples and realistic follow-up questions.");
        using var documents = new HttpClient(new FixtureHandler(_ => "<main>" + reference + "</main>", "text/html"));
        using var modelHandler = new GatedModelHandler(lesson);
        using var modelHttp = new HttpClient(modelHandler) { BaseAddress = new Uri("http://127.0.0.1:11434/") };
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["Ollama:InterviewModel"] = "test:4b", ["Whisper:Endpoint"] = "http://127.0.0.1/transcribe" }).Build();
        string spoken = "I don't know.";
        using var asr = new HttpClient(new FixtureHandler(_ => JsonSerializer.Serialize(new { text = spoken })));
        var model = new OllamaClient(modelHttp, config, NullLogger<OllamaClient>.Instance);
        var pages = new OfficialResourceService(documents, memory, NullLogger<OfficialResourceService>.Instance);
        var research = new TrainingResearchService(documents, pages, model, memory);
        var tutor = new TrainingTutorService(research, model, memory, NullLogger<TrainingTutorService>.Instance);
        var ai = new PracticeAi(new OpenAiClient(asr, config, NullLogger<OpenAiClient>.Instance), model,
            new LocalTranscription(asr, config, new HostingEnvironment { ContentRootPath = Environment.CurrentDirectory }, NullLogger<LocalTranscription>.Instance));
        var task = new TrainingItem(90, null, "Practise STAR answers", "Show your personal action and an honest result.", "Interview practice", null, "in_progress", "star", "en", "hr");
        var context = new TrainingTutorContext("Developer", "junior", "normal", "hr", null, null);
        var method = typeof(JobSeekerController).GetMethod("PrepareTrainingResponse", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var reviewMethod = typeof(JobSeekerController).GetMethod("ReviewTrainingResponse", BindingFlags.Instance | BindingFlags.NonPublic)!;
        TrainingTutorSession? reviewSession = null;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = [] });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddControllers();
        await using var app = builder.Build();
        app.MapPost("/{mode}", async (HttpContext http, string mode) => {
            http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "42"), new Claim(ClaimTypes.Role, "job_seeker")], "fixture"));
            var controller = new JobSeekerController(null!, null!, null!, null!, null!, ai, null!) { ControllerContext = new ControllerContext { HttpContext = http } };
            IActionResult result;
            if (mode.StartsWith("voice"))
            {
                var form = await http.Request.ReadFormAsync(http.RequestAborted);
                result = await (Task<IActionResult>)reviewMethod.Invoke(controller,
                    [task, reviewSession!, reviewSession!.Round, "Client text must not replace the audio transcript.", form.Files[0], tutor, http.RequestAborted])!;
            }
            else result = await (Task<IActionResult>)method.Invoke(controller,
                [mode == "failed" ? task with { Id = 91 } : task, context, tutor, http.RequestAborted])!;
            await result.ExecuteResultAsync(new ActionContext(http, new RouteData(), new ActionDescriptor()));
        });
        await app.StartAsync(deadline.Token);
        try
        {
            var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            using var client = new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(20) };
            using var request = new HttpRequestMessage(HttpMethod.Post, "/prepare");
            request.Headers.Accept.ParseAdd("application/x-ndjson");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            Check(response.Content.Headers.ContentType?.MediaType == "application/x-ndjson", "The production preparation response negotiates NDJSON over a real HTTP connection.");
            using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(deadline.Token));
            var first = JsonDocument.Parse((await reader.ReadLineAsync(deadline.Token))!);
            Check(first.RootElement.GetProperty("type").GetString() == "progress" && !modelHandler.Released,
                "The first preparation stage reaches the client while lesson generation is still blocked.");
            modelHandler.Release();
            var events = new List<JsonElement> { first.RootElement.Clone() };
            while (await reader.ReadLineAsync(deadline.Token) is { } line) events.Add(JsonDocument.Parse(line).RootElement.Clone());
            if (events.Last().GetProperty("type").GetString() != "done") throw new Exception("Preparation stream returned: " + events.Last());
            Check(events.Last().GetProperty("type").GetString() == "done" && events.Last().GetProperty("lesson").GetProperty("question").GetString() == lesson.Question,
                "Progress streaming finishes with the verified lesson payload and no response-header exception.");
            var percentages = events.Where(value => value.GetProperty("type").GetString() == "progress").Select(value => value.GetProperty("progress").GetProperty("percent").GetInt32()).ToArray();
            Check(percentages.Last() == 100 && percentages.Zip(percentages.Skip(1)).All(pair => pair.First <= pair.Second), "HTTP preparation stages remain monotonic until readiness.");
            using var legacy = await client.PostAsync("/legacy", null, deadline.Token);
            var json = JsonDocument.Parse(await legacy.Content.ReadAsStringAsync(deadline.Token));
            Check(legacy.IsSuccessStatusCode && legacy.Content.Headers.ContentType?.MediaType == "application/json" && json.RootElement.GetProperty("question").GetString() == lesson.Question,
                "Clients without streaming Accept still receive the normal JSON lesson.");
            reviewSession = (await tutor.Prepare(42, task, context, "en", deadline.Token))!.Value.Session;
            async Task<(HttpResponseMessage Response, JsonElement[] Events)> Voice(bool streaming = true)
            {
                using var form = new MultipartFormDataContent();
                var file = new ByteArrayContent(Wave());
                file.Headers.ContentType = new("audio/wav");
                form.Add(file, "audio", "practice.wav");
                using var message = new HttpRequestMessage(HttpMethod.Post, "/voice") { Content = form };
                if (streaming) message.Headers.Accept.ParseAdd("application/x-ndjson");
                var response = await client.SendAsync(message, deadline.Token);
                var body = await response.Content.ReadAsStringAsync(deadline.Token);
                return (response, (streaming ? body.Split('\n', StringSplitOptions.RemoveEmptyEntries) : [body])
                    .Select(line => JsonDocument.Parse(line).RootElement.Clone()).ToArray());
            }
            var voice = await Voice();
            using (voice.Response)
            {
                Check(voice.Events.Last().GetProperty("type").GetString() == "done", "A short recorded answer completes the production HTTP review instead of returning 503.");
                var feedback = voice.Events.Last().GetProperty("result").GetProperty("feedback");
                Check(feedback.GetProperty("answer").GetString() == spoken && feedback.GetProperty("score").GetInt32() == 0 && !feedback.GetProperty("passed").GetBoolean(),
                    "The server grades its actual audio transcript; an unknown answer receives zero without a fabricated pass.");
                var stages = voice.Events.Where(e => e.GetProperty("type").GetString() == "progress").Select(e => e.GetProperty("progress")).ToArray();
                Check(stages.Any(e => e.GetProperty("stage").GetString() == "transcribing-answer") && stages.Any(e => e.GetProperty("stage").GetString() == "verifying-answer") && stages.Last().GetProperty("percent").GetInt32() == 100,
                    "Voice review reports transcription and verification before feedback readiness.");
                Check(reviewSession.Round == 2 && feedback.GetProperty("voice").GetProperty("durationSeconds").GetDecimal() > 0,
                    "A reviewed recording advances exactly one round and carries server-measured audio duration.");
            }
            spoken = "";
            var silent = await Voice();
            using (silent.Response)
                Check(silent.Events.Last().GetProperty("error").GetString() == "transcription" && silent.Events.All(e => e.GetProperty("type").GetString() != "done") && reviewSession.Round == 2,
                    "An empty transcript gives an explicit recoverable error without advancing or pretending success.");
            spoken = "لا أعلم";
            reviewSession = new TrainingTutorSession(42, task, context, "ar", true, lesson, [], reference);
            modelHandler.Arabic = true;
            var arabicVoice = await Voice(false);
            using (arabicVoice.Response)
                Check(arabicVoice.Response.IsSuccessStatusCode && arabicVoice.Events[0].GetProperty("feedback").GetProperty("answer").GetString() == spoken && reviewSession.Round == 2,
                    "Short Arabic recordings are reviewed in Arabic and legacy JSON clients remain compatible.");
            modelHandler.RejectAssessment = true;
            var rejected = await Voice();
            using (rejected.Response)
                Check(rejected.Events.Last().GetProperty("error").GetString() == "verification" && rejected.Events.Last().GetProperty("transcript").GetString() == spoken && reviewSession.Round == 2 &&
                    rejected.Events.Where(e => e.GetProperty("type").GetString() == "progress").All(e => e.GetProperty("progress").GetProperty("percent").GetInt32() < 100),
                    "Rejected voice grading preserves the recognised transcript, leaves the round unchanged and never reports 100%.");
            modelHandler.Fail = true;
            using var failedRequest = new HttpRequestMessage(HttpMethod.Post, "/failed");
            failedRequest.Headers.Accept.ParseAdd("application/x-ndjson");
            using var failed = await client.SendAsync(failedRequest, deadline.Token);
            var failedEvents = (await failed.Content.ReadAsStringAsync(deadline.Token)).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => JsonDocument.Parse(line).RootElement.Clone()).ToArray();
            Check(failedEvents.Last().GetProperty("type").GetString() == "error" && failedEvents.All(value => value.GetProperty("type").GetString() != "done"),
                "A rejected lesson sends an explicit stream error and never a ready lesson.");
        }
        finally { await app.StopAsync(CancellationToken.None); }
        Console.WriteLine("Stream checks used synthetic data; no candidate database or real AI service was changed.");
    }

    private static byte[] Wave()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8); writer.Write(36 + 32000); writer.Write("WAVEfmt "u8);
        writer.Write(16); writer.Write((short)1); writer.Write((short)1); writer.Write(16000);
        writer.Write(32000); writer.Write((short)2); writer.Write((short)16); writer.Write("data"u8); writer.Write(32000);
        for (var index = 0; index < 16000; index++) writer.Write((short)(Math.Sin(index * .1) * 4000));
        return stream.ToArray();
    }

    private static async Task LiveVoice(string path)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        using var memory = new MemoryCache(new MemoryCacheOptions());
        var config = new ConfigurationBuilder().SetBasePath(Environment.CurrentDirectory).AddJsonFile("appsettings.json").Build();
        using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new("http://127.0.0.1:11434/"), Timeout = TimeSpan.FromMinutes(3) };
        var model = new OllamaClient(http, config, NullLogger<OllamaClient>.Instance);
        var ai = new PracticeAi(new OpenAiClient(http, config, NullLogger<OpenAiClient>.Instance), model,
            new LocalTranscription(http, config, new HostingEnvironment { ContentRootPath = Environment.CurrentDirectory }, NullLogger<LocalTranscription>.Instance));
        var audio = await File.ReadAllBytesAsync(path, deadline.Token);
        var transcript = await ai.Transcribe(audio, "audio/wav", "en", deadline.Token, "Tell me about a problem you helped solve. What did you do and what happened?");
        Check(!string.IsNullOrWhiteSpace(transcript), "The installed transcription service recognises an actual synthetic spoken WAV.");
        Console.WriteLine("Synthetic transcript: " + transcript);
        var task = new TrainingItem(900, null, "Practise STAR answers", "Show your personal action and an honest result.", "Interview practice", null, "in_progress", "star", "en", "hr");
        const string reference = "STAR answers explain the situation and responsibility, the candidate's individual action and an honest outcome. Interview practice uses real examples and realistic follow-up questions.";
        var lesson = new TrainingLesson("Practise explaining your personal contribution.", "Explain your responsibility, your concrete action and an honest outcome.",
            ["State your responsibility.", "Describe your action and outcome."], "Hypothetical example: I owned validation, added checks and confirmed the tests passed.",
            "An interviewer asks about a problem in a team project.", "Tell me about a problem you helped solve. What did you do and what happened?",
            [new(0, "State your responsibility"), new(0, "Explain your own action"), new(0, "Give an honest outcome")], "Interview practice uses real examples and realistic follow-up questions.");
        var session = new TrainingTutorSession(42, task, new("Developer", "junior", "normal", "hr", null, null), "en", true, lesson, [], reference);
        var pages = new OfficialResourceService(http, memory, NullLogger<OfficialResourceService>.Instance);
        var tutor = new TrainingTutorService(new TrainingResearchService(http, pages, model, memory), model, memory, NullLogger<TrainingTutorService>.Instance);
        var result = await tutor.Assess(session, 1, transcript!, deadline.Token, TrainingVoiceFeedback.Measure(audio, transcript!, false),
            value => { Console.WriteLine("Live voice stage: " + value.Stage); return Task.CompletedTask; });
        Check(result is { Passed: false, Score: 0 } && session.Round == 2,
            "The actual local AI returns independently verified feedback for a short spoken unknown answer, without changing candidate progress." + (result is null ? " Failure: " + tutor.Failure : ""));
    }

    private sealed class GatedModelHandler(TrainingLesson lesson) : HttpMessageHandler
    {
        private readonly TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Arabic { get; set; }
        public bool RejectAssessment { get; set; }
        public bool Fail { get; set; }
        public bool Released => release.Task.IsCompleted;
        public void Release() => release.TrySetResult();
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            await release.Task.WaitAsync(token);
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            var properties = body.RootElement.GetProperty("format").GetProperty("properties");
            var check = new { finding = "The requested skill is covered.", satisfied = true };
            object output = properties.TryGetProperty("assessmentIsAccurate", out _) ? new { assessmentIsAccurate = !RejectAssessment, feedback = "Recheck the assessment against the current answer." } :
                properties.TryGetProperty("summary", out _) ? new {
                    summary = Arabic ? "الإجابة لا تتضمن مثالًا محددًا أو إجراءً أو نتيجة." : "The answer does not provide a responsibility, action or outcome.",
                    criteria = Enumerable.Range(0, 3).Select(index => new { index, met = false, quote = "", feedback = "Provide the missing detail from a real example." }).ToArray(),
                    improvements = new[] { "Choose a real example and explain your own contribution." },
                    improvedAnswer = "Use your real example: [responsibility], [action you took], [honest outcome].",
                    followUp = Arabic ? "اذكر مشكلة واجهتك بالفعل، وما دورك والإجراء الذي اتخذته والنتيجة؟" : "Choose a real problem you faced. What was your responsibility, what did you do and what happened?"
                } : Fail ? lesson with { Explanation = "Too short" } : properties.TryGetProperty("analysis", out _) ? lesson : new {
                facts = new[] { new { lessonQuote = lesson.Explanation, role = "teaching", sourceQuote = lesson.SourceQuote, finding = "The framework supports this advice.", supported = true } },
                practice = check, coverage = check, language = check, candidateHistory = check
            };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new {
                done = true, done_reason = "stop", message = new { content = JsonSerializer.Serialize(output) }
            }), System.Text.Encoding.UTF8, "application/json") };
        }
    }
}
