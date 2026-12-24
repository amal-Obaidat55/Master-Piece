using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SpeakUp.Ai;
using SpeakUp.Models;

static class CoachPracticeChecks
{
    public static async Task Run()
    {
        var calls = 0;
        using var http = new HttpClient(new FixtureHandler(_ =>
        {
            calls++;
            var output = """{"note":"ذكرت خطوة واضحة، أضف النتيجة.","followUp":"كيف قست أثر هذه الخطوة؟","strengths":["إجابة واضحة"],"improvements":["أضف النتيجة"],"nextStep":"تدرّب على STAR.","area":"job_search","sections":[{"heading":"","points":["ابدأ بمشروع صغير وانشره.","قللت الأخطاء بنسبة 30% في مشروعي."]}],"topics":[]}""";
            return System.Text.Json.JsonSerializer.Serialize(new { done = true, done_reason = "stop", message = new { content = output } });
        })) { BaseAddress = new Uri("http://127.0.0.1:11434/") };
        var cfg = new ConfigurationBuilder().Build();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var ai = new PracticeAi(new OpenAiClient(http, cfg, NullLogger<OpenAiClient>.Instance),
            new OllamaClient(http, cfg, NullLogger<OllamaClient>.Instance),
            new LocalTranscription(http, cfg, new Microsoft.Extensions.Hosting.Internal.HostingEnvironment(), NullLogger<LocalTranscription>.Instance));
        var videos = new CoachVideoSearch(http, cfg, cache, NullLogger<CoachVideoSearch>.Instance);
        var sources = new OfficialResourceService(http, cache, NullLogger<OfficialResourceService>.Instance);
        var profile = new CoachCandidateProfile("مطور ويب", null, false, null, null, null, null, 0, 0, null, null);
        Task<CoachReply?> Ask(string text, CoachSession? session = null) =>
            ai.Coach(text, "ar", "ar", [], profile, false, [], videos, sources, CancellationToken.None, session: session);

        var asked = new List<string>();
        for (var i = 0; i < 12; i++)
            asked.Add((await Ask("درّبني على سؤال مقابلة", new CoachSession([.. asked], null)))!.PracticeQuestion!);
        Check(asked.Distinct().Count() == 12 && calls == 0, "Practice questions vary and need no model call.");
        Check(asked.All(ArabicInterviewText.IsFormal), "Practice questions are formal Arabic.");

        var started = (await Ask("ابدأ مقابلة قصيرة"))!;
        Check(started.Mock is { Step: 1, Done: false, Question.Length: > 0 }, "A mock interview starts with question one.");
        var turns = new List<CoachMockTurn>();
        var question = started.Mock!.Question!;
        for (var step = 1; step <= PracticeAi.CoachMockQuestions; step++)
        {
            var reply = (await Ask("رتبت الملفات ووزعت المهام", new CoachSession([question], new("ar", question, [.. turns]))))!;
            if (step == 1) Check(reply.Mock is { Step: 2 } && reply.PracticeQuestion == "كيف قست أثر هذه الخطوة؟", "The second question follows up on the answer.");
            turns.Add(new(question, "رتبت الملفات ووزعت المهام", "ملاحظة"));
            if (step < PracticeAi.CoachMockQuestions) question = reply.Mock!.Question!;
            else Check(reply.Mock is { Done: true } && reply.Sections.Any(section => section.Heading == "ملخص المقابلة"), "The fifth answer ends with a summary.");
        }
        var untitled = (await Ask("كيف أجد عملًا عن بعد؟"))!;
        Check(untitled.Sections is [{ Heading: "نصيحة" }], "A reply without headings is shown rather than discarded.");
        Check(untitled.Answer.Contains("[النسبة]") && !untitled.Answer.Contains("30%"), "Invented percentages become blanks.");
        var quoted = (await Ask("حسّنت الأداء 30% فكيف أذكر ذلك؟"))!;
        Check(quoted.Answer.Contains("30%"), "A percentage the candidate mentioned is kept.");
        var stopped = (await Ask("أنهِ المقابلة", new CoachSession([], new("ar", question, [.. turns.Take(2)]))))!;
        Check(stopped.Mock is { Done: true }, "The candidate can end the mock interview early.");
    }

    public static void Feedback()
    {
        var clean = typeof(PracticeAi).GetMethod("CleanRemarks", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        string Clean(string text, bool spoken) => (string)clean.Invoke(null, [text, spoken])!;
        const string text = "ذكرت خطوة واضحة. استخدمت اللهجة العامية بطلاقة. عبارة 'آخر إشي كنت أخر' غير واضحة المعنى. أضف النتيجة.";
        Check(Clean(text, true) == "ذكرت خطوة واضحة. أضف النتيجة.", "Spoken feedback drops dialect and mis-heard-fragment remarks.");
        Check(Clean(text, false).Contains("غير واضحة المعنى"), "A typed unclear phrase may still be pointed out.");
        var strip = typeof(TrainingTutorService).GetMethod("WithoutQuestionNumbers", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        Check((string)strip.Invoke(null, ["تمرين للسؤال رقم 4، مرتبط بإجابة السؤال 4. See question #3."])! == "تمرين للسؤال، مرتبط بإجابة السؤال. See question.",
            "Lessons never carry interview question numbers.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
