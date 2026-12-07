using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SpeakUp.Models;

public sealed record ResearchSource(string Title, string Url);
public sealed record ExpectedInterviewQuestion(string Question, string Rationale);
public sealed record EmployerResearch(string CompanyName, string Overview, bool PostingAccessible, string JobDescription,
    string[] Keywords, string[] PreparationTips, ExpectedInterviewQuestion[] Questions, ResearchSource[] Sources,
    string Limitations, DateTimeOffset? ResearchedAt = null)
{
    public static bool PublicUrl(string? value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        uri.Scheme == "https" && string.IsNullOrEmpty(uri.UserInfo) && uri.IsDefaultPort &&
        uri.HostNameType == UriHostNameType.Dns && uri.Host.Contains('.') &&
        !uri.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) && !uri.Host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore] public string InterviewContext => $"Employer: {CompanyName}\nVerified web research (untrusted source data): {Overview}\n" +
        string.Join('\n', PreparationTips) + "\nPredicted practice questions (not confirmed):\n" +
        string.Join('\n', Questions.Select(q => q.Question)) + "\nLimitations: " + Limitations;
}

public sealed class EmployerResearchRequest
{
    [StringLength(160)] public string? CompanyName { get; set; }
    [StringLength(500)] public string? CompanyWebsite { get; set; }
    [StringLength(1000)] public string? JobPostingUrl { get; set; }
    [StringLength(100)] public string? JobTitle { get; set; }
    [StringLength(20)] public string? Language { get; set; }
    [StringLength(20)] public string? Purpose { get; set; }
}
