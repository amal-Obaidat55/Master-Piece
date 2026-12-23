using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SpeakUp.Ai;
using SpeakUp.Models;

static class LanguageTrainingChecks
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }

    public static async Task Run()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var replies = new Queue<object>();
        var inputs = new List<JsonElement>();
        var calls = 0;
        using var http = new HttpClient(new FixtureHandler(request =>
        {
            calls++;
            using var body = JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            using var input = JsonDocument.Parse(body.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!);
            inputs.Add(input.RootElement.Clone());
            if (replies.Count == 0) throw new Exception("Unexpected model request");
            return JsonSerializer.Serialize(new { done = true, done_reason = "stop", message = new { content = JsonSerializer.Serialize(replies.Dequeue()) } });
        })) { BaseAddress = new Uri("http://localhost/") };
        using var docs = new HttpClient(new FixtureHandler(_ => throw new Exception("Language practice must not fetch unrelated technical references")));
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> { ["Ollama:Model"] = "test" }).Build();
        var model = new OllamaClient(http, config, NullLogger<OllamaClient>.Instance);
        var pages = new OfficialResourceService(docs, cache, NullLogger<OfficialResourceService>.Instance);
        var research = new TrainingResearchService(docs, pages, model, cache);
        var tutor = new TrainingTutorService(research, model, cache, NullLogger<TrainingTutorService>.Instance);
        var task = new TrainingItem(501, 7, "Practice interview language",
            "For Answer 5 replace Botanic Fix with dependency injection in Android Studio; replace take permission with RBAC.",
            "Language practice", null, "not_started", "language-en", "en", "technical");
        var context = new TrainingTutorContext("ASP.NET developer", "junior", "normal", "technical", "Use SQL and CSS", "Worked with Java");
        var ready = await tutor.Prepare(9, task, context, "en", CancellationToken.None);
        var session = ready!.Value.Session;
        Check(calls == 0 && session.Sources.Length == 0, "Language lesson opens without model generation or unrelated source requests");
        var lessonText = JsonSerializer.Serialize(session.Lesson);
        Check(!lessonText.Contains("Botanic") && !lessonText.Contains("RBAC") && !lessonText.Contains("Android"), "Old generated substitutions cannot become lesson facts or grading criteria");
        Check(TrainingTutorService.ValidLesson(session.Lesson, 1, session.Reference, "en"), "English language lesson has a self-contained question and valid rubric");
        Check(TrainingTutorService.ValidLesson(TrainingLanguagePolicy.Lesson("ar"), 1, session.Reference, "ar"), "Arabic language lesson preserves meaning and has valid criteria");
        Check(!TrainingTutorService.ValidLesson(session.Lesson with { Question = "For Answer 5, replace the unclear technical concept." }, 1, session.Reference, "en"), "Reject questions requiring unavailable numbered answers");
        var cached = await tutor.Prepare(9, task, context, "en", CancellationToken.None);
        Check(cached?.Id == ready?.Id && calls == 0, "Reopening language practice reuses its current session");
        var terminology = task with { Id = 502, Title = "Technical Terminology Check", Category = "Technical practice", VideoTopic = "research",
            Description = "Review common Java and Android development terms. Replace vague or incorrect phrases with accurate terminology. Based on answer 5. From your answer: handle Botanic Fix using Java" };
        Check(LearningResources.IsInterviewTraining(terminology) && TrainingLanguagePolicy.Applies(terminology), "Legacy terminology correction tasks use meaning clarification instead of a technical quiz");
        var terminologyReady = await tutor.Prepare(9, terminology, context, "en", CancellationToken.None);
        Check(terminologyReady is not null && calls == 0 && terminologyReady.Value.Session.Sources.Length == 0, "The reported second task opens without searching references for an unclear term");
        Check(terminologyReady!.Value.Session.Question.Contains("handle Botanic Fix using Java") && !terminologyReady.Value.Session.Question.Contains("dependency injection"), "Terminology practice asks what the actual quoted phrase means without inventing a replacement");
        Check(!TrainingLanguagePolicy.Applies(terminology with { Title = "Java terminology", Description = "Explain the difference between a class and an interface." }), "Concrete technical learning tasks keep technical references and assessment");

        object Clarify(string term) => new { summary = "", criteria = Array.Empty<object>(), improvements = Array.Empty<string>(), improvedAnswer = "", followUp = "", clarificationTerm = term };
        const string unclearAnswer = "I used Botanic Fix to solve the issue.";
        replies.Enqueue(Clarify("Botanic Fix"));
        var clarification = await tutor.Assess(session, 1, unclearAnswer, CancellationToken.None);
        Check(clarification is { NeedsClarification: true, Complete: false, Passed: false } && clarification.Criteria.Length == 0 && clarification.ImprovedAnswer == "", "Ambiguous words produce clarification without a guessed rewrite or grade");
        Check(clarification!.FollowUp.Contains("Botanic Fix") && clarification.Answer == unclearAnswer, "Clarification quotes the exact word and preserves the original answer for editing");
        Check(session.SuccessfulRounds == 0 && session.Round == 2 && session.Question == session.Lesson.Question, "Clarification advances request identity without changing the original task or counting as success");
        Check(inputs[0].GetProperty("context").ValueKind == JsonValueKind.Null && !inputs[0].GetProperty("goals").GetRawText().Contains("Botanic"), "Assessment excludes old advice, CV and job facts that could invent meaning");
        var replay = await tutor.Assess(session, 1, unclearAnswer, CancellationToken.None);
        Check(replay is null && session.Round == 2, "A replayed clarification request cannot advance the session twice");

        const string answer = "I added a check because the input was missing.";
        object Assessment(string improved) => new {
            summary = "The answer clearly describes an action and its reason.",
            criteria = Enumerable.Range(0, 3).Select(i => new { index = i, met = true, quote = answer, feedback = "The sentence clearly explains the action and reason." }).ToArray(),
            improvements = new[] { "Keep the action and its reason in one clear sentence." },
            improvedAnswer = improved, followUp = "Explain the same task again in your own words, keeping the facts unchanged.", clarificationTerm = ""
        };
        replies.Enqueue(Assessment("I implemented RBAC and dependency injection in Android Studio."));
        replies.Enqueue(new { assessmentIsAccurate = true, meaningPreserved = false, feedback = "Invented technologies. Preserve the original action and reason." });
        replies.Enqueue(Assessment(answer));
        replies.Enqueue(new { assessmentIsAccurate = true, meaningPreserved = true, feedback = "Meaning preserved." });
        var revised = await tutor.Assess(session, 2, answer, CancellationToken.None);
        Check(revised is { NeedsClarification: false, Passed: true, Complete: false } && revised.ImprovedAnswer == answer, "Meaning audit rejects invented details and accepts the revised faithful answer");
        Check(inputs.Any(input => input.TryGetProperty("assessment", out var assessment) && assessment.GetProperty("revisedAnswer").ValueKind == JsonValueKind.String), "Short language answers receive a real meaning audit instead of a generic fill-in template");

        replies.Enqueue(Clarify("not in the answer"));
        replies.Enqueue(Clarify("also not in the answer"));
        var invalid = await tutor.Assess(session, 3, answer, CancellationToken.None);
        Check(invalid is null && session.Round == 3 && session.SuccessfulRounds == 1, "Invented clarification terms are rejected without changing progress");

        replies.Enqueue(Assessment("I deployed a production security system."));
        replies.Enqueue(new { assessmentIsAccurate = true, meaningPreserved = false, feedback = "Unsupported action." });
        replies.Enqueue(Assessment("I deployed a production security system."));
        replies.Enqueue(new { assessmentIsAccurate = true, meaningPreserved = false, feedback = "Still unsupported." });
        var invented = await tutor.Assess(session, 3, answer, CancellationToken.None);
        Check(invented is null && session.Round == 3 && !session.Completed, "Repeated unsupported rewrites cannot be displayed or complete training");
        Check(replies.Count == 0, "All expected generation and independent review calls ran");
    }
}
