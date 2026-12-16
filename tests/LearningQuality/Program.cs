using SpeakUp.Ai;
using SpeakUp.Models;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    Console.WriteLine("PASS " + message);
}
var task = new TrainingItem(1, 1, "Practice SQL LEFT JOIN", "Compare INNER JOIN and LEFT JOIN using two tables.", null, null, "not_started", "technical", "ar", "technical");
Check(LearningResources.ForTask(task)?.Id == "sql-joins", "Legacy technical tasks select JOIN documentation, not generic interview material.");
Check(LearningResources.ForTask(task with { Title = "Rehearse a new skill", Description = "No specific topic supplied.", VideoTopic = null }) is null,
    "Unknown weaknesses do not receive arbitrary resources.");
Check(LearningResources.Match("JavaScript promises async await")?.Url.StartsWith("https://www.w3schools.com/js/") == true, "JavaScript async questions receive the matching W3Schools JavaScript lesson.");
Check(!CoachVideoSearch.Relevant("sql-joins", "How to answer interview questions", "General confidence tips"), "Generic interview videos are rejected for SQL JOIN gaps.");
Check(CoachVideoSearch.Relevant("sql-joins", "SQL LEFT JOIN explained", "Practical database examples"), "Exact SQL JOIN video metadata is accepted.");
var groupedTasks = TrainingLessons.Group([
    task,
    task with { Id = 2, Title = "Apply SQL JOINs", Description = "Retain unmatched rows with LEFT JOIN.", Status = "in_progress" },
    task with { Id = 3, InterviewId = 2 },
    task with { Id = 4, Language = "en" },
    task with { Id = 5, Title = "JavaScript promises", Description = "Handle a promise rejection", VideoTopic = "js-promises" }
]);
Check(groupedTasks.Count == 4 && groupedTasks[0].MemberIds.SequenceEqual(new[] { 1, 2 }), "Repeated lesson URLs combine within the same plan and language only.");
Check(groupedTasks[0].Status == "in_progress" && groupedTasks[0].Objectives.Length == 2, "Combined lessons retain every objective and mixed progress is not marked complete.");
Check(TrainingLessons.Group([task with { Status = "completed" }, task with { Id = 2, Status = "not_started" }])[0].Status == "in_progress", "A completed sibling cannot bypass an unfinished weakness.");
var transitive = TrainingLessons.Group([
    task with { Id = 7, Title = "SQL data types", Description = "Choose VARCHAR or BLOB." },
    task with { Id = 8, Title = "SQL terminology", Description = "Explain VARCHAR and identity columns." },
    task with { Id = 9, Title = "Auto increment", Description = "Explain identity columns." }
]);
Check(transitive.Count == 1 && LearningResources.ForTaskTopics(transitive[0]).Length == 2, "Overlapping lessons combine transitively without repeating their page links.");
Check(LearningResources.Topics.Where(topic => topic.Available && !topic.InterviewSkill)
    .All(topic => OfficialResourceService.TrustedDocumentation(topic.Url)), "Coding lessons use W3Schools or an approved official provider.");
Check(LearningResources.ById("dependency-injection")!.Url.StartsWith("https://learn.microsoft.com/"), "Topics absent from W3Schools use the tool's official documentation.");
var extracted = OfficialResourceService.LessonHtml("<nav>Wrong tutorial menu</nav><div id='main'><h1>SQL</h1><div><p>Actual lesson</p></div><div id='bottomads'>Ad copy</div></div><footer>Wrong footer</footer>", "www.w3schools.com");
Check(extracted.Contains("Actual lesson") && !extracted.Contains("Wrong") && !extracted.Contains("Ad copy"), "W3Schools extraction excludes menus, ads and footers while retaining nested lesson content.");

