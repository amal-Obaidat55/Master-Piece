using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using SpeakUp.Ai;
using SpeakUp.Models;

var count = 0;
var cvOverlap = ApplicationSkills.Compare(["SQL"], "Skills: SQL, React.js, JavaScript", ["SQL", "React", "Java"], null, []);
Check(cvOverlap.Matched.SequenceEqual(["SQL", "React"]) && cvOverlap.Skills.Length == 3 && cvOverlap.Score == 200m / 3,
    "Profile and CV skills combine without duplicates or matching JavaScript as Java.");
Check(ApplicationSkills.Compare([], "Skills: C#, Docker", [], "Docker and Python", []).Score == 50m, "CV-only application and requirements text support matching.");
Check(ApplicationSkills.Compare([], "No experience with Java", ["Java"], null, []).Score is null &&
    ApplicationSkills.Compare(["SQL"], null, [], null, []).Score is null, "Missing or negated evidence is not a zero score.");
Check(ApplicationSkills.Compare(["SQL"], null, ["Java"], null, []).Score == 0m, "Known skills with no overlap show zero.");
void Check(bool ok, string message) { if (!ok) throw new Exception(message); Console.WriteLine("PASS " + message); count++; }
var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
    ["Ollama:Model"] = "test", ["Ollama:QuizModel"] = "test" }).Build();
var handler = new Responses();
using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") };
var service = new EmployerAiService(new OllamaClient(http, config, NullLogger<OllamaClient>.Instance));
var job = new Job { Title = "Junior QA Engineer", Description = "Test REST APIs and document defects. Work with developers to reproduce issues.",
    Requirements = "SQL basics required. Selenium is preferred, not required.", ExperienceLevel = "Entry-level", Workplace = "Hybrid", Location = "Amman", SalaryRange = "600–800 JOD" };
object Draft(string text) => new { summary = "Organised the role and clarified the requirements.", revisedDescription = text,
    requirements = new[] { "SQL basics required.", "Selenium is preferred, not required." }, recommendations = new[] { "What is the application deadline?" } };
Check(await service.ImproveJob(new Job { Title = job.Title }, CancellationToken.None) is null && handler.Calls == 0, "A title alone never generates invented duties");
Check(EmployerAiService.HasJobDetails(new Job { Title = job.Title, Requirements = job.Requirements }), "Requirements-only drafts can be improved before a description exists");
handler.Queue.Enqueue(Draft(job.Description)); handler.Queue.Enqueue(new { faithful = true, feedback = "All supplied facts are preserved." });
var result = await service.ImproveJob(job, CancellationToken.None);
Check(result is not null && result.Value.Output.Requirements[1].Contains("preferred"), "Verified draft preserves preferred versus required skills");
Check(handler.Inputs[0].GetProperty("job").GetProperty("salaryRange").GetString() == job.SalaryRange, "Pay, workplace and role facts are available to the editor");
Check(job.Description.StartsWith("Test REST") && job.Requirements.StartsWith("SQL basics"), "Improvement never mutates the employer's original job");
Check(result!.Value.Output.Recommendations.Length == 1 && result.Value.Output.Message == "", "Missing details are returned separately from the publishable text");
handler.Queue.Enqueue(Draft("Requires five years of Python and AWS experience.")); handler.Queue.Enqueue(new { faithful = false, feedback = "Invented seniority and technologies." });
handler.Queue.Enqueue(Draft(job.Description)); handler.Queue.Enqueue(new { faithful = true, feedback = "Corrected to supplied facts." });
var corrected = await service.ImproveJob(job, CancellationToken.None);
Check(corrected?.Output.RevisedDescription == job.Description, "Rejected invented facts trigger a corrected draft before display");
Check(handler.Inputs.Any(input => input.TryGetProperty("revision", out var revision) && revision.ValueKind == JsonValueKind.String && revision.GetString()!.Contains("Invented")), "Independent review feedback reaches the revision request");
for (var i = 0; i < 2; i++) { handler.Queue.Enqueue(Draft("We provide guaranteed bonuses and visa sponsorship.")); handler.Queue.Enqueue(new { faithful = false, feedback = "Benefits were not supplied." }); }
var safeFallback = await service.ImproveJob(job, CancellationToken.None);
Check(safeFallback?.Output.RevisedDescription == job.Description &&
    !safeFallback.Value.Output.RevisedDescription.Contains("bonuses"),
    "Repeated unsupported claims fall back to the employer's original wording");
