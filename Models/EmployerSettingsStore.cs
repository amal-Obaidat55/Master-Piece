using Microsoft.Data.SqlClient;

namespace SpeakUp.Models;

public partial class EmployerStore
{
    public EmployerSettings Settings(int user) => Read("""
        SELECT CONCAT(u.FirstName, ' ', u.LastName), u.Email, COALESCE(s.LanguageCode, 'en'),
            COALESCE(s.EmployerTimeZone, 'Asia/Amman'), ISNULL(s.NotifyNewApplications, 1),
            ISNULL(s.NotifyHiringInterviews, 1), ISNULL(s.NotifyCandidateMatches, 0)
        FROM dbo.Users u LEFT JOIN dbo.UserSettings s ON s.UserId = u.UserId WHERE u.UserId = @user
        """, r => new EmployerSettings
        {
            Name = r.GetString(0).Trim(), Email = r.GetString(1), Language = r.GetString(2), TimeZone = r.GetString(3),
            NewApplications = r.GetBoolean(4), InterviewUpdates = r.GetBoolean(5), CandidateMatches = r.GetBoolean(6)
        }, ("@user", user)).Single();

    public bool SaveSettings(int user, EmployerSettings settings)
    {
        var names = settings.Name.Trim().Split(' ', 2, StringSplitOptions.TrimEntries);
        try
        {
            return Result("""
                SET NOCOUNT ON;
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;
                UPDATE dbo.Users SET FirstName = @first, LastName = @last, Email = @email, UpdatedAt = SYSUTCDATETIME()
                    ,EmailConfirmedAt=CASE WHEN Email<>@email THEN NULL ELSE EmailConfirmedAt END
                    ,EmailConfirmationSentAt=CASE WHEN Email<>@email THEN NULL ELSE EmailConfirmationSentAt END
                    ,EmailConfirmationCodeHash=CASE WHEN Email<>@email THEN NULL ELSE EmailConfirmationCodeHash END
                WHERE UserId = @user AND Role = 'employer';
                IF NOT EXISTS (SELECT 1 FROM dbo.UserSettings WITH (UPDLOCK, HOLDLOCK) WHERE UserId = @user)
                    INSERT dbo.UserSettings (UserId) VALUES (@user);
                UPDATE dbo.UserSettings SET LanguageCode = @language, EmployerTimeZone = @zone,
                    NotifyNewApplications = @applications, NotifyHiringInterviews = @interviews,
                    NotifyCandidateMatches = @matches, UpdatedAt = SYSUTCDATETIME() WHERE UserId = @user;
                COMMIT;
                SELECT 1;
                """, ("@user", user), ("@first", names[0]), ("@last", names.Length == 2 ? names[1] : ""),
                ("@email", settings.Email.Trim()), ("@language", settings.Language), ("@zone", settings.TimeZone),
                ("@applications", settings.NewApplications), ("@interviews", settings.InterviewUpdates),
                ("@matches", settings.CandidateMatches));
        }
        catch (SqlException error) when (error.Number is 2601 or 2627)
        {
            return false;
        }
    }

    public List<HiringTeamMember> Team(int owner, int? company) => Read("""
        SELECT u.UserId, CONCAT(u.FirstName, ' ', u.LastName), u.Email, 'owner', c.Name, CAST(1 AS BIT)
        FROM dbo.Users u LEFT JOIN dbo.Companies c ON c.CompanyId = @company WHERE u.UserId = @owner
        UNION ALL
        SELECT u.UserId, CONCAT(u.FirstName, ' ', u.LastName), u.Email, tm.Role, c.Name,
            CAST(CASE WHEN tm.AcceptedAt IS NOT NULL THEN 1 ELSE 0 END AS BIT)
        FROM dbo.CompanyTeamMembers tm JOIN dbo.Users u ON u.UserId = tm.UserId JOIN dbo.Companies c ON c.CompanyId = tm.CompanyId
        WHERE tm.CompanyId = @company AND u.Role = 'employer' AND u.IsActive = 1
        """, TeamMember, ("@owner", owner), ("@company", company));