const string source = "INNER JOIN returns matching rows from both tables. LEFT JOIN also returns unmatched rows from the left table. A join condition defines how rows from two tables match.";
TrainingQuestion[] questions =
[
    new("Which rows are returned by an INNER JOIN?", ["Matching rows", "Only unmatched rows", "All rows regardless of condition"], 0, "It returns rows matching in both tables.", "INNER JOIN returns matching rows from both tables."),
    new("What extra rows can a LEFT JOIN retain?", ["All rows from the right table", "Unmatched rows from the left table", "No unmatched rows"], 1, "LEFT JOIN preserves unmatched rows from the left table.", "LEFT JOIN also returns unmatched rows from the left table."),
    new("What determines how rows match in a join?", ["The font", "The row's display order", "The join condition"], 2, "The join condition defines which rows match.", "A join condition defines how rows from two tables match.")
];
Check(TrainingQuizService.Valid(questions, source, "en"), "Questions with quotes present in the actual source pass structural validation.");
Check(!TrainingQuizService.Valid([questions[0] with { SourceQuote = "This invented statement never appeared in the lesson." }, questions[1], questions[2]], source, "en"),
    "Fabricated source evidence is rejected.");
Check(!TrainingQuizService.Valid([questions[0], questions[0], questions[2]], source, "en"), "Duplicate questions are rejected.");
Check(!TrainingQuizService.Valid(questions[..2], source, "en"), "The old fixed two-question format cannot be used.");
var quiz = new TrainingQuiz(LearningResources.Resource(LearningResources.ById("sql-joins")!, "en"), "en", questions);
Check(quiz.Grade([0, 1, 2]) == 100 && quiz.Grade([0, 1, 0]) == 66 && quiz.Grade([0, 0, 0]) == 33, "Variable-length quizzes calculate scores correctly.");
Check(quiz.Grade([0, 1]) is null && quiz.Grade([0, 1, 9]) is null, "Missing answers and invalid choices cannot complete a task.");
var attempt = new TrainingQuizAttempt(42, 9, quiz, "hash");
Check(attempt.Consume() && !attempt.Consume(), "A graded attempt cannot be replayed to complete a task again.");

var cleanReview = new InterviewReview(null, [], [], "", [], [], [], []);
var communication = InterviewCommunicationReview.AddTo(cleanReview, "en", [new PracticeAnswer("A clear answer", null, null)], [null],
    new LanguageUseFeedback("strong", "Clear language", "Keep practising"));
Check(communication.Training.Count == 0, "Strong language and missing audio evidence do not create invented language or delivery weaknesses.");

