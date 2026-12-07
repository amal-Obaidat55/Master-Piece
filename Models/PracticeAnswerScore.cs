namespace SpeakUp.Models;

internal readonly record struct PracticeAnswerScore(int? Accuracy, int Relevance, int? Specificity, int? Structure)
{
    private const string AccuracyLabel = "Accuracy and completeness";
    private static readonly (string Name, int Weight, Func<PracticeAnswerScore, int?> Value)[] Factors =
    [
        (AccuracyLabel, 50, score => score.Accuracy),
        ("Relevance", 30, score => score.Relevance),
        ("Specificity", 12, score => score.Specificity),
        ("Structure", 8, score => score.Structure)
    ];

    public bool IsValid => Accuracy is >= 0 and <= 100 && Relevance is >= 0 and <= 100 &&
        Specificity is null or (>= 0 and <= 100) && Structure is null or (>= 0 and <= 100);

    public decimal Total
    {
        get
        {
            var score = this;
            var applicable = Factors.Where(factor => factor.Value(score).HasValue).ToArray();
            return Math.Round(applicable.Sum(factor => factor.Weight * factor.Value(score)!.Value) /
                (decimal)applicable.Sum(factor => factor.Weight), 2);
        }
    }

    public static IEnumerable<ReportCriterion> Breakdown(IEnumerable<PracticeAnswerScore> answers)
    {
        var scores = answers.ToArray();
        foreach (var factor in Factors)
            if (scores.Select(score => (decimal?)factor.Value(score)).Average() is decimal average)
                yield return new(factor.Name, Math.Round(average, 2));
    }

    public static string? StandardCriterion(string name)
    {
        if (name.Equals("Accuracy", StringComparison.OrdinalIgnoreCase)) return AccuracyLabel;
        return Factors.FirstOrDefault(factor => factor.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Name;
    }
}
