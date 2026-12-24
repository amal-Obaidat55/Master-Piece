using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SpeakUp.Ai;
using SpeakUp.Models;

static class TutorChecks
{
    private static void Check(bool condition, string text)
    { if (!condition) throw new Exception(text); Console.WriteLine("PASS " + text); }

    public static async Task Run(string[] args)
    {
        Check(!InterviewQuestionLogic.Coherent("ذكرت في سيرتك TypeScript. كيف ممكن تطور هالحل إذا زاد حجم الاستخدام أو البيانات؟", "TypeScript"),
            "The reported TypeScript scalability question is rejected.");
        Check(InterviewQuestionLogic.Coherent("كيف بتتعامل مع union types في TypeScript؟", "TypeScript"), "A concrete TypeScript feature question is valid.");
        Check(InterviewQuestionLogic.Coherent("If your API application gets more traffic, how would you find its bottleneck?", "TypeScript"), "A stated system scenario can ask about load.");
        var fallback = typeof(PracticeAi).GetMethod("ResumeQuestionPlan", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic,
            null, [typeof(PracticeSetup), typeof(string[])], null)!;
        var plan = (IReadOnlyList<PracticeQuestion>)fallback.Invoke(null, [new PracticeSetup { LanguageId = "ar", TypeId = "technical", LevelId = "junior" }, new[] { "TypeScript" }])!;
        Check(plan.Count >= 8 && plan.All(question => !question.Text.Contains("حجم الاستخدام") && InterviewQuestionLogic.Coherent(question.Text, "TypeScript")),
            "The real fallback plan provides enough coherent TypeScript questions without invented projects.");
        foreach (var type in new[] { "technical", "behavioral", "job_specific", "general" })
        {
            var formalPlan = (IReadOnlyList<PracticeQuestion>)fallback.Invoke(null,
                [new PracticeSetup { LanguageId = "ar", TypeId = type, LevelId = "junior" }, new[] { "Built an order tracking application using TypeScript" }])!;
            // HR interviews deliberately skip CV-derived fallbacks and use the curated HR bank instead.
            Check((type == "behavioral" ? formalPlan.Count == 0 : formalPlan.Count > 0) &&
                formalPlan.All(question => ArabicInterviewText.IsFormal(question.Text)), "Arabic CV-based fallback questions stay formal for " + type + ".");
        }

        var task = new TrainingItem(90, 7, "Practise STAR answers", "Show your individual action and an honest result.", "Interview practice", null, "not_started", "star", "en", "hr");
        Check(LearningResources.IsInterviewTraining(task) && !LearningResources.IsInterviewTraining(task with {
            Title = "Practise dependency injection", Description = "Compare scoped and singleton lifetimes.", VideoTopic = "dependency-injection", InterviewType = "technical" }),
            "Interview coaching and technical source training have separate assessment flows.");
        Check(LearningResources.ForTaskTopics(task with { Title = "Service lifetimes", Description = "Compare scoped and singleton dependency injection lifetimes.",
            VideoTopic = "dependency-injection", InterviewType = "technical" }).Single().Id == "dependency-lifetimes",
            "Lifetime weaknesses select the specific lifetime lesson instead of the general DI article.");
        var sourceBody = OfficialResourceService.LessonHtml("<main><p>A scoped service has a defined lifetime.</p><h2 id='related-content'>Related content</h2><a>Unrelated article title</a></main>", "learn.microsoft.com");
        Check(sourceBody.Contains("defined lifetime") && !sourceBody.Contains("Unrelated article"), "Related-article titles cannot become technical lesson evidence.");
        var dialectSource = new OfficialSource(LearningResources.ById("sql-types")!,
            "## MySQL Data Types\n## String types\nBLOB stores binary strings in this MySQL example.\n## SQL Server Data Types\n## String types\nVARBINARY(MAX) stores binary data in SQL Server.\n## Identity columns\nSQL Server uses IDENTITY(1,1) for identity columns.", "fixture");
        var digest = (string)typeof(TrainingTutorService).GetMethod("ReferenceDigest", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(null, [dialectSource, taskForDialect(), "Use SQL Server for the application."])!;
        Check(digest.Contains("VARBINARY(MAX)") && digest.Contains("IDENTITY(1,1)") && !digest.Contains("BLOB stores"), "SQL Server lesson excerpts retain their vendor across subheadings and exclude MySQL-only examples.");
        var largeSource = dialectSource with { Text = "## MySQL Data Types\nBLOB stores MySQL binary data.\n## SQL Server Data Types\n## Other Data Types\n" +
            string.Join('\n', Enumerable.Range(0, 180).Select(index => $"Unrelated row {index}: the candidate should use all of the standard data types and answer the interview question with specific terminology.")) +
            "\n## Binary Data Types\nvarbinary(n) Variable-length binary data from 1 to 8000 bytes.\nvarbinary(max) Variable-length binary data up to 2GB.\n## Creating a table\nCREATE TABLE Files (\nId int,\nData varbinary(max)\n);" };
        var largeDigest = (string)typeof(TrainingTutorService).GetMethod("ReferenceDigest", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(null, [largeSource, taskForDialect(), "Use SQL Server for the application."])!;
        Check(largeDigest.Contains("varbinary(max) Variable-length binary data up to 2GB.") && !largeDigest.Contains("BLOB stores MySQL"),
            "Long references retain a late relevant definition despite many earlier rows containing generic goal words.");
        var codeSource = dialectSource with { Text = "## SQL Server Data Types\nCREATE TABLE Files (\nId int,\nData varbinary(max)\n);" };
        var codeDigest = (string)typeof(TrainingTutorService).GetMethod("ReferenceDigest", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(null, [codeSource, taskForDialect(), "Use SQL Server for the application."])!;
        Check(codeDigest.Contains("Id int,") && codeDigest.Contains(");"), "Short SQL declarations and closing syntax are preserved in source context.");
        static TrainingItem taskForDialect() => new(89, null, "Choose SQL data types", "Explain VARCHAR and binary file storage.", "Technical practice", null, "not_started", "sql-types", "en", "technical");
        TrainingCriterion[] rubric = [new(0, "State your own responsibility"), new(0, "Explain a concrete personal action"), new(1, "Give an honest outcome")];
        TrainingCriterionFeedback[] missingGoal = [new(0, true, "I owned the validation", "A clear responsibility."), new(1, true, "I added tests", "A concrete action."), new(2, false, "", "An outcome is missing.")];
        Check(TrainingTutorService.Score(rubric, missingGoal) < 50, "A strong answer on one goal cannot bypass another combined weakness.");
        Check(!TrainingTutorService.ValidFeedback([missingGoal[0] with { Quote = "Invented candidate words" }, missingGoal[1], missingGoal[2]], 3, "I owned the validation. I added tests."),
            "Invented feedback evidence is rejected before scoring.");
        Check(!TrainingTutorService.ValidFeedback([missingGoal[0], missingGoal[0], missingGoal[2]], 3, "I owned the validation."), "Repeated criterion indices cannot inflate a practice grade.");
        var wave = new byte[44 + 16000 * 2 * 20];
        "RIFF"u8.CopyTo(wave); "WAVE"u8.CopyTo(wave.AsSpan(8));
        System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(wave.AsSpan(22), 1);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(24), 16000);
        System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(wave.AsSpan(34), 16);
        for (var index = 44; index < wave.Length; index += 2)
            System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(wave.AsSpan(index), (short)(Math.Sin(index * .1) * 4000));
        var transcript = string.Join(' ', Enumerable.Repeat("practice", 40));
        var measured = TrainingVoiceFeedback.Measure(wave, transcript, true);
        Check(measured is { Ready: true, WordsPerMinute: 120 }, "Delivery pace is calculated from server-side audio duration and the transcript.");
        wave.AsSpan(44 + 16000 * 2 * 8, 16000 * 2 * 4).Clear();
        Check(TrainingVoiceFeedback.Measure(wave, transcript, true) is { Ready: false, LongestPauseSeconds: >= 4 }, "A long measured pause requires another delivery practice attempt.");
        wave.AsSpan(44).Clear();
        Check(!TrainingVoiceFeedback.Measure(wave, transcript, true).Ready, "Silence cannot complete delivery practice.");
        using (var memory = new MemoryCache(new MemoryCacheOptions()))
        using (var fallbackHttp = new HttpClient(new OfficialFallbackHandler()))
        {
            var pages = new OfficialResourceService(fallbackHttp, memory, NullLogger<OfficialResourceService>.Instance);
            var result = await pages.Read(LearningResources.ById("sql-joins")!, CancellationToken.None);
            Check(result is not null && new Uri(result.Topic.Url).Host == "learn.microsoft.com", "A failed W3Schools source falls back to a fetched official lesson.");
        }

        const string reference = "STAR answers explain the situation and responsibility, the candidate's individual action and an honest outcome. Interview practice uses real examples and realistic follow-up questions. Explain your own contribution without inventing achievements. Use brief and specific examples in interview answers.";
        using (var cache = new MemoryCache(new MemoryCacheOptions()))
        using (var docs = new HttpClient(new FixtureHandler(_ => "<main>" + reference + "</main>", "text/html")))
        {
            var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> { ["Ollama:InterviewModel"] = "test:4b" }).Build();
            var lesson = new TrainingLesson("Your examples need a clear personal contribution.", "Explain your responsibility, the action you personally took, and the outcome you can support.",
                ["State your responsibility in one sentence.", "Describe a concrete action and its outcome."], "Hypothetical example: I owned validation, added checks and verified the tests passed.",
                "An interviewer asks about a quality issue on a team project.", "Tell me about a problem you helped solve. What did you do and what happened?",
                [new(0, "State your responsibility in the situation"), new(0, "Describe your concrete personal action"), new(0, "Explain an honest outcome of your action")],
                "Interview practice uses real examples and realistic follow-up questions.");
            Check(!TrainingTutorService.ValidLesson(lesson with { Question = "احكيلي عن مسؤوليتك الشخصية بالمشروع وما كانت النتيجة؟" }, 1, reference, "en"),
                "English training cannot display an Arabic practice question.");
            Check(!TrainingTutorService.ValidLesson(lesson with { Criteria = [lesson.Criteria[0], lesson.Criteria[1], new(0, "Demonstrates correct pronunciation and vocal confidence")] }, 1, reference, "en"),
                "Text-only lesson criteria cannot claim to assess pronunciation or vocal confidence.");
            var calls = 0;
            object Audit(bool accepted = true) => new {
                facts = new[] { new { lessonQuote = lesson.Explanation, role = "teaching", sourceQuote = lesson.SourceQuote,
                    finding = accepted ? "The reference supports specific interview practice." : "Clarify the explanation.", supported = accepted } },
                practice = new { finding = "The question requests the assessed skills.", satisfied = true },
                coverage = new { finding = "The goal is covered.", satisfied = true },
                language = new { finding = "English is used.", satisfied = true },
                candidateHistory = new { finding = "No invented candidate history.", satisfied = true }
            };
            var auditType = typeof(TrainingTutorService).GetNestedType("Review", System.Reflection.BindingFlags.NonPublic)!;
            var acceptedMethod = typeof(TrainingTutorService).GetMethod("AuditAccepted", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
            bool AcceptAudit(System.Text.Json.Nodes.JsonNode value) => (bool)acceptedMethod.Invoke(null,
                [JsonSerializer.Deserialize(value.ToJsonString(), auditType, new JsonSerializerOptions(JsonSerializerDefaults.Web))!, lesson, reference])!;
            var validAudit = System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(Audit()))!;
            Check(AcceptAudit(validAudit), "A supported claim and aligned practice pass the structured lesson audit.");
            var fakeClaim = validAudit.DeepClone(); fakeClaim["facts"]![0]!["lessonQuote"] = "This claim never appeared in the lesson.";
            Check(!AcceptAudit(fakeClaim), "A reviewer cannot reject or approve an invented lesson quotation.");
            var fakeReference = validAudit.DeepClone(); fakeReference["facts"]![0]!["sourceQuote"] = "This evidence never appeared in the reference.";
            Check(!AcceptAudit(fakeReference), "A positive reviewer verdict cannot bypass fabricated source evidence.");
            using var modelHttp = new HttpClient(new FixtureHandler(_ => {
                var call = ++calls;
                object output = call == 1 ? lesson : call == 2 ? Audit() : call % 2 == 0 ? new { assessmentIsAccurate = true, feedback = "" } :
                    new { summary = "Your responsibility, action and outcome are clearly supported.",
                        criteria = new[] { new { index = 0, met = true, quote = "I owned the validation", feedback = "You identified your own responsibility." },
                            new { index = 1, met = true, quote = "I added tests", feedback = "You described a specific personal action." },
                            new { index = 2, met = true, quote = "All tests passed", feedback = "You supplied an observable outcome." } },
                        improvements = new[] { "Explain why the checks addressed the issue." }, improvedAnswer = "I owned the validation, added tests and verified that all tests passed.",
                        followUp = "What did you learn from owning the validation, adding tests and checking their outcome?" };
                return JsonSerializer.Serialize(new { done = true, done_reason = "stop", message = new { content = JsonSerializer.Serialize(output) } });
            })) { BaseAddress = new Uri("http://127.0.0.1:11434/") };
            var model = new OllamaClient(modelHttp, settings, NullLogger<OllamaClient>.Instance);
            var pages = new OfficialResourceService(docs, cache, NullLogger<OfficialResourceService>.Instance);
            var research = new TrainingResearchService(docs, pages, model, cache);
            var tutor = new TrainingTutorService(research, model, cache, NullLogger<TrainingTutorService>.Instance);
            var prepared = await tutor.Prepare(42, task, new("Developer", "junior", "normal", "hr", null, null), "en", CancellationToken.None);
            Check(prepared is not null, "AI training prepares a lesson, realistic scenario and observable criteria.");
            var session = prepared!.Value.Session;
            Check(tutor.Find(prepared.Value.Id, 43, task) is null && tutor.Find(prepared.Value.Id, 42, task with { Description = "Changed objective" }) is null,
                "Training sessions are bound to the candidate and current objectives.");
            const string answer = "I owned the validation. I added tests for invalid inputs. All tests passed after the fix.";
            var first = await tutor.Assess(session, 1, answer, CancellationToken.None);
            Check(first is { Passed: true, Complete: false } && session.Round == 2, "One good answer does not complete interview training.");
            var repeated = await tutor.Assess(session, 1, answer, CancellationToken.None);
            Check(repeated is null && session.Round == 2, "A replayed practice round cannot count twice.");
            var second = await tutor.Assess(session, 2, answer, CancellationToken.None);
            Check(second is { Complete: true } && session.SuccessfulRounds == 2, "Two reviewed successful answers can complete the assessed goals.");
            var deliveryTask = task with { Id = 91, Title = "Practice clear delivery", Description = "Record a clear answer and practise pauses between ideas.", VideoTopic = "delivery" };
            var deliverySession = new TrainingTutorSession(42, deliveryTask, session.Context, "en", true, lesson, [], reference);
            var textOnly = await tutor.Assess(deliverySession, 1, answer, CancellationToken.None);
            Check(textOnly is { Passed: false, Voice.Required: true }, "Text-only answers cannot complete a delivery weakness.");
            var voice = new TrainingVoiceFeedback(true, true, 120, 1, 20);
            await tutor.Assess(deliverySession, 2, answer, CancellationToken.None, voice);
            var recorded = await tutor.Assess(deliverySession, 3, answer, CancellationToken.None, voice);
            Check(recorded is { Complete: true, Voice.Ready: true }, "Delivery completion needs two successful recorded practice rounds.");

            var revisionCalls = 0;
            using var revisionHttp = new HttpClient(new FixtureHandler(_ => {
                var call = ++revisionCalls;
                object value = call % 2 == 1 ? lesson : Audit(call > 2);
                return JsonSerializer.Serialize(new { done = true, done_reason = "stop", message = new { content = JsonSerializer.Serialize(value) } });
            })) { BaseAddress = new Uri("http://127.0.0.1:11434/") };
            var revisionModel = new OllamaClient(revisionHttp, settings, NullLogger<OllamaClient>.Instance);
            var revisionTutor = new TrainingTutorService(research, revisionModel, cache, NullLogger<TrainingTutorService>.Instance);
            var events = new List<TrainingPreparationProgress>();
            var revisedTask = task with { Id = 92 };
            var revised = await revisionTutor.Prepare(42, revisedTask, new("Developer", "junior", "normal", "hr", null, null), "en", CancellationToken.None,
                progress => { events.Add(progress); return Task.CompletedTask; });
            Check(revised is not null && revisionCalls == 4 && events.Any(progress => progress.Stage == "refining"), "A rejected first lesson gets a complete revision and an independent review.");
            Check(events.Last().Percent == 100 && events.Zip(events.Skip(1)).All(pair => pair.First.Percent <= pair.Second.Percent), "Preparation progress is monotonic and reaches 100 only when a verified lesson is ready.");
            events.Clear();
            var cachedLesson = await revisionTutor.Prepare(42, revisedTask, new("Developer", "junior", "normal", "hr", null, null), "en", CancellationToken.None,
                progress => { events.Add(progress); return Task.CompletedTask; });
            Check(cachedLesson?.Id == revised?.Id && revisionCalls == 4 && events is [{ Stage: "ready", Percent: 100 }], "Reopening a verified lesson reports ready immediately without regenerating it.");
            var languageTask = task with { Id = 93, Title = "Practise interview language", Description = "Explain SQL types and CSS terminology clearly.", VideoTopic = "language-en", Category = "Language practice" };
            var sqlTask = task with { Id = 94, Title = "SQL data types", Description = "Choose VARCHAR or BLOB.", VideoTopic = "sql-types", Category = "Technical practice", InterviewType = "technical" };
            Check(LearningResources.IsInterviewTraining(languageTask) && LearningResources.ForTaskTopics(languageTask).All(topic => topic.InterviewSkill) &&
                TrainingLessons.Separate([languageTask, sqlTask]).Count == 2, "Language coaching mentioning SQL/CSS cannot be merged into a programming exam.");
        }

        if (args.Contains("--tutor")) await LiveTutor(task);
        if (args.Contains("--research")) await LiveResearch();
        if (args.Contains("--technical-tutor")) await TechnicalTutor();
        if (args.Contains("--tutor-plan")) await PlanTutor(args);
        if (args.Contains("--source-digest")) await SourceDigest();
    }

    private static async Task SourceDigest()
    {
        using var memory = new MemoryCache(new MemoryCacheOptions());
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        var pages = new OfficialResourceService(http, memory, NullLogger<OfficialResourceService>.Instance);
        var source = await pages.Read(LearningResources.ById("sql-types")!, CancellationToken.None);
        Check(source is not null, "The real W3Schools data-types reference loads.");
        var task = new TrainingItem(-94, null, "Practice interview language", "Rewrite all answers using standard SQL syntax and precise CSS terminology. Replace vague phrases like 'file card' with specific data types (e.g., 'VARCHAR', 'BLOB'). Practice reading technical definitions aloud to improve flow.",
            "Language practice", null, "not_started", "language-en", "en", "technical");
        var digest = (string)typeof(TrainingTutorService).GetMethod("ReferenceDigest", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(null, [source, task, "Build ASP.NET Core applications with SQL Server."])!;
        Console.WriteLine($"Real reference length={source!.Text.Length}; digest length={digest.Length}");
        Console.WriteLine("Source binary rows: " + string.Join(" | ", source.Text.Split('\n').Where(line => line.Contains("varbinary", StringComparison.OrdinalIgnoreCase))));
        Console.WriteLine("Digest binary rows: " + string.Join(" | ", digest.Split('\n').Where(line => line.Contains("varbinary", StringComparison.OrdinalIgnoreCase))));
        Check(digest.Contains("varbinary(max)", StringComparison.OrdinalIgnoreCase), "The real SQL Server digest retains the relevant binary-storage definition.");
        Check(!digest.Contains("BLOB(size)", StringComparison.OrdinalIgnoreCase), "The SQL Server digest excludes MySQL-only binary types.");
    }

    private static async Task PlanTutor(string[] args)
    {
        using var logs = LoggerFactory.Create(builder => builder.AddConsole().SetMinimumLevel(LogLevel.Debug));
        using var memory = new MemoryCache(new MemoryCacheOptions());
        var config = new ConfigurationBuilder().SetBasePath(Environment.CurrentDirectory).AddJsonFile("appsettings.json")
            .AddJsonFile("appsettings.Local.json", optional: true).Build();
        var database = new Database(config);
        using var connection = database.Open();
        using var latest = Database.Command(connection, "SELECT TOP (1) UserId,SourceInterviewId FROM dbo.TrainingPlanItems WHERE SourceInterviewId IS NOT NULL ORDER BY PlanItemId DESC");
        int owner, interview;
        using (var reader = latest.ExecuteReader()) { Check(reader.Read(), "An existing plan is available for read-only diagnosis."); owner = reader.GetInt32(0); interview = reader.GetInt32(1); }
        var store = new JobSeekerStore(database);
        var room = store.Room(owner, interview)!;
        var savedTasks = store.Training(owner, interview);
        Check(store.TrainingHistory(owner).Single(plan => plan.InterviewId == interview).Tasks == savedTasks.Count,
            "Saved training history uses the corrected lesson grouping.");
        var assignedUrls = savedTasks.SelectMany(LearningResources.ForTaskTopics).Where(topic => topic.Available)
            .Select(topic => TrainingLessons.CanonicalUrl(topic.Url)).ToArray();
        Check(assignedUrls.Distinct().Count() == assignedUrls.Length, "Corrected language/coding grouping retains unique assigned lesson links.");
        var context = new TrainingTutorContext(room.Settings.JobTitle, room.Settings.LevelId, room.Settings.DifficultyId,
            room.Settings.TypeId, room.Settings.JobDescription, null);
        using var sourcesHttp = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        using var modelsHttp = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri("http://127.0.0.1:11434/"), Timeout = TimeSpan.FromMinutes(4) };
        var model = new OllamaClient(modelsHttp, config, logs.CreateLogger<OllamaClient>());
        var pages = new OfficialResourceService(sourcesHttp, memory, logs.CreateLogger<OfficialResourceService>());
        var research = new TrainingResearchService(sourcesHttp, pages, model, memory);
        var failures = new List<string>();
        foreach (var task in savedTasks.Where(task => !args.Contains("--technical-only") || !LearningResources.IsInterviewTraining(task)).Take(3))
        {
            var tutor = new TrainingTutorService(research, model, memory, logs.CreateLogger<TrainingTutorService>());
            Console.WriteLine($"Preparing saved lesson: {task.Title}; goals={task.Objectives.Length}; language={task.Language}");
            Console.WriteLine("Objectives: " + string.Join(" | ", task.Objectives));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var ready = await tutor.Prepare(owner, task, context, task.Language ?? "en", CancellationToken.None);
            Console.WriteLine($"Preparation {watch.Elapsed.TotalSeconds:0.0}s; result={(ready is null ? tutor.Failure : "ready")}");
            if (ready is null) { failures.Add(task.Title + ": " + tutor.Failure); continue; }
            Check(true, "The saved training task prepares a verified lesson without changing user progress.");
        }
        Check(failures.Count == 0, "All sampled saved lessons prepare successfully: " + string.Join(" | ", failures));
    }

    private static async Task LiveTutor(TrainingItem task)
    {
        using var logs = LoggerFactory.Create(builder => builder.AddConsole().SetMinimumLevel(LogLevel.Debug));
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var config = new ConfigurationBuilder().SetBasePath(Environment.CurrentDirectory).AddJsonFile("appsettings.json")
            .AddJsonFile("appsettings.Local.json", optional: true).Build();
        using var sourceHttp = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        using var modelHttp = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri("http://127.0.0.1:11434/"), Timeout = TimeSpan.FromMinutes(4) };
        var model = new OllamaClient(modelHttp, config, logs.CreateLogger<OllamaClient>());
        var pages = new OfficialResourceService(sourceHttp, cache, logs.CreateLogger<OfficialResourceService>());
        var research = new TrainingResearchService(sourceHttp, pages, model, cache);
        var tutor = new TrainingTutorService(research, model, cache, logs.CreateLogger<TrainingTutorService>());
        var actualTask = task with { Language = "ar", Title = "توضيح مساهمتي باستخدام STAR", Description = "توضيح مسؤوليتك وخطواتك الشخصية ونتيجة حقيقية بدل إجابة عامة.", VideoTopic = "star" };
        Console.WriteLine("Preparing live Arabic interview coaching...");
        var ready = await tutor.Prepare(-999, actualTask, new("Junior developer", "junior", "normal", "hr", "Team collaboration and delivery", null), "ar", CancellationToken.None);
        Check(ready is not null, "Live Arabic tutor prepares a practical lesson instead of a link-only recommendation. Failure=" + tutor.Failure);
        var session = ready!.Value.Session;
        Check(session.Lesson.Criteria.Any(criterion => System.Text.RegularExpressions.Regex.IsMatch(criterion.Description,
            "نتيج|نتائ|أثر|outcome|result", System.Text.RegularExpressions.RegexOptions.IgnoreCase)),
            "The live rubric explicitly checks the honest outcome required by the assigned goal.");
        Console.WriteLine("Scenario: " + session.Lesson.Scenario + "\nQuestion: " + session.Question);
        Console.WriteLine("Criteria: " + string.Join(" | ", session.Lesson.Criteria.Select(item => item.Description)));
        var weak = await tutor.Assess(session, session.Round, "اشتغلت مع الفريق وكلنا ساعدنا بعض وكان الشغل كويس بشكل عام.", CancellationToken.None);
        Check(weak is { Passed: false }, "A vague live answer cannot complete personal-contribution training. Failure=" + tutor.Failure);
        Console.WriteLine("Feedback: " + weak!.Summary + "\nFollow-up: " + weak.FollowUp);
        var answer = "بمشروع الجامعة كنت مسؤول عن التحقق من بيانات نموذج التسجيل. اكتشفت إن النموذج بقبل بريد ناقص، فكتبت حالات اختبار لمدخلات صحيحة وخاطئة وعدلت التحقق بالواجهة وبالسيرفر، وبعدها راجعت التغيير مع زميلي. لما أعدنا الاختبار رفض النموذج البيانات الخاطئة وظلت الحالات الصحيحة شغالة. تعلمت أبدأ بحالات الاختبار قبل تعديل الكود.";
        var strong = await tutor.Assess(session, session.Round, answer, CancellationToken.None);
        Check(strong is { Passed: true }, "Live tutor recognises the responsibility, action and outcome in the improved answer. Failure=" + tutor.Failure);
        Console.WriteLine($"Specific answer score: {strong!.Score}; feedback: {strong.Summary}");
        Console.WriteLine("No real user progress was changed.");
    }