var evaluatedType = typeof(PracticeAi).GetNestedType("EvaluatedAnswer", System.Reflection.BindingFlags.NonPublic)!;
var ratings = Array.CreateInstance(evaluatedType, 1);
ratings.SetValue(Activator.CreateInstance(evaluatedType, [1, 40, 70, 40, 50, "Confuses SQL JOIN semantics", null, null, null, null, null]), 0);
var groundedMethod = typeof(PracticeAi).GetMethod("GroundedTraining", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
var room = new PracticeRoom(null!, new PracticeSetup { LanguageId = "en" }, [new PracticeQuestion(1, null, "Explain INNER JOIN and LEFT JOIN", null, 120)], 0, false, null);
var exercise = new TrainingExercise("Practice SQL JOINs", "Compare matched and unmatched rows", 1, "sql-joins", SourceQuestion: 1,
    Evidence: "I am not sure", SuccessCriteria: "Explain which unmatched rows remain");
var proposals = new[] { exercise, exercise with { Evidence = "Fabricated evidence" }, exercise with { SourceQuestion = 5 }, exercise with { VideoTopic = "js-promises" } };
var grounded = (TrainingExercise[])groundedMethod.Invoke(null, [proposals, ratings, room, new PracticeAnswer[] { new("I am not sure how unmatched rows work", null, null) }, new string?[] { null }])!;
Check(grounded.Length == 1 && grounded[0].VideoTopic == "sql-joins", "Training rejects invented evidence, incorrect answer references and unrelated skills.");

using (var canceled = new CancellationTokenSource())
using (var handler = new CancelingModelHandler(canceled))
using (var http = new HttpClient(handler) { BaseAddress = new Uri("http://127.0.0.1:11434/") })
{
    var model = new OllamaClient(http, new ConfigurationBuilder().Build(), Microsoft.Extensions.Logging.Abstractions.NullLogger<OllamaClient>.Instance);
    using var schema = System.Text.Json.JsonDocument.Parse("{}");
    var output = await model.Generate<object>(schema.RootElement, "test", new { }, canceled.Token);
    Check(output is null && canceled.IsCancellationRequested, "Cancellation during an AI request returns no result without rethrowing an exception.");
    output = await model.Generate<object>(schema.RootElement, "test", new { }, canceled.Token);
    Check(output is null && handler.Calls == 1, "An already canceled AI request does not start another HTTP request.");
}

using (var memory = new MemoryCache(new MemoryCacheOptions()))
using (var documents = new HttpClient(new FixtureHandler(_ => "<div id=\"main\">" + source + " A LEFT JOIN is useful when unmatched left rows are required. SQL JOIN queries compare table rows using a condition.</div>", "text/html")))
{
    var modelCalls = 0;
    using var fakeModelHttp = new HttpClient(new FixtureHandler(_ => {
        var call = Interlocked.Increment(ref modelCalls);
        object result = call % 2 == 1
            ? new { questions = questions.Select((question, index) => new { question.Text, question.Choices, question.CorrectChoice, question.Explanation, sourceExcerptId = index }) }
            : new { valid = true, feedback = "" };
        return System.Text.Json.JsonSerializer.Serialize(new { done = true, done_reason = "stop", message = new { content = System.Text.Json.JsonSerializer.Serialize(result) } });
    })) { BaseAddress = new Uri("http://127.0.0.1:11434/") };
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> { ["Ollama:InterviewModel"] = "qwen3.5:4b" }).Build();
    var fakeModel = new OllamaClient(fakeModelHttp, configuration, Microsoft.Extensions.Logging.Abstractions.NullLogger<OllamaClient>.Instance);
    Check(fakeModel.QuizModel == "qwen3.5:4b", "Quizzes use the configured fast interview model unless a quiz model is specified.");
    var sources = new OfficialResourceService(documents, memory, Microsoft.Extensions.Logging.Abstractions.NullLogger<OfficialResourceService>.Instance);
    var generator = new TrainingQuizService(sources, fakeModel, memory, Microsoft.Extensions.Logging.Abstractions.NullLogger<TrainingQuizService>.Instance);
    var jobs = await Task.WhenAll(generator.Create(42, task with { Language = "en" }, "en", CancellationToken.None),
        generator.Create(42, task with { Language = "en" }, "en", CancellationToken.None));
    Check(jobs[0] is not null && jobs[0]?.Id == jobs[1]?.Id && modelCalls == 2, "Overlapping quiz requests share one generation and one review.");
    Check(generator.Find(jobs[0]!.Value.Id, 42, task.Id)!.Consume(), "The shared attempt can be consumed once.");
    var next = await generator.Create(42, task with { Language = "en" }, "en", CancellationToken.None);
    Check(next is not null && next.Value.Id != jobs[0]!.Value.Id && modelCalls == 4, "A consumed cached quiz is replaced by a fresh reviewed attempt.");
}

await TutorChecks.Run(args);
await SpeechChecks.Run(args);
await TrainingStreamChecks.Run(args);

if (args.Contains("--live"))
{
    using var logs = LoggerFactory.Create(builder => builder.AddConsole().SetMinimumLevel(LogLevel.Debug));
    using var memory = new MemoryCache(new MemoryCacheOptions());
    using var documentsHttp = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(15) };
    var sources = new OfficialResourceService(documentsHttp, memory, logs.CreateLogger<OfficialResourceService>());
    foreach (var id in new[] { "sql-joins", "js-promises", "star", "git-merge", "react-state" })
    {
        var document = await sources.Read(LearningResources.ById(id)!, CancellationToken.None);
        Check(document is not null, $"Official source {id} is reachable and contains relevant lesson text.");
    }
    var config = new ConfigurationBuilder().SetBasePath(Environment.CurrentDirectory)
        .AddJsonFile("appsettings.json").AddJsonFile("appsettings.Local.json", optional: true).Build();
    using var modelHttp = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri("http://127.0.0.1:11434/"), Timeout = TimeSpan.FromMinutes(4) };
    var model = new OllamaClient(modelHttp, config, logs.CreateLogger<OllamaClient>());
    var generator = new TrainingQuizService(sources, model, memory, logs.CreateLogger<TrainingQuizService>());
    Console.WriteLine("Generating a real Arabic quiz for a synthetic SQL JOIN weakness...");
    var timing = System.Diagnostics.Stopwatch.StartNew();
    var generated = await generator.Create(-999, task, "ar", CancellationToken.None);
    Console.WriteLine($"Quiz generation seconds: {timing.Elapsed.TotalSeconds:0.00}");
    Check(generated is not null, "Live model produced a source-grounded quiz and passed the independent review.");
    Check(generator.Find(generated!.Value.Id, -999, task.Id) is not null && generator.Find(generated.Value.Id, -998, task.Id) is null &&
        generator.Find(generated.Value.Id, -999, 999) is null, "Live attempts are bound to their candidate and task.");
    Console.WriteLine($"Verified generated question count: {generated.Value.Quiz.Questions.Count}");
    timing.Restart();
    var reused = await generator.Create(-999, task, "ar", CancellationToken.None);
    Check(reused?.Id == generated.Value.Id && timing.ElapsedMilliseconds < 100, "Reopening the same pending quiz reuses the validated attempt immediately.");
    Console.WriteLine($"Cached quiz seconds: {timing.Elapsed.TotalSeconds:0.000}");
}

