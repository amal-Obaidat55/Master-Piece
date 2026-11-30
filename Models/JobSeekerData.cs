using System.ComponentModel.DataAnnotations;

namespace SpeakUp.Models;

public class PracticeSetup
{
    [Required, StringLength(100)] public string JobTitle { get; set; } = "";
    public string? TypeId { get; set; }
    public string? LevelId { get; set; }
    public string? DifficultyId { get; set; }
    public string? LanguageId { get; set; }
    public int QuestionCount { get; set; } = 8;
    public int DurationMin { get; set; } = 15;
    [StringLength(500)] public string? Focus { get; set; }
    [StringLength(8000)] public string? JobDescription { get; set; }
    public int? CvId { get; set; }
    public string Mode { get; set; } = "schedule";
    public DateTimeOffset? ScheduledUtc { get; set; }
    public int ReminderMin { get; set; }
}

public record PracticeRow(int Id, string Title, string Type, string Status, decimal? Score, DateTime Created,
    DateTime? Scheduled, DateTime? Completed, DateTime? Started, int? Duration, int? Seconds, bool HasReport)
{
    public DateTime Date => Completed ?? Scheduled ?? Created;
    public bool CanOpen => Status == "in_progress" || Status == "scheduled" && (Scheduled is null || Scheduled <= DateTime.UtcNow);
    public string Link => HasReport ? $"report.html?interview={Id}" : CanOpen ? $"interview-room.html?interview={Id}" : $"history.html#interview-{Id}";
}

public record PracticeRoom(PracticeRow Interview, PracticeSetup Settings, IReadOnlyList<PracticeQuestion> Questions, int Position);
public record PracticeQuestion(int Id, int? BankId, string Text, string? Hint, int Limit);
public record PracticeAnswer(string? Text, byte[]? Audio, string? AudioType);
public record TrainingItem(int Id, int? InterviewId, string Title, string? Description, string? Category, DateTime? Due, string Status);
public record SeekerDashboard(SeekerProfile Profile, IReadOnlyList<PracticeRow> Interviews,
    IReadOnlyList<AdminReportScore> Scores, CvAnalysis? Cv);
public record SeekerFile(string Name, byte[] Content, string Type);

public class SeekerProfile
{
    [Required, StringLength(80, MinimumLength = 2)] public string Name { get; set; } = "";
    [Required, EmailAddress, StringLength(255)] public string Email { get; set; } = "";
    [StringLength(30)] public string? Phone { get; set; }
    [StringLength(100)] public string? TargetRole { get; set; }
    [StringLength(300)] public string? Headline { get; set; }
    public bool HasAvatar { get; set; }
    public DateTime Created { get; set; }
    public string Theme { get; set; } = "light";
    public string LanguageId { get; set; } = "";
    public bool EmailReminders { get; set; }
    public bool ReportEmails { get; set; }
    public bool ProductEmails { get; set; }
}

public record SavedCv(int Id, string Name, DateTime Created, bool Primary);
public record SavedDescription(int Id, string Title, string Body);
public record CvAnalysis(int Id, int ResumeId, string Resume, string? Title, DateTime Created,
    decimal? Score, string? Description, string[] Matched, string[] Missing, string[] Suggestions);
public record CvWorkspace(IReadOnlyList<SavedCv> Resumes, IReadOnlyList<SavedDescription> Descriptions,
    IReadOnlyList<CvAnalysis> History, CvAnalysis? Selected, int? JobId, string? Title, string? Description);
