using SpeakUp.Models;

var previous = new PracticeComparisonSession(1, "Previous", "technical", "en", DateTime.UtcNow.AddDays(-1), null);
var latest = previous with { Id = 2, Title = "Latest", Completed = DateTime.UtcNow };
var example = Answer("Describe a specific instance when you improved a system.", text: "I set up a cache.", action: "Set up a cache");
var technical = Answer("How does the cache work?", transcript: "I configured the cache.", action: "Configured the cache");
var empty = Answer("How did you measure it?", text: " ");
var previousReport = Report(previous, 60, [new("Clarity", 58, null), new("Relevance", 64, null)], [example, technical, empty]);
var latestReport = Report(latest, 77, [new("Relevance", 84, null)], [technical, technical, empty]);

var comparison = Compare(previousReport, latestReport);
Check(comparison.UsesAllAnswers && comparison.PreviousStarAnswers == 2 && comparison.LatestStarAnswers == 2,
    "A sparse set of example prompts uses both typed answers and transcripts on the same basis.");
Check(comparison.Metrics.Where(metric => metric.IsPercentage).All(metric => metric.Previous.HasValue && metric.Latest.HasValue),
    "Both interviews show all four STAR percentages when there are enough usable answers.");
Check(comparison.Metrics.Single(metric => metric.Label == "Action") is { Previous: 100, Latest: 100 },
    "STAR counts supporting answers over the number of included answers.");
Check(comparison.Metrics.Single(metric => metric.Label == "Answer relevance") is { Previous: 64, Latest: 84, Change: 20 },
    "The table uses a criterion scored in both reports even when an older report has a clarity score.");

comparison = Compare(previousReport with { Answers = [example, example, technical] }, latestReport with { Answers = [example, example] });
Check(!comparison.UsesAllAnswers && comparison.PreviousStarAnswers == 2 && comparison.LatestStarAnswers == 2,
    "Two interviews with enough example answers both use the example subset.");

comparison = Compare(previousReport, latestReport with { Answers = [technical, empty], Scores = [] });
Check(comparison.LatestStarAnswers == 1 && comparison.Metrics.Where(metric => metric.IsPercentage).All(metric => metric.Latest is null),
    "One usable answer remains distinguishable from an interview with no answer text.");
Check(comparison.Metrics.Single(metric => metric.Label == "Interview score") is { Previous: 60, Latest: 77 },
    "Reports without a shared criterion use the saved interview scores.");

comparison = Compare(previousReport, latestReport with { Answers = [empty] });
Check(comparison.LatestStarAnswers == 0 && comparison.Metrics.Where(metric => metric.IsPercentage).All(metric => metric.Latest is null),
    "Missing answer text does not become a zero STAR percentage.");

PracticeComparison Compare(AdminReport previousData, AdminReport latestData) =>
    PracticeComparison.Create(previous, latest, previousData, latestData, []);

static AdminReport Report(PracticeComparisonSession session, decimal score, IReadOnlyList<AdminReportScore> details,
    IReadOnlyList<AdminReportAnswer> answers) => new(
    new(session.Id, "Candidate", session.Title, session.Type, "completed", score, session.Completed, true),
    null, null, null, null, details, answers, null);

static AdminReportAnswer Answer(string question, string? text = null, string? transcript = null, string? action = null) =>
    new(question, text, null, null, null, null, null, action, null, transcript, null);

static void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException(description);
    Console.WriteLine($"PASS {description}");
}