if (args.Contains("--plan"))
{
    using var logs = LoggerFactory.Create(builder => builder.AddConsole().SetMinimumLevel(LogLevel.Debug));
    using var memory = new MemoryCache(new MemoryCacheOptions());
    var config = new ConfigurationBuilder().SetBasePath(Environment.CurrentDirectory)
        .AddJsonFile("appsettings.json").AddJsonFile("appsettings.Local.json", optional: true).Build();
    var database = new Database(config);
    using var connection = database.Open();
    using var latest = Database.Command(connection, "SELECT TOP (1) UserId, SourceInterviewId FROM dbo.TrainingPlanItems WHERE SourceInterviewId IS NOT NULL ORDER BY PlanItemId DESC");
    int owner, interview;
    using (var reader = latest.ExecuteReader()) { if (!reader.Read()) throw new Exception("No existing training plan found"); owner = reader.GetInt32(0); interview = reader.GetInt32(1); }
    var store = new JobSeekerStore(database);
    var lessons = store.Training(owner, interview);
    Check(lessons.Count > 0, "Existing plan loads grouped lessons from SQL Server.");
    var history = store.TrainingHistory(owner).Single(plan => plan.InterviewId == interview);
    Check(history.Tasks == lessons.Count && history.Completed == lessons.Count(lesson => lesson.Status == "completed"), "History uses the same grouped totals as the training page.");
    var journey = store.Journey(owner);
    if (journey.InterviewId == interview) Check(journey.TotalTasks == lessons.Count, "Journey uses grouped lesson totals.");
    var urls = lessons.SelectMany(LearningResources.ForTaskTopics).Where(topic => topic.Available).Select(topic => TrainingLessons.CanonicalUrl(topic.Url)).ToArray();
    Check(urls.Distinct().Count() == urls.Length, "The real plan does not repeat lesson URLs across tasks.");
    using var documentsHttp = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(15) };
    var sources = new OfficialResourceService(documentsHttp, memory, logs.CreateLogger<OfficialResourceService>());
    using var modelHttp = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri("http://127.0.0.1:11434/"), Timeout = TimeSpan.FromMinutes(4) };
    var model = new OllamaClient(modelHttp, config, logs.CreateLogger<OllamaClient>());
    var generator = new TrainingQuizService(sources, model, memory, logs.CreateLogger<TrainingQuizService>());
    foreach (var lesson in lessons.Where(lesson => LearningResources.ForTaskTopics(lesson).Any(topic => topic.Url.Contains("w3schools.com"))))
    {
        Console.WriteLine($"Real lesson: {lesson.Title}; objectives: {lesson.Objectives.Length}; sources: {LearningResources.ForTaskTopics(lesson).Length}");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var prepared = await generator.Create(owner, lesson, lesson.Language ?? "en", CancellationToken.None);
        Console.WriteLine($"Preparation: {watch.Elapsed.TotalSeconds:0.0}s; result: {(prepared is null ? generator.Failure : "ready")}");
        Check(prepared is not null, "Existing lesson produces a source-grounded quiz covering its combined objectives.");
        foreach (var question in prepared!.Value.Quiz.Questions) Console.WriteLine("Question: " + question.Text);
        var planAttempt = generator.Find(prepared.Value.Id, owner, lesson.Id)!;
        Check(planAttempt.Members!.SequenceEqual(lesson.MemberIds) && planAttempt.TaskHash == TrainingQuizService.Fingerprint(lesson), "Quiz is bound to every assessed sibling and its current objectives.");
    }
    if (args.Contains("--check-progress"))
    {
        var lesson = lessons.First(lesson => lesson.MemberIds.Length > 1);
        var update = typeof(JobSeekerStore).GetMethod("UpdateTraining", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        using var transaction = connection.BeginTransaction();
        try
        {
            var denied = (bool)update.Invoke(null, [connection, transaction, owner, lesson.Id, "completed", new[] { -999 }])!;
            Check(!denied, "A quiz for different sibling IDs cannot complete a grouped task.");
            var updated = (bool)update.Invoke(null, [connection, transaction, owner, lesson.Id, "completed", lesson.MemberIds])!;
            Check(updated, "Assessed siblings update atomically in one transaction.");
            foreach (var member in lesson.MemberIds)
            {
                using var verify = Database.Command(connection, "SELECT Status FROM dbo.TrainingPlanItems WHERE UserId=@user AND PlanItemId=@id", ("@user", owner), ("@id", member));
                verify.Transaction = transaction;
                Check((string?)verify.ExecuteScalar() == "completed", "Every assessed sibling is completed inside the transaction.");
            }
        }
        finally { transaction.Rollback(); }
        Check(store.Training(owner, interview).Single(item => item.Id == lesson.Id).Status == lesson.Status, "Progress and any transactional notifications were rolled back after verification.");
    }
    Console.WriteLine("Existing user progress was not changed.");
}