    private static async Task TechnicalTutor()
    {
        using var logs = LoggerFactory.Create(builder => builder.AddConsole().SetMinimumLevel(LogLevel.Debug));
        using var memory = new MemoryCache(new MemoryCacheOptions());
        var config = new ConfigurationBuilder().SetBasePath(Environment.CurrentDirectory).AddJsonFile("appsettings.json")
            .AddJsonFile("appsettings.Local.json", optional: true).Build();
        using var sourcesHttp = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        using var modelsHttp = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri("http://127.0.0.1:11434/"), Timeout = TimeSpan.FromMinutes(4) };
        var model = new OllamaClient(modelsHttp, config, logs.CreateLogger<OllamaClient>());
        var pages = new OfficialResourceService(sourcesHttp, memory, logs.CreateLogger<OfficialResourceService>());
        var research = new TrainingResearchService(sourcesHttp, pages, model, memory);
        var tutor = new TrainingTutorService(research, model, memory, logs.CreateLogger<TrainingTutorService>());
        var task = new TrainingItem(-95, null, "ASP.NET Core service lifetimes", "Compare scoped and singleton dependency injection lifetimes and avoid capturing a scoped service in a singleton.", "Technical practice", null, "not_started", "dependency-injection", "en", "technical");
        var result = await tutor.Prepare(-999, task, new("ASP.NET Core developer", "intermediate", "normal", "technical", "Build ASP.NET Core APIs", null), "en", CancellationToken.None);
        if (result is null) Console.WriteLine("Rejected technical draft: " + JsonSerializer.Serialize(typeof(TrainingTutorService)
            .GetProperty("LastDraft", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(tutor)));
        Check(result is not null && !result.Value.Session.InterviewSkill && result.Value.Session.Sources.Any(source => new Uri(source.Topic.Url).Host == "learn.microsoft.com"),
            "Technical coaching explains an actual skill and provides a practical scenario grounded in official fallback documentation. Failure=" + tutor.Failure);
        Console.WriteLine("Technical practice question: " + result!.Value.Session.Question);
    }

