namespace SpeakUp.Models;

public record AdminJob(int Id, string Title, string Company, string Status, string ReviewStatus, DateTime? Posted,
    DateTime? Expires, int Applications);
public record AdminApplication(int Id, string Candidate, string JobTitle, string Company, string Status,
    decimal? Match, DateTime Applied);
public record AdminJobsPage(IReadOnlyList<AdminJob> Jobs, IReadOnlyList<AdminApplication> Applications);

public record AdminAccountReview(int Id, string Role, string Name, string Email, bool Active, bool EmailConfirmed,
    DateTime Created, string? Organisation, string? Field, string? Website, string? Location, string? About, bool Approved, bool Blocked)
{
    // Accounts that existed before approval was required have no record: they keep working until reviewed.
    public string State => !Active ? "suspended" : Approved ? "approved" : Blocked ? "waiting" : "unreviewed";
}

public record SystemCheck(string Name, bool Ok, string Detail);

public partial class AdminStore
{
    private const string ReviewKey = "account-review:";

    public AdminJobsPage JobsAndApplications() => new(
        Read("""
            SELECT j.JobId,j.Title,c.Name,j.Status,j.ReviewStatus,j.PostedAt,CAST(j.ExpiresAt AS datetime2),
                (SELECT COUNT(*) FROM dbo.JobApplications a WHERE a.JobId=j.JobId)
            FROM dbo.Jobs j JOIN dbo.Companies c ON c.CompanyId=j.CompanyId
            ORDER BY j.PostedAt DESC,j.JobId DESC
            """, r => new AdminJob(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4),
                Date(r, 5), Date(r, 6), r.GetInt32(7))),
        Read("""
            SELECT a.ApplicationId,CONCAT(u.FirstName,' ',u.LastName),COALESCE(a.SubmittedJobTitle,j.Title),
                COALESCE(a.SubmittedCompanyName,c.Name),a.Status,a.MatchScore,a.AppliedAt
            FROM dbo.JobApplications a JOIN dbo.Users u ON u.UserId=a.CandidateUserId
            JOIN dbo.Jobs j ON j.JobId=a.JobId JOIN dbo.Companies c ON c.CompanyId=j.CompanyId
            ORDER BY a.AppliedAt DESC,a.ApplicationId DESC
            """, r => new AdminApplication(r.GetInt32(0), r.GetString(1).Trim(), r.GetString(2), r.GetString(3),
                r.GetString(4), Amount(r, 5), r.GetDateTime(6))));

    public List<AdminAccountReview> AccountReviews()
    {
        var reviews = Content(ReviewKey).ToDictionary(item => item.Key, item => item.Published);
        return Read("""
            SELECT u.UserId,u.Role,CONCAT(u.FirstName,' ',u.LastName),u.Email,u.IsActive,
                CAST(CASE WHEN u.EmailConfirmationRequired=1 AND u.EmailConfirmedAt IS NULL THEN 0 ELSE 1 END AS bit),
                u.CreatedAt,
                CASE WHEN u.Role='employer' THEN c.Name ELSE e.Organization END,
                CASE WHEN u.Role='employer' THEN c.Industry ELSE e.Headline END,
                CASE WHEN u.Role='employer' THEN c.Website END,
                CASE WHEN u.Role='employer' THEN c.Location ELSE e.Location END,
                CASE WHEN u.Role='employer' THEN c.Description ELSE e.Bio END
            FROM dbo.Users u
            LEFT JOIN dbo.ExpertProfiles e ON e.UserId=u.UserId
            OUTER APPLY (SELECT TOP (1) * FROM dbo.Companies x WHERE x.OwnerUserId=u.UserId ORDER BY x.CompanyId) c
            WHERE u.Role IN ('employer','expert')
            ORDER BY u.CreatedAt DESC,u.UserId DESC
            """, r => new AdminAccountReview(r.GetInt32(0), r.GetString(1), r.GetString(2).Trim(), r.GetString(3),
                r.GetBoolean(4), r.GetBoolean(5), r.GetDateTime(6), Text(r, 7), Text(r, 8), Text(r, 9), Text(r, 10),
                Text(r, 11),
                reviews.TryGetValue(ReviewKey + r.GetInt32(0), out var approved) && approved,
                reviews.TryGetValue(ReviewKey + r.GetInt32(0), out var published) && !published));
    }

    // Sign-in reads this: an unapproved record blocks the account.
    public void SetAccountApproval(int account, bool approved, int admin) => SetContent("admin", ReviewKey + account,
        "account-review", approved ? "approved" : "withdrawn", approved, admin);
}