Check(safeFallback!.Value.Output.Summary.Contains("could not be verified"),
    "Fallback clearly explains that the AI rewrite was rejected");
Check(handler.Queue.Count == 0, "All expected generation and verification calls completed");
handler.Queue.Enqueue(new Incomplete()); handler.Queue.Enqueue(Draft(job.Description));
handler.Queue.Enqueue(new { faithful = true, feedback = "Complete on retry." });
Check((await service.ImproveJob(job, CancellationToken.None))?.Output.RevisedDescription == job.Description,
    "Incomplete model output is retried before failing the job draft");
var analytics = new EmployerAnalytics([new EmployerJobMetric(1, "QA Engineer", "open", 30, 4, 3, 1, 0, 0, 0, 0)],
    4, 3, 1, 0, 0, 0, 0, 0, 4);
handler.Queue.Enqueue(new { summary = "Three of four applications await review.",
    recommendations = new[] { "Review the three applications still at the applied stage.",
        "Investigate why no qualified candidates progressed." } });
var copilot = await service.Copilot(analytics, CancellationToken.None);
Check(copilot?.Output.Recommendations.Length >= 1 && copilot.Value.Output.Recommendations[0].Contains("three"),
    "Copilot returns a usable short recommendation");
Check(handler.Inputs[^1].GetProperty("totalApplicants").GetInt32() == 4 &&
    handler.Inputs[^1].GetProperty("jobs")[0].GetProperty("new").GetInt32() == 3,
    "Copilot receives the actual workflow counts");
Check(!copilot!.Value.Output.Recommendations.Any(item => item.Contains("why")) &&
    copilot.Value.Output.Summary.Contains("4 applications"),
    "Unsupported causal claims are removed and the summary uses measured counts");
Check(handler.Queue.Count == 0, "Copilot consumed its model response");
handler.Queue.Enqueue(new { text = "Develop and maintain web applications with the team." });
handler.Queue.Enqueue(new { items = new[] { "Develop web applications", "Maintain web applications" } });
handler.Queue.Enqueue(new { required = new[] { "SQL basics" }, preferred = new[] { "Selenium" } });
handler.Queue.Enqueue(new { description = true, responsibilities = true, requirements = true });
var sections = await service.ImproveJobSections(job, CancellationToken.None);
Check(sections?.Output.Responsibilities.Length == 2 && sections.Value.Output.Preferred.Single() == "Selenium",
    "Separate AI calls return description, responsibilities and classified requirements");
Check(handler.Inputs[^4].TryGetProperty("originalDescription", out _) && !handler.Inputs[^4].TryGetProperty("originalRequirements", out _) &&
    handler.Inputs[^3].TryGetProperty("originalDescription", out _) && !handler.Inputs[^3].TryGetProperty("originalRequirements", out _) &&
    handler.Inputs[^2].TryGetProperty("originalRequirements", out _) && !handler.Inputs[^2].TryGetProperty("originalDescription", out _),
    "Each editor sees only its own source section");
handler.Queue.Enqueue(new { text = "Invented cloud benefit" });
handler.Queue.Enqueue(new { items = new[] { "Invented management duty" } });
handler.Queue.Enqueue(new { required = new[] { "Invented certificate" }, preferred = Array.Empty<string>() });
handler.Queue.Enqueue(new { description = false, responsibilities = false, requirements = false });
var rejectedSections = await service.ImproveJobSections(job, CancellationToken.None);
Check(rejectedSections?.Output.Description == job.Description && rejectedSections.Value.Output.Required.Length == 0 &&
    rejectedSections.Value.Output.Summary.Contains("could not produce a verified improvement"),
    "Rejected sections preserve the employer's original text");
var general = new AdminSettings();
var platform = new AdminSettings();
var schedule = new AdminSettings();
string? Enabled(string _) => null;
string? DisabledJob(string page) => page == "/employer/create-edit-job.html" ? "Admin disabled job editing" : null;
Check(WorkspaceAccess.UnavailableReason("/Employer/AiJob", DisabledJob, general, platform, schedule) == "Admin disabled job editing",
    "A disabled job editor blocks its AI POST action");
Check(WorkspaceAccess.UnavailableReason("/Employer/AiJob", Enabled, general, platform, schedule) is null,
    "Restoring the job editor restores its AI action");
