using System.ComponentModel.DataAnnotations;

namespace SpeakUp.Models;

public class Job
{
    public int Id { get; set; }

    [Required, StringLength(200)]
    public string Title { get; set; } = "";

    [Required, StringLength(12000)]
    public string Description { get; set; } = "";

    [StringLength(150)]
    public string? Location { get; set; }

    [StringLength(30)]
    public string? EmploymentType { get; set; }

    [StringLength(30)]
    public string? Workplace { get; set; }

    [StringLength(60)]
    public string? Department { get; set; }

    [StringLength(60)]
    public string? ExperienceLevel { get; set; }

    [StringLength(12000)]
    public string? Requirements { get; set; }

    [StringLength(150)]
    public string? SalaryRange { get; set; }

    [StringLength(100)]
    public string? HiringManager { get; set; }

    public DateTime? Deadline { get; set; }
    public DateTime? Posted { get; set; }
    public string? Company { get; set; }
    public string Status { get; set; } = "draft";
    public string? ReviewStatus { get; set; }
    public bool Saved { get; set; }
    public int? ApplicationId { get; set; }
    public bool Applied => ApplicationId.HasValue;
    public JobFit? Fit { get; set; }
    public int Applicants { get; set; }
    public int Views { get; set; }
    public bool IsOpen => Status == "open" && ReviewStatus != "Flagged" && (Deadline is null || Deadline.Value.Date >= DateTime.UtcNow.Date);

    public string StatusLabel => Status switch
    {
        "open" => ReviewStatus == "Flagged" ? "Flagged for review" : IsOpen ? "Published" : "Closed",
        "paused" => "Paused",
        "closed" => "Closed",
        "removed" => "Removed",
        _ => "Draft"
    };

    public string? EmploymentLabel => EmploymentType switch
    {
        "full_time" => "Full-time",
        "part_time" => "Part-time",
        _ => EmploymentType
    };

    public string? WorkplaceLabel => Workplace switch
    {
        "remote" => "Remote",
        "hybrid" => "Hybrid",
        "on_site" or "onsite" => "On-site",
        _ => Workplace
    };
}

public record JobFit(decimal Score, decimal CvScore, decimal? PracticeScore, int Demonstrated, int Total);

public record ApplicationRow(int JobId, string Title, string Company, string Status, DateTime Date,
    string Candidate, string? Headline, decimal? Match, int Id, DateTime Updated)
{
    public string StatusLabel => Status switch
    {
        "applied" => "New",
        "interview" => "Interview",
        "offer" => "Offer",
        "hired" => "Hired",
        "rejected" => "Rejected",
        "withdrawn" => "Withdrawn",
        _ => "In review"
    };

    public string CandidateStatus => Status == "applied" ? "In review" : StatusLabel;
}
