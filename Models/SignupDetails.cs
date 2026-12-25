using System.ComponentModel.DataAnnotations;

namespace SpeakUp.Models;

/// <summary>What each account type tells us about itself while signing up.</summary>
public class SignupDetails
{
    public static readonly string[] Industries = ["Software & Technology", "Finance", "Healthcare"];
    public static readonly string[] Sizes = ["1–50 employees", "51–200 employees", "201–1,000 employees"];

    // Trainee
    public string? DesiredRole { get; set; }

    // Company
    public string? CompanyName { get; set; }
    public string? CompanyEmail { get; set; }
    public string? Industry { get; set; }
    public string? CompanySize { get; set; }
    /// <summary>"on" when the person waits for a team invitation, so no new company is created.</summary>
    public string? JoiningTeam { get; set; }

    // Expert
    public string? Title { get; set; }
    public string? Organization { get; set; }
    public int? Experience { get; set; }

    public bool CreatesCompany => JoiningTeam != "on";

    /// <summary>Trims the values and returns what is wrong for this account type, or null.</summary>
    public string? Check(string role)
    {
        DesiredRole = Clean(DesiredRole);
        CompanyName = Clean(CompanyName);
        CompanyEmail = Clean(CompanyEmail);
        Industry = Clean(Industry);
        CompanySize = Clean(CompanySize);
        Title = Clean(Title);
        Organization = Clean(Organization);
        return role switch
        {
            "job_seeker" when DesiredRole?.Length > 150 => "Check the job you want.",
            "employer" when CreatesCompany && (CompanyName is not { Length: >= 2 and <= 200 }
                || CompanyEmail is not { Length: <= 255 } || !new EmailAddressAttribute().IsValid(CompanyEmail)
                || Industry is not null && !Industries.Contains(Industry)
                || CompanySize is not null && !Sizes.Contains(CompanySize)) => "Check your company name and email.",
            "expert" when Title is not { Length: >= 2 and <= 200 } || Organization?.Length > 200
                || Experience is not (>= 0 and <= 80) => "Check your professional title and years of experience.",
            _ => null
        };
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