Check(WorkspaceAccess.PageForRoute("/Employer/SaveJob") == WorkspaceAccess.PageForRoute("/Employer/AiJob") &&
    WorkspaceAccess.PageForRoute("/Employer/create-edit-job.html") == WorkspaceAccess.PageForRoute("/Employer/AiJob"),
    "Legacy, current and AI job routes use the same access page");
Check(WorkspaceAccess.UnavailableReason("/Employer/AiCandidate", page => page == "/employer/ai-candidate-matching.html" ? "off" : null,
    general, platform, schedule) == "off", "Candidate matching AI follows its page switch");
Check(WorkspaceAccess.UnavailableReason("/JobSeeker/PrepareTrainingLesson", page => page == "/job seeker/ai-training-plan.html" ? "off" : null,
    general, platform, schedule) == "off", "Training lesson POST follows the training page switch");
var practiceOff = new AdminSettings(new Dictionary<string,string> { ["seeker-practice"] = "off", ["seeker-cv"] = "on" });
var cvOff = new AdminSettings(new Dictionary<string,string> { ["seeker-practice"] = "on", ["seeker-cv"] = "off" });
Check(WorkspaceAccess.UnavailableReason("/JobSeeker/ResearchEmployer", page => page == "/job seeker/interview-setup.html" ? "off" : null,
    general, practiceOff, schedule) is null &&
    WorkspaceAccess.ResearchUnavailableReason("cv", page => page == "/job seeker/interview-setup.html" ? "off" : null, practiceOff) is null &&
    WorkspaceAccess.ResearchUnavailableReason("interview", Enabled, practiceOff) is not null,
    "CV research stays available when interview practice is disabled");
Check(WorkspaceAccess.ResearchUnavailableReason("interview", page => page == "/job seeker/cv-analyzer.html" ? "off" : null, cvOff) is null &&
    WorkspaceAccess.ResearchUnavailableReason("cv", Enabled, cvOff) is not null,
    "Interview research stays available when CV analysis is disabled");
Check(WorkspaceAccess.ResearchUnavailableReason("cv", page => page == "/job seeker/cv-analyzer.html" ? "CV page off" : null, platform) == "CV page off" &&
    WorkspaceAccess.ResearchUnavailableReason("interview", page => page == "/job seeker/interview-setup.html" ? "Setup off" : null, platform) == "Setup off",
    "Each research purpose honors its own admin page switch");
Check(WorkspaceAccess.UnavailableReason("/JobSeeker/ResearchEmployer", Enabled,
    new AdminSettings(new Dictionary<string,string> { ["maintenanceMode"] = "on" }), platform, schedule) is not null,
    "Maintenance still blocks the shared research route");
Check(WorkspaceAccess.UnavailableReason("/JobSeeker/Apply", page => page == "/job seeker/find-jobs.html" ? "off" : null,
    general, platform, schedule) == "off" &&
    WorkspaceAccess.UnavailableReason("/JobSeeker/Apply", page => page == "/job seeker/job-details.html" ? "off" : null,
    general, platform, schedule) == "off", "Applying requires both job discovery and job details access");
Check(WorkspaceAccess.UnavailableReason("/Expert/SaveSession", page => page == "/expert/manage-sessions.html" ? "off" : null,
    general, platform, schedule) == "off", "Published session writes follow the new expert page switch");
Check(WorkspaceAccess.PageForRoute("/JobSeeker/Report") == "/job seeker/report.html" &&
    WorkspaceAccess.PageForRoute("/JobSeeker/MyApplications") == "/job seeker/my-applications.html",
    "Historical reports and applications retain their own access controls");
