using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace SpeakUp.Models;

public record EmployerAccess(int OwnerId, int? CompanyId, string Role)
{
    public bool ManageJobs => Role is "owner" or "admin" or "manager";
    public bool ManageTeam => Role is "owner" or "admin";
}

public record HiringCandidate(int Id, int JobId, string JobTitle, string Name, string Email,
    string? Headline, string? Location, string? Summary, decimal? Experience, string[] Skills,
    string? ResumeName, string? ResumeText, string Status, decimal? Match, string[] MatchedSkills,
    bool HasRequiredSkills)
{
    public string Initials => EmployerText.Initials(Name);
    public bool CanInvite => Status is "applied" or "screening" or "interview";
    public string MatchText => Match is decimal score ? $"{score:0.#}%" : "—";
    public string SkillNote => !HasRequiredSkills ? "No job skills identified"
        : Skills.Length == 0 ? "No applicant skills identified"
        : MatchedSkills.Length == 0 ? "No overlap found" : string.Join(", ", MatchedSkills);
}

public record ApplicationSkills(string[] Skills, string[] Required, string[] Matched)
{
    public decimal? Score => Required.Length == 0 || Skills.Length == 0 ? null : 100m * Matched.Length / Required.Length;

    public static ApplicationSkills Compare(string[] profile, string? resume, string[] required,
        string? requirements, IReadOnlyList<string> catalog)
    {
        var comparer = StringComparer.OrdinalIgnoreCase;
        if (required.Length == 0 && !string.IsNullOrWhiteSpace(requirements))
            required = catalog.Where(s => EmployerText.MentionsSkill(requirements, s))
                .Concat(Ai.CvEvidence.NamedTechnologies(requirements)).ToArray();
        var targets = required.DistinctBy(Ai.CvEvidence.CanonicalSkill, comparer).ToArray();
        var skills = profile.Concat(Ai.CvEvidence.ApplicationSkills(resume, catalog.Concat(targets)))
            .DistinctBy(Ai.CvEvidence.CanonicalSkill, comparer).ToArray();
        var names = skills.Select(Ai.CvEvidence.CanonicalSkill).ToHashSet(comparer);
        return new(skills, targets, targets.Where(s => names.Contains(Ai.CvEvidence.CanonicalSkill(s))).ToArray());
    }
}

public record HiringInterview(int Id, int ApplicationId, string Candidate, string Job, string Company,
    DateTime Starts, string Interviewer, string Format, string Status, string? Message)
{
    public string StatusLabel => Status switch
    {
        "pending" => "Awaiting response",
        "confirmed" => "Confirmed",
        "declined" => "Declined",
        "cancelled" => "Cancelled",
        _ => "Completed"
    };
}

public class HiringInvitation
{
    [Range(1, int.MaxValue)] public int Application { get; set; }
    [Range(1, int.MaxValue)] public int Job { get; set; }
    [Required] public DateOnly? Date { get; set; }
    [Required] public TimeOnly? Time { get; set; }
    public string Format { get; set; } = "";
    [Required, StringLength(100)] public string Interviewer { get; set; } = "";
    [StringLength(1000)] public string? Message { get; set; }
}

public class EmployerSettings
{
    [Required, StringLength(100)] public string Name { get; set; } = "";
    [Required, EmailAddress, StringLength(255)] public string Email { get; set; } = "";
    public string Language { get; set; } = "en";
    public string TimeZone { get; set; } = "Asia/Amman";
    public bool NewApplications { get; set; } = true;
    public bool InterviewUpdates { get; set; } = true;
    public bool CandidateMatches { get; set; }
}

public record HiringTeamMember(int Id, string Name, string Email, string Role, string Company, bool Accepted);

public static class EmployerText
{
    public static readonly (string Value, string Label)[] Stages =
    [
        ("applied", "Applied"), ("screening", "Screening"), ("interview", "Interview"),
        ("offer", "Offer"), ("hired", "Hired"), ("rejected", "Rejected")
    ];

    public static string Stage(string status) => status == "withdrawn" ? "Withdrawn"
        : Stages.FirstOrDefault(stage => stage.Value == status).Label ?? status;

    public static string Initials(string name) => string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Take(2).Select(part => char.ToUpperInvariant(part[0])));

    public static bool MentionsSkill(string requirements, string skill) => Regex.IsMatch(requirements,
        $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(skill)}(?![\p{{L}}\p{{N}}])", RegexOptions.IgnoreCase);

    public static DateTime Local(DateTime utc, string zone) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), TimeZoneInfo.FindSystemTimeZoneById(zone));
}
