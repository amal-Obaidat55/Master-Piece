using System.ComponentModel.DataAnnotations;

namespace SpeakUp.Models;

public sealed record EmployerJobMetric(int JobId, string Title, string Status, int Views, int Applicants,
    int New, int Screening, int Interviews, int Offers, int Hired, int Rejected);

public sealed record EmployerAnalytics(IReadOnlyList<EmployerJobMetric> Jobs, int TotalApplicants,
    int New, int Screening, int Interviews, int Offers, int Hired, int Rejected,
    decimal ConversionRate, decimal AverageApplicantsPerJob);

public sealed class HiringScorecardInput
{
    [Range(1, 5)] public int? Skills { get; set; }
    [Range(1, 5)] public int? Experience { get; set; }
    [Range(1, 5)] public int? Communication { get; set; }
    [Range(1, 5)] public int? RoleFit { get; set; }
    [StringLength(2400)] public string? Notes { get; set; }
}

public sealed record HiringScorecard(int Skills, int Experience, int Communication, int RoleFit, string? Notes,
    DateTime Updated)
{
    public decimal Average => Math.Round((Skills + Experience + Communication + RoleFit) / 4m, 1);
}

public sealed record HiringScorecardReview(string Evaluator, HiringScorecard Scorecard);

public sealed class EmployerMessageInput
{
    [Range(1, int.MaxValue)] public int Application { get; set; }
    [Required, StringLength(180)] public string Subject { get; set; } = "";
    [Required, StringLength(5000)] public string Body { get; set; } = "";
}

public sealed record EmployerMessage(int Id, int ApplicationId, string Candidate, string Job, string Subject,
    string Body, DateTime SentAt, string Sender);

public sealed record EmployerAiOutput(string Summary, string[] Strengths, string[] Gaps, string[] Evidence,
    string RevisedDescription, string[] Requirements, string[] Questions, string Subject, string Message,
    string[] Recommendations);
