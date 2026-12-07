namespace SpeakUp.Models;

public record PracticeComparisonSession(int Id, string Title, string Type, string? Language, DateTime Completed, DateTime? Deadline,
    string? Level = null, string? Difficulty = null);

public record PracticeComparisonMetric(string Label, decimal? Previous, decimal? Latest, bool IsPercentage)
{
    public decimal? Change => Latest - Previous;
}

public sealed record PracticeComparison(PracticeComparisonSession Previous, PracticeComparisonSession Latest,
    IReadOnlyList<PracticeComparisonMetric> Metrics, int PreviousStarAnswers, int LatestStarAnswers,
    IReadOnlyList<string> Tips, IReadOnlyList<TrainingItem> PendingTasks, bool HasPlan,
    bool UsesAllAnswers)
{
    private static readonly (string Label, Func<AdminReportAnswer, string?> Excerpt, string Tip)[] StarParts =
    [
        ("Situation", answer => answer.Situation, "Open with one sentence explaining the situation and why it mattered."),
        ("Task", answer => answer.Task, "Name the goal and say what you were personally responsible for."),
        ("Action", answer => answer.Action, "Describe the steps you took and why you chose them."),
        ("Result", answer => answer.Result, "Finish with a concrete outcome. Include a number if you can verify it.")
    ];

    public const int MinimumStarAnswers = 2;
    public bool DifferentSettings => !Comparable(Previous, Latest);

    public static bool Comparable(PracticeComparisonSession previous, PracticeComparisonSession latest) =>
        string.Equals(previous.Type, latest.Type, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(previous.Language ?? "en", latest.Language ?? "en", StringComparison.OrdinalIgnoreCase) &&
        string.Equals(previous.Level, latest.Level, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(previous.Difficulty, latest.Difficulty, StringComparison.OrdinalIgnoreCase);

    public static PracticeComparisonSession? Prior(IReadOnlyList<PracticeComparisonSession> recent) => recent.Count < 2 ? null :
        recent.Skip(1).FirstOrDefault(item => Comparable(item, recent[0])) ?? recent[1];

    public static PracticeComparison Create(PracticeComparisonSession previous, PracticeComparisonSession latest,
        AdminReport previousReport, AdminReport latestReport, IReadOnlyList<TrainingItem> plan)
    {
        var previousText = AnswersWithText(previousReport);
        var latestText = AnswersWithText(latestReport);
        var previousExamples = ExampleAnswers(previousReport, previousText);
        var latestExamples = ExampleAnswers(latestReport, latestText);
        var usesAllAnswers = previousExamples.Length < MinimumStarAnswers || latestExamples.Length < MinimumStarAnswers;
        var previousAnswers = usesAllAnswers ? previousText : previousExamples;
        var latestAnswers = usesAllAnswers ? latestText : latestExamples;
        var star = StarParts.Select(part => new PracticeComparisonMetric(part.Label,
            Coverage(previousAnswers, answer => HasExcerpt(answer, part.Excerpt), MinimumStarAnswers),
            Coverage(latestAnswers, answer => HasExcerpt(answer, part.Excerpt), MinimumStarAnswers), IsPercentage: true)).ToArray();
        var scores = new[] { ("Clarity", "Answer clarity"), ("Structure", "Answer structure"),
            ("Relevance", "Answer relevance"), ("Accuracy and completeness", "Accuracy and completeness") }
            .Select(pair => new PracticeComparisonMetric(pair.Item2, Score(previousReport, pair.Item1), Score(latestReport, pair.Item1), false))
            .ToArray();
        var score = scores.FirstOrDefault(metric => metric.Previous.HasValue && metric.Latest.HasValue)
            ?? new PracticeComparisonMetric("Interview score", previousReport.Interview.Score, latestReport.Interview.Score, false);
        var metrics = score.Previous.HasValue || score.Latest.HasValue ? star.Append(score).ToArray() : star;
        var tips = new List<string>();
        var weakest = star.Where(metric => metric.Latest is < 100).OrderBy(metric => metric.Latest)
            .ThenBy(metric => metric.Change ?? 0).FirstOrDefault();
        if (weakest is not null)
            tips.Add($"Rehearse one answer aloud. {StarParts.Single(part => part.Label == weakest.Label).Tip}");
        if (tips.Count == 0)
            tips.AddRange(AdminReport.Lines(latestReport.Improvements).Where(tip => !string.IsNullOrWhiteSpace(tip)).Take(1));

        var pending = plan.Where(item => item.Status != "completed").Take(2).ToArray();
        return new(previous, latest, metrics, previousAnswers.Length, latestAnswers.Length, tips, pending, plan.Count > 0, usesAllAnswers);
    }

    private static AdminReportAnswer[] AnswersWithText(AdminReport report) => report.Answers
        .Where(answer => !string.IsNullOrWhiteSpace(answer.ReviewText))
        .Select(answer => answer.WithStarEvidence(report.Interview.Type, includeUnprompted: true)).ToArray();

    private static AdminReportAnswer[] ExampleAnswers(AdminReport report, AdminReportAnswer[] answers) =>
        answers.Where(answer => InterviewStar.Applies(report.Interview.Type, answer.Question)).ToArray();

    private static AdminReportAnswer[] StarAnswers(AdminReport report)
    {
        return report.Answers.Where(answer =>
            !string.IsNullOrWhiteSpace(answer.ReviewText) &&
            (answer.Score.HasValue || answer.HasStarEvidence || !string.IsNullOrWhiteSpace(answer.Feedback)) &&
            (answer.HasStarEvidence || InterviewStar.Applies(report.Interview.Type, answer.Question))).ToArray();
    }

    public static decimal? CompleteStarCoverage(AdminReport report) =>
        Coverage(StarAnswers(report), answer => StarParts.All(part => HasExcerpt(answer, part.Excerpt)), MinimumStarAnswers);

    private static bool HasExcerpt(AdminReportAnswer answer, Func<AdminReportAnswer, string?> excerpt) =>
        !string.IsNullOrWhiteSpace(excerpt(answer));

    private static decimal? Coverage(AdminReportAnswer[] answers, Func<AdminReportAnswer, bool> includes, int minimum = 1) => answers.Length < minimum
        ? null : Math.Round(answers.Count(includes) * 100m / answers.Length, 1);

    private static decimal? Score(AdminReport report, string name) => report.Scores
        .FirstOrDefault(score => score.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && score.Score is >= 0 and <= 100)
        is { } result ? Math.Round(result.Score, 1) : null;

}