var flagged = new Job { Status = "open", ReviewStatus = "Flagged" };
Check(!flagged.IsOpen && flagged.StatusLabel == "Flagged for review", "Flagged jobs are not shown as published");
flagged.ReviewStatus = "Reviewed";
Check(flagged.IsOpen, "Reviewing an open job restores visibility without changing its status");
flagged.Status = "closed";
Check(!flagged.IsOpen, "Reviewing a closed job does not republish it");
var openJobSql = typeof(JobStore).GetField("OpenJob", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?
    .GetRawConstantValue()?.ToString();
Check(openJobSql?.Contains("ReviewStatus", StringComparison.Ordinal) == true &&
    openJobSql.Contains("'Flagged'", StringComparison.Ordinal),
    "Database discovery and application filter excludes flagged jobs");
Check(!PracticeDefaults.IsPracticeOption(new AdminOption(1,"interview_type","invented","Invented",null,1,true,null)) &&
    !PracticeDefaults.IsPracticeOption(new AdminOption(2,"language","fr","French",null,1,true,"ltr")) &&
    PracticeDefaults.IsPracticeOption(new AdminOption(3,"language","ar","Arabic",null,1,true,"rtl")),
    "Only supported active AI and voice options reach interview setup");
var bankQuestion = new AdminQuestion(7,"Explain dependency injection",null,"technical",null,true,null,null,"en",null,null,
    "Credit a correct explanation of service lifetimes.");
var exactQuestion = new PracticeQuestion(20,7,"Explain dependency injection",null,120);
Check(PracticeAi.ReviewerReference(exactQuestion,bankQuestion) == bankQuestion.Notes &&
    PracticeAi.ReviewerReference(exactQuestion with { Text = "Describe your project" },bankQuestion) is null &&
    PracticeAi.ReviewerReference(exactQuestion with { Adapted = true },bankQuestion) is null &&
    PracticeAi.ReviewerReference(exactQuestion with { BankId = null },bankQuestion) is null,
    "Private reviewer notes attach only to the unchanged saved bank question");
var published = new AdminCriterion(1,"Accuracy",null,50,true);
var retired = new AdminCriterion(2,"Clarity",null,50,true);
var draftNew = new AdminCriterion(-1,"Evidence",null,40,true);
var addPlan = RubricPublicationPlan.Create([published with { Weight = 60 }, draftNew]);
Check(addPlan.RemovedExistingIds([published.Id, retired.Id]).SequenceEqual([retired.Id]) &&
    !addPlan.RemovedExistingIds([published.Id, retired.Id]).Contains(3),
    "Adding a draft criterion retires only pre-existing removed IDs before insert");
var inserted = draftNew with { Id = 3 };
var editPlan = RubricPublicationPlan.Create([published with { Weight = 60 }, inserted]);
Check(editPlan.RemovedExistingIds([published.Id, inserted.Id]).Length == 0 &&
    editPlan.Items.Where(item => item.Active).Sum(item => item.Weight) == 100,
    "Re-publishing the inserted criterion preserves the 100% live plan");
var deletePlan = RubricPublicationPlan.Create([inserted with { Weight = 100 }]);
Check(deletePlan.RemovedExistingIds([published.Id, inserted.Id]).SequenceEqual([published.Id]),
    "Deleting an old criterion retires it without retiring the retained one");
bool Rejects(Action action) { try { action(); return false; } catch (InvalidOperationException) { return true; } }
Check(Rejects(() => RubricPublicationPlan.Create([published with { Weight = 60 }, retired])) &&
    Rejects(() => addPlan.RemovedExistingIds([retired.Id])),
    "Invalid totals and stale live IDs abort rubric publication");
async Task<(bool Reached, int Status)> Route(string path, string? disabledPage, bool maintenance = false)
{
    var access = new FakeAccessStore(disabledPage, maintenance);
    var services = new ServiceCollection().AddSingleton<IWorkspaceAccessStore>(access).BuildServiceProvider();
    var context = new DefaultHttpContext { RequestServices = services };
    context.Request.Path = path;
    context.Response.Body = new MemoryStream();
    var reached = false;
    await WorkspaceAccess.Check(context, () => { reached = true; return Task.CompletedTask; });
    return (reached, context.Response.StatusCode);
}
Check(await Route("/Employer/AiJob", "/employer/create-edit-job.html") is (false, 503) &&
    await Route("/Employer/AiJob", null) is (true, 200),
    "The actual workspace middleware blocks and restores the AI job endpoint with a mock access store");
Check(await Route("/JobSeeker/Apply", "/job seeker/find-jobs.html") is (false, 503) &&
    await Route("/JobSeeker/Apply", null) is (true, 200),
    "The actual workspace middleware blocks new applications while discovery is disabled");
Check(await Route("/JobSeeker/ResearchEmployer", "/job seeker/interview-setup.html") is (true, 200) &&
    await Route("/JobSeeker/ResearchEmployer", "/job seeker/cv-analyzer.html") is (true, 200) &&
    await Route("/JobSeeker/ResearchEmployer", null, maintenance: true) is (false, 503),
    "Shared research reaches its purpose-specific controller gate except during maintenance");
var slowModel = new SlowModel();
var loader = new OllamaModelLoader(new HttpClient(slowModel) { BaseAddress = new Uri("http://localhost/") }, NullLogger<OllamaModelLoader>.Instance);
using (var leaving = new CancellationTokenSource(50)) await loader.Ready("test", 8192, leaving.Token);
Check(slowModel.Loads == 1 && !slowModel.Cancelled, "A caller that gives up does not stop the model from loading");
var waiting = Task.WhenAll(loader.Ready("test", 8192, CancellationToken.None), loader.Ready("test", 8192, CancellationToken.None));
await Task.Delay(50); slowModel.Finish(); await waiting;
Check(slowModel.Loads == 1, "Requests that arrive while the model loads share one load");
await loader.Ready("test", 8192, CancellationToken.None);
Check(slowModel.Loads == 1, "A loaded model is not loaded again");
await loader.Ready("test", 16384, CancellationToken.None);
Check(slowModel.Loads == 2, "A larger context loads before the answer's time limit starts");
var offline = new OllamaModelLoader(new HttpClient(new Offline()) { BaseAddress = new Uri("http://localhost/") }, NullLogger<OllamaModelLoader>.Instance);
await offline.Ready("test", 8192, CancellationToken.None);
Check(true, "A stopped AI service leaves the normal error handling in charge");
var applicant = new HiringCandidate(1, 1, job.Title, "Lina", "lina@example.test", null, null, null, 0, [], null, null, "applied", null, [], false);
var callsBefore = handler.Calls;
handler.Queue.Enqueue(new { subject = "Your application", message = "Dear Hiring Team,\nThank you, I have decided to decline.\nLina" });
handler.Queue.Enqueue(new { subject = "Your application", message = "Hi Lina,\nThank you for your response. You are not interested.\nThe hiring team" });
var decline = (await service.Message(job, applicant, "Decline", "en", CancellationToken.None))!.Value.Output;
Check(decline.Message.StartsWith("Hi Lina") && decline.Message.Contains("we won't be moving forward") && handler.Calls == callsBefore + 2,
    "A reversed email is rewritten once, then replaced by the reviewed wording");
handler.Queue.Enqueue(new { subject = "Your application", message = "Hi Lina,\nThank you for applying. We will not be moving forward with your application.\nThe hiring team" });
handler.Queue.Enqueue(new { writtenByHiringTeamToCandidate = true, matchesPurpose = true, inventsNothing = true });
var written = (await service.Message(job, applicant, "Decline", "en", CancellationToken.None))!.Value.Output;
Check(written.Message.Contains("We will not be moving forward with your application."), "A correct generated email is kept");
Console.WriteLine($"Passed {count} checks.");
if (args.Contains("--live") || args.Contains("--live-copilot") || args.Contains("--live-long") || args.Contains("--live-sections"))
{
    var liveConfig = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> {
        ["Ollama:Model"] = "qwen3.5:9b-q4_K_M", ["Ollama:QuizModel"] = "qwen3.5:4b" }).Build();
    using var liveHttp = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri("http://127.0.0.1:11434/"), Timeout = TimeSpan.FromMinutes(3) };
    var live = new EmployerAiService(new OllamaClient(liveHttp, liveConfig, new WarningLogger()));
    var timer = System.Diagnostics.Stopwatch.StartNew();
    if (args.Contains("--live"))
    {
        var generated = await live.ImproveJob(job, CancellationToken.None);
        Console.WriteLine($"Live generation: {timer.Elapsed.TotalSeconds:F1}s");
        if (generated is null) throw new Exception(live.JobFailure);
        Console.WriteLine(JsonSerializer.Serialize(generated.Value.Output, new JsonSerializerOptions { WriteIndented = true }));
    }
    if (args.Contains("--live-long") || args.Contains("--live-sections"))
    {
        var detailedJob = new Job
        {
            Title = "Senior Full Stack Developer", Department = "Engineering", EmploymentType = "Full-time",
            Workplace = "On-site", Location = "Amman, Jordan", SalaryRange = "20,000", ExperienceLevel = "Mid-level",
            Description = "We are looking for a Senior Full Stack Developer to design, develop, and maintain scalable web applications. The ideal candidate will work on both front-end and back-end development, collaborate with cross-functional teams, ensure high code quality, and provide technical guidance to junior developers.",
            Requirements = "- Bachelor's degree in Computer Science, Software Engineering, or a related field. - 5+ years of professional software development experience. - Strong knowledge of HTML, CSS, JavaScript, and TypeScript. - Experience with Angular, React, or Vue.js. - Experience with back-end technologies such as C#/.NET Core, Node.js, or Python. - Strong knowledge of SQL and relational databases. - Experience with RESTful APIs and third-party integrations. - Strong understanding of OOP, SOLID principles, and design patterns. - Experience with Git and version control. - Knowledge of Docker, CI/CD, and cloud platforms. - Experience with software testing and debugging."
        };
        if (args.Contains("--live-sections"))
        {
            var sectionResult = await live.ImproveJobSections(detailedJob, CancellationToken.None);
            Console.WriteLine($"Live sections: {timer.Elapsed.TotalSeconds:F1}s");
            if (sectionResult is null) throw new Exception(live.JobFailure);
            Console.WriteLine(JsonSerializer.Serialize(sectionResult.Value.Output, new JsonSerializerOptions { WriteIndented = true }));
        }
        else
        {
        var generated = await live.ImproveJob(detailedJob, CancellationToken.None);
        Console.WriteLine($"Live detailed draft: {timer.Elapsed.TotalSeconds:F1}s");
        if (generated is null) throw new Exception(live.JobFailure);
        Console.WriteLine(JsonSerializer.Serialize(generated.Value.Output, new JsonSerializerOptions { WriteIndented = true }));
        }
    }
    if (args.Contains("--live-copilot"))
    {
        var generated = await live.Copilot(analytics, CancellationToken.None);
        Console.WriteLine($"Live copilot: {timer.Elapsed.TotalSeconds:F1}s");
        if (generated is null) throw new Exception("Copilot returned no suggestions.");
        Console.WriteLine(JsonSerializer.Serialize(generated.Value.Output, new JsonSerializerOptions { WriteIndented = true }));
    }
}