    public HiringTeamMember? TeamInvitation(int user) => Read("""
        SELECT owner.UserId, CONCAT(owner.FirstName, ' ', owner.LastName), owner.Email, tm.Role, c.Name, CAST(0 AS BIT)
        FROM dbo.CompanyTeamMembers tm JOIN dbo.Companies c ON c.CompanyId = tm.CompanyId
        JOIN dbo.Users owner ON owner.UserId = c.OwnerUserId
        WHERE tm.UserId = @user AND tm.AcceptedAt IS NULL AND owner.IsActive = 1 AND owner.Role = 'employer'
        """, TeamMember, ("@user", user)).SingleOrDefault();

    public bool InviteTeamMember(int company, string email, string role) => Result("""
        SET NOCOUNT ON;
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;
        DECLARE @member INT = (SELECT UserId FROM dbo.Users WITH (UPDLOCK) WHERE Email = @email AND Role = 'employer' AND IsActive = 1);
        IF @member IS NULL OR EXISTS (SELECT 1 FROM dbo.Companies WITH (UPDLOCK, HOLDLOCK) WHERE OwnerUserId = @member)
            OR EXISTS (SELECT 1 FROM dbo.CompanyTeamMembers WITH (UPDLOCK, HOLDLOCK) WHERE UserId = @member)
        BEGIN
            COMMIT;
            SELECT 0;
            RETURN;
        END;
        INSERT dbo.CompanyTeamMembers (UserId, CompanyId, Role) VALUES (@member, @company, @role);
        INSERT dbo.Notifications (UserId, Title, Message, TargetUrl)
        SELECT @member, 'Hiring team invitation', CONCAT(Name, ' invited you to join its hiring team.'), '/Employer/employer-settings.html'
        FROM dbo.Companies WHERE CompanyId = @company;
        COMMIT;
        SELECT 1;
        """, ("@company", company), ("@email", email), ("@role", role));

    public bool RespondToTeam(int user, bool accept) => Result(accept ? """
        SET NOCOUNT ON;
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;
        DECLARE @member INT = (SELECT UserId FROM dbo.Users WITH (UPDLOCK) WHERE UserId = @user);
        UPDATE tm SET AcceptedAt = SYSUTCDATETIME()
        FROM dbo.CompanyTeamMembers tm JOIN dbo.Companies c ON c.CompanyId = tm.CompanyId
        JOIN dbo.Users owner ON owner.UserId = c.OwnerUserId AND owner.IsActive = 1 AND owner.Role = 'employer'
        WHERE tm.UserId = @member AND tm.AcceptedAt IS NULL AND
            NOT EXISTS (SELECT 1 FROM dbo.Companies WHERE OwnerUserId = @member);
        DECLARE @rows INT = @@ROWCOUNT;
        COMMIT;
        SELECT @rows;
        """ : """
        DELETE dbo.CompanyTeamMembers WHERE UserId = @user AND AcceptedAt IS NULL;
        SELECT @@ROWCOUNT;
        """, ("@user", user));

    public bool UpdateTeamMember(int company, int member, string role, bool owner)
    {
        return Result(role == "remove" ? """
            DELETE dbo.CompanyTeamMembers WHERE CompanyId = @company AND UserId = @member AND (@owner = 1 OR Role <> 'admin');
            SELECT @@ROWCOUNT;
            """ : """
            UPDATE dbo.CompanyTeamMembers SET Role = @role
            WHERE CompanyId = @company AND UserId = @member AND (@owner = 1 OR Role <> 'admin');
            SELECT @@ROWCOUNT;
            """, ("@company", company), ("@member", member), ("@role", role), ("@owner", owner));
    }

    private static HiringTeamMember TeamMember(SqlDataReader r) => new(r.GetInt32(0), r.GetString(1).Trim(),
        r.GetString(2), r.GetString(3), Text(r, 4) ?? "", r.GetBoolean(5));
}