if (args.Contains("--coach"))
{
    using var logs = LoggerFactory.Create(builder => builder.AddConsole());
    using var memory = new MemoryCache(new MemoryCacheOptions());
    var config = new ConfigurationBuilder().SetBasePath(Environment.CurrentDirectory)
        .AddJsonFile("appsettings.json").AddJsonFile("appsettings.Local.json", optional: true).Build();
    using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri("http://127.0.0.1:11434/"), Timeout = TimeSpan.FromMinutes(4) };
    using var sourceHttp = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
    var sources = new OfficialResourceService(sourceHttp, memory, logs.CreateLogger<OfficialResourceService>());
    var model = new OllamaClient(http, config, logs.CreateLogger<OllamaClient>());
    var environment = new Microsoft.Extensions.Hosting.Internal.HostingEnvironment { ContentRootPath = Environment.CurrentDirectory };
    var ai = new PracticeAi(new OpenAiClient(http, config, logs.CreateLogger<OpenAiClient>()), model,
        new LocalTranscription(http, config, environment, logs.CreateLogger<LocalTranscription>()));
    var videos = new CoachVideoSearch(sourceHttp, new ConfigurationBuilder().Build(), memory, logs.CreateLogger<CoachVideoSearch>());
    var profile = new CoachCandidateProfile("Junior developer", null, true, null, "Developer", 45, null, 0, 1,
        "Confuses INNER JOIN and LEFT JOIN", "Compare INNER JOIN and LEFT JOIN");
    var reply = await ai.Coach("كيف أجاوب بمقابلة عن الفرق بين INNER JOIN وLEFT JOIN؟ اعطيني مثال ورابط التوثيق الرسمي.", "ar", "ar", [], profile, false, [], videos, sources, CancellationToken.None);
    Check(reply is not null && reply.Language == "ar" && reply.Sections.Count > 0, "Live coach answers an Arabic interview question with an example.");
    Check(reply!.Resources.Any(resource => resource.Url == LearningResources.ById("sql-joins")!.Url), "Live coach supplies the verified official document for the exact concept.");
    Console.WriteLine(reply.Answer[..Math.Min(reply.Answer.Length, 900)]);
}

sealed class CancelingModelHandler(CancellationTokenSource cancellation) : HttpMessageHandler
{
    public int Calls { get; private set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Calls++;
        cancellation.Cancel();
        return Task.FromCanceled<HttpResponseMessage>(token);
    }
}

sealed class FixtureHandler(Func<HttpRequestMessage, string> respond, string mediaType = "application/json") : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        await Task.Delay(10, token);
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(respond(request), System.Text.Encoding.UTF8, mediaType) };
    }
}