    private static async Task LiveResearch()
    {
        using var logs = LoggerFactory.Create(builder => builder.AddConsole());
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var config = new ConfigurationBuilder().SetBasePath(Environment.CurrentDirectory).AddJsonFile("appsettings.json")
            .AddJsonFile("appsettings.Local.json", optional: true).Build();
        using var sourceHttp = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        using var modelHttp = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri("http://127.0.0.1:11434/"), Timeout = TimeSpan.FromMinutes(4) };
        var model = new OllamaClient(modelHttp, config, logs.CreateLogger<OllamaClient>());
        var pages = new OfficialResourceService(sourceHttp, cache, logs.CreateLogger<OfficialResourceService>());
        var research = new TrainingResearchService(sourceHttp, pages, model, cache);
        var task = new TrainingItem(-99, null, "TypeScript discriminated unions", "Handle each variant of a discriminated union using its shared literal tag.", "Technical practice", null, "not_started", null, "en", "technical");
        var sources = await research.Resolve(task, CancellationToken.None);
        Check(sources.Length > 0 && sources.All(source => OfficialResourceService.TrustedDocumentation(source.Topic.Url)), "Runtime research discovers and reads a relevant lesson for a skill outside the fixed catalogue. Failure=" + research.Failure);
        Console.WriteLine("Discovered source: " + sources[0].Topic.Url);
        foreach (var id in new[] { "dependency-injection", "async", "aspnet" })
            Check(await pages.Read(LearningResources.ById(id)!, CancellationToken.None) is not null, "Official fallback topic loads: " + id);
    }
}

sealed class OfficialFallbackHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => Task.FromResult(
        request.RequestUri!.Host == "www.w3schools.com" ? new HttpResponseMessage(System.Net.HttpStatusCode.NotFound) :
        new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent("<main>INNER JOIN returns matching rows from both tables. LEFT JOIN retains unmatched rows from the left table. A join condition determines which rows match. SQL joins let a query combine rows from two tables using the relevant columns. Use the matching requirement to select the appropriate join.</main>", System.Text.Encoding.UTF8, "text/html") });
}