sealed class SlowModel : HttpMessageHandler
{
    private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int loaded;
    public int Loads { get; private set; }
    public bool Cancelled { get; private set; }
    public void Finish() => ready.TrySetResult();
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        if (request.RequestUri!.AbsolutePath == "/api/ps")
            return new(HttpStatusCode.OK) { Content = new StringContent(loaded == 0 ? "{\"models\":[]}" : $"{{\"models\":[{{\"name\":\"test\",\"context_length\":{loaded}}}]}}", System.Text.Encoding.UTF8, "application/json") };
        Loads++;
        using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
        try { await ready.Task.WaitAsync(token); } catch (OperationCanceledException) { Cancelled = true; throw; }
        loaded = body.RootElement.GetProperty("options").GetProperty("num_ctx").GetInt32();
        return new(HttpStatusCode.OK) { Content = new StringContent("{}") };
    }
}
sealed class Offline : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => throw new HttpRequestException("refused");
}
sealed class Responses : HttpMessageHandler
{
    public Queue<object> Queue { get; } = new();
    public List<JsonElement> Inputs { get; } = new();
    public int Calls { get; private set; }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Calls++;
        using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
        using var input = JsonDocument.Parse(body.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!);
        Inputs.Add(input.RootElement.Clone());
        var next = Queue.Dequeue();
        return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new {
            done = true, done_reason = next is Incomplete ? "length" : "stop", message = new { content = JsonSerializer.Serialize(next) }
        }), System.Text.Encoding.UTF8, "application/json") };
    }
}
sealed record Incomplete;

sealed class FakeAccessStore(string? disabledPage, bool maintenance = false) : IWorkspaceAccessStore
{
    public AdminSettings Settings(string scope) => scope == "general" && maintenance
        ? new(new Dictionary<string,string> { ["maintenanceMode"] = "on" }) : new();
    public string? DisabledPage(string page) => page == disabledPage ? "Disabled for this test" : null;
}

sealed class WarningLogger : Microsoft.Extensions.Logging.ILogger<OllamaClient>
{
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel level) => level >= Microsoft.Extensions.Logging.LogLevel.Warning;
    public void Log<TState>(Microsoft.Extensions.Logging.LogLevel level, Microsoft.Extensions.Logging.EventId id,
        TState state, Exception? error, Func<TState, Exception?, string> formatter)
    {
        if (IsEnabled(level)) Console.Error.WriteLine(formatter(state, error));
    }
}
