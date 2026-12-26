using System.Text.Json.Serialization;

namespace SpeakUp.Models;

public record CvRequirement(string Name, string Priority, string PostingEvidence, string Coverage,
    string? ResumeEvidence, string? Assessment, string? NextStep)
{
    [JsonIgnore] public string PriorityLabel => Priority switch
        { "required" => "Must-have", "responsibility" => "Role responsibility", _ => "Preferred" };

    [JsonIgnore] public string CoverageLabel => Coverage switch
    {
        "demonstrated" => "Demonstrated",
        "partial" => "Partial or transferable",
        "listed" => "Listed without context",
        _ => "Evidence not found"
    };

    [JsonIgnore] public int Weight => PriorityWeight(Priority);
    [JsonIgnore] public int Points => CoveragePoints(Coverage);
    [JsonIgnore] public int Earned => Weight * Points;
    internal static int PriorityWeight(string priority) => priority switch { "required" => 3, "responsibility" => 2, _ => 1 };
    internal static int CoveragePoints(string coverage) => coverage switch
        { "demonstrated" => 100, "partial" => 75, "listed" => 50, _ => 0 };
}

public record CvRewrite(string Original, string Suggested);
public record CvReadability(string? Format, int? TotalPages, int? InspectedPages, int? PagesWithText,
    bool HasTables, bool HasTextBoxes, bool HasColumns, bool Truncated, string[] Sections);
public record CvDocument(string Text, CvReadability Readability);
public record CvScoreSection(string Label, decimal Score, int Covered, int Total);

public record CvReview(string? Summary, CvRequirement[] Requirements, CvRewrite[] Rewrites, CvReadability Readability,
    int EvidenceVersion = 0, string[]? GeneralTips = null, EmployerResearch? EmployerResearch = null)
{
    public string? OptimizedSummary { get; init; }
    public string? CompanyName { get; init; }
    public string? CompanyWebsite { get; init; }
    public string? JobPostingUrl { get; init; }
    private static readonly (string Priority, string Label)[] Groups =
        [("required", "Must-have requirements"), ("responsibility", "Role responsibilities"), ("preferred", "Preferred qualifications")];

    [JsonIgnore] public decimal? Score => Requirements.Length == 0 ? null
        : Math.Round(Earned / (decimal)TotalWeight, 1);
    [JsonIgnore] public int Earned => Requirements.Sum(item => item.Earned);
    [JsonIgnore] public int TotalWeight => Requirements.Sum(item => item.Weight);
    [JsonIgnore] public IEnumerable<CvRequirement> ScoreEvidence => Requirements.OrderByDescending(item => item.Weight)
        .ThenByDescending(item => item.Points);
    [JsonIgnore] public IEnumerable<CvRequirement> PriorityEdits => Requirements
        .Where(item => item.Points < 100 && !string.IsNullOrWhiteSpace(item.NextStep))
        .OrderByDescending(item => item.Weight).ThenBy(item => item.Points);

    [JsonIgnore] public IEnumerable<CvScoreSection> Breakdown
    {
        get
        {
            foreach (var (priority, label) in Groups)
            {
                var items = Requirements.Where(item => item.Priority == priority).ToArray();
                if (items.Length != 0)
                    yield return new(label, Math.Round(items.Average(item => (decimal)item.Points), 1),
                        items.Count(item => item.Coverage == "demonstrated"), items.Length);
            }
        }
    }
}
