using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using System.Security.Cryptography;

namespace SpeakUp.Models;

public record Account(int Id, string Email, string FirstName, string LastName, string Role, string PasswordHash, bool Active,
    bool NeedsEmailConfirmation = false, bool AwaitingApproval = false)
{
    public string Name => $"{FirstName} {LastName}".Trim();
}
public sealed record EmailConfirmationChallenge(DateTime SentAt, string Code);

public record AccountRow(int Id, string Name, string Email, string Role, bool Active, int Interviews, DateTime Joined,
    bool NeedsEmailConfirmation = false, bool EmailConfirmed = false)
{
    public string RoleLabel => Role switch { "job_seeker" => "Job seeker", "employer" => "Employer", "expert" => "Expert", _ => "Admin" };
}

public class Accounts(Database database)
{
    private readonly PasswordHasher<string> passwords = new();

    public Account? Find(string email)
        => FindAccount("Email = @value", email);

    public Account? Find(int id)
        => FindAccount("UserId = @value", id);

    private Account? FindAccount(string filter, object value)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, $"""
            SELECT UserId, Email, FirstName, LastName, Role, PasswordHash, IsActive,
                CONVERT(bit, CASE WHEN EmailConfirmationRequired=1 AND EmailConfirmedAt IS NULL THEN 1 ELSE 0 END),
                CONVERT(bit, CASE WHEN Role IN ('employer','expert') AND EXISTS (SELECT 1 FROM dbo.ContentBlocks b
                    WHERE b.AudienceRole='admin' AND b.ContentKey=CONCAT('account-review:',dbo.Users.UserId) AND b.IsPublished=0)
                    THEN 1 ELSE 0 END)
            FROM dbo.Users WHERE {filter}
            """, ("@value", value));
        using var reader = command.ExecuteReader();
        return reader.Read() ? new Account(reader.GetInt32(0), reader.GetString(1), reader.GetString(2),
            reader.GetString(3), reader.GetString(4), reader.GetString(5), reader.GetBoolean(6), reader.GetBoolean(7), reader.GetBoolean(8)) : null;
    }

    public bool MatchesPassword(Account account, string password)
    {
        try
        {
            return passwords.VerifyHashedPassword(account.Email, account.PasswordHash, password)
                != PasswordVerificationResult.Failed;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public bool SetPassword(string email, string password)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, """
            UPDATE dbo.Users SET PasswordHash = @hash, UpdatedAt = SYSUTCDATETIME() WHERE Email = @email
            """, ("@hash", passwords.HashPassword(email, password)), ("@email", email.Trim()));
        return command.ExecuteNonQuery() == 1;
    }

    public bool ChangePassword(Account account, string password)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, """
            UPDATE dbo.Users SET PasswordHash=@new,UpdatedAt=SYSUTCDATETIME()
            WHERE UserId=@user AND PasswordHash=@current AND IsActive=1
            """, ("@user", account.Id), ("@current", account.PasswordHash),
            ("@new", passwords.HashPassword(account.Email, password)));
        return command.ExecuteNonQuery() == 1;
    }

    public Account? Register(string email, string name, string password, int? goal,
        string role = "job_seeker", bool active = true, bool requireEmailConfirmation = false, SignupDetails? details = null)
    {
        var names = name.Split(' ', 2, StringSplitOptions.TrimEntries);
        var firstName = names[0];
        var lastName = names.Length == 2 ? names[1] : "";
        var hash = passwords.HashPassword(email, password);
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        using var insert = Database.Command(connection, """
            INSERT dbo.Users (Email, PasswordHash, FirstName, LastName, Role, IsActive, EmailConfirmationRequired)
            OUTPUT INSERTED.UserId
            VALUES (@email, @hash, @first, @last, @role, @active, @confirm)
            """, ("@email", email), ("@hash", hash), ("@first", firstName), ("@last", lastName),
            ("@role", role), ("@active", active), ("@confirm", requireEmailConfirmation));
        insert.Transaction = transaction;
        try
        {
            var id = (int)insert.ExecuteScalar()!;
            var addProfile = role switch
            {
                "job_seeker" => "INSERT dbo.JobSeekerProfiles (UserId, PreparationGoal, DesiredRole) VALUES (@id, @goal, @desired)",
                "expert" => "INSERT dbo.ExpertProfiles (UserId, Headline, Organization, YearsExperience) VALUES (@id, @title, @organization, @experience)",
                "employer" when details is { CreatesCompany: true, CompanyName: not null } => """
                    INSERT dbo.Companies (OwnerUserId, Name, Industry, CompanySize, UpdatedAt)
                    VALUES (@id, @company, @industry, @size, SYSUTCDATETIME())
                    """,
                _ => null
            };
            if (addProfile is not null)
            {
                using var profile = Database.Command(connection, addProfile, ("@id", id), ("@goal", goal),
                    ("@desired", details?.DesiredRole), ("@title", details?.Title), ("@organization", details?.Organization),
                    ("@experience", details?.Experience), ("@company", details?.CompanyName), ("@industry", details?.Industry),
                    ("@size", details?.CompanySize));
                profile.Transaction = transaction;
                profile.ExecuteNonQuery();
            }
            if (role == "employer" && details is { CreatesCompany: true, CompanyEmail: not null }
                && Profiles.HasCompanyEmail(connection, transaction))
            {
                using var contact = Database.Command(connection, "UPDATE dbo.Companies SET ContactEmail = @contact WHERE OwnerUserId = @id",
                    ("@id", id), ("@contact", details.CompanyEmail));
                contact.Transaction = transaction;
                contact.ExecuteNonQuery();
            }
            if (role == "job_seeker")
            {
                using var onboardingReady = Database.Command(connection, "SELECT CASE WHEN OBJECT_ID('dbo.SeekerPlanOnboarding','U') IS NULL THEN 0 ELSE 1 END");
                onboardingReady.Transaction = transaction;
                if ((int)onboardingReady.ExecuteScalar()! == 1)
                {
                    using var onboarding = Database.Command(connection, "INSERT dbo.SeekerPlanOnboarding(UserId) VALUES (@id)", ("@id", id));
                    onboarding.Transaction = transaction;
                    onboarding.ExecuteNonQuery();
                }
            }
            if (role is "employer" or "expert")
            {
                using var workspaceReady=Database.Command(connection,"SELECT CASE WHEN OBJECT_ID('dbo.WorkspacePlanOnboarding','U') IS NULL THEN 0 ELSE 1 END");
                workspaceReady.Transaction=transaction;
                if((int)workspaceReady.ExecuteScalar()! == 1)
                {
                    using var onboarding=Database.Command(connection,"INSERT dbo.WorkspacePlanOnboarding(UserId,Role) VALUES(@id,@role)",("@id",id),("@role",role));
                    onboarding.Transaction=transaction;onboarding.ExecuteNonQuery();
                }
            }
            // Companies and experts who sign up themselves wait for an admin. Accounts an admin creates do not.
            var awaitingApproval = requireEmailConfirmation && role is "employer" or "expert";
            if (awaitingApproval)
            {
                using var review = Database.Command(connection, """
                    INSERT dbo.ContentBlocks (AudienceRole,ContentKey,Title,Body,IsPublished)
                    VALUES ('admin',CONCAT('account-review:',@id),'account-review','pending',0)
                    """, ("@id", id));
                review.Transaction = transaction;
                review.ExecuteNonQuery();
            }
            transaction.Commit();
            return new Account(id, email, firstName, lastName, role, hash, active, requireEmailConfirmation, awaitingApproval);
        }
        catch (SqlException error) when (error.Number is 2601 or 2627)
        {
            return null;
        }
    }

    // Atomically claim the optional plans introduction on the first successful sign-in.
    // Existing accounts have no pending row, and other roles never get redirected.
    public bool TryPresentSeekerPlans(int user)
    {
        using var connection = database.Open();
        using var ready = Database.Command(connection, "SELECT CASE WHEN OBJECT_ID('dbo.SeekerPlanOnboarding','U') IS NOT NULL AND OBJECT_ID('dbo.SeekerSubscriptions','U') IS NOT NULL AND OBJECT_ID('dbo.SeekerSubscriptionPayments','U') IS NOT NULL AND OBJECT_ID('dbo.SeekerSubscriptionUsage','U') IS NOT NULL THEN 1 ELSE 0 END");
        if ((int)ready.ExecuteScalar()! != 1) return false;
        using var claim = Database.Command(connection, """
            UPDATE o SET PresentedAt=SYSUTCDATETIME()
            FROM dbo.SeekerPlanOnboarding o INNER JOIN dbo.Users u ON u.UserId=o.UserId
            WHERE o.UserId=@user AND o.PresentedAt IS NULL AND u.Role='job_seeker' AND u.IsActive=1
              AND (u.EmailConfirmationRequired=0 OR u.EmailConfirmedAt IS NOT NULL)
            """, ("@user", user));
        return claim.ExecuteNonQuery() == 1;
    }

    /// <summary>True once per approval: the first login after an admin approved this company or expert.</summary>
    public bool TryWelcomeApproved(int user)
    {
        using var connection = database.Open();
        using var claim = Database.Command(connection, """
            UPDATE dbo.ContentBlocks SET Body='welcomed'
            WHERE AudienceRole='admin' AND ContentKey=CONCAT('account-review:',@user) AND IsPublished=1 AND Body='approved'
            """, ("@user", user));
        return claim.ExecuteNonQuery() == 1;
    }

    // Only accounts registered after the workspace migration receive this once-only optional introduction.
    public bool TryPresentWorkspacePlans(int user,string role)
    {
        if(!WorkspaceSubscriptionPolicy.ValidRole(role))return false;
        using var connection=database.Open();
        using var ready=Database.Command(connection,"SELECT CASE WHEN OBJECT_ID('dbo.WorkspacePlanOnboarding','U') IS NOT NULL AND OBJECT_ID('dbo.WorkspaceSubscriptions','U') IS NOT NULL AND OBJECT_ID('dbo.WorkspaceSubscriptionPayments','U') IS NOT NULL THEN 1 ELSE 0 END");
        if((int)ready.ExecuteScalar()! != 1)return false;
        using var claim=Database.Command(connection,"""
            UPDATE o SET PresentedAt=SYSUTCDATETIME()
            FROM dbo.WorkspacePlanOnboarding o JOIN dbo.Users u ON u.UserId=o.UserId AND u.Role=o.Role
            WHERE o.UserId=@user AND o.Role=@role AND o.PresentedAt IS NULL AND u.IsActive=1
              AND (u.EmailConfirmationRequired=0 OR u.EmailConfirmedAt IS NOT NULL)
            """,("@user",user),("@role",role));
        return claim.ExecuteNonQuery()==1;
    }

    public List<AccountRow> List()
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, """
            SELECT UserId, CONCAT(FirstName, ' ', LastName), Email, Role, IsActive,
                (SELECT COUNT(*) FROM dbo.InterviewSessions WHERE CandidateUserId = u.UserId),
                CreatedAt, CONVERT(bit, CASE WHEN EmailConfirmationRequired=1 AND EmailConfirmedAt IS NULL THEN 1 ELSE 0 END),
                CONVERT(bit, CASE WHEN EmailConfirmedAt IS NOT NULL THEN 1 ELSE 0 END)
            FROM dbo.Users u ORDER BY CreatedAt DESC, UserId DESC
            """);
        using var reader = command.ExecuteReader();
        var users = new List<AccountRow>();
        while (reader.Read())
            users.Add(new AccountRow(reader.GetInt32(0), reader.GetString(1).Trim(), reader.GetString(2),
                reader.GetString(3), reader.GetBoolean(4), reader.GetInt32(5), reader.GetDateTime(6), reader.GetBoolean(7), reader.GetBoolean(8)));
        return users;
    }

    public bool Edit(int id, string email, string name, string role, bool active)
    {
        var names = name.Split(' ', 2, StringSplitOptions.TrimEntries);
        using var connection = database.Open();
        using var command = Database.Command(connection, """
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            UPDATE dbo.Users SET Email = @email, FirstName = @first, LastName = @last,
                EmailConfirmedAt=CASE WHEN Email<>@email THEN NULL ELSE EmailConfirmedAt END,
                EmailConfirmationSentAt=CASE WHEN Email<>@email THEN NULL ELSE EmailConfirmationSentAt END,
                EmailConfirmationCodeHash=CASE WHEN Email<>@email THEN NULL ELSE EmailConfirmationCodeHash END,
                Role = @role, IsActive = @active, UpdatedAt = SYSUTCDATETIME()
            WHERE UserId = @id;
            DECLARE @changed INT = @@ROWCOUNT;
            IF @changed = 1 AND @role = 'job_seeker' AND NOT EXISTS (SELECT 1 FROM dbo.JobSeekerProfiles WHERE UserId = @id)
                INSERT dbo.JobSeekerProfiles (UserId) VALUES (@id);
            IF @changed = 1 AND @role = 'expert' AND NOT EXISTS (SELECT 1 FROM dbo.ExpertProfiles WHERE UserId = @id)
                INSERT dbo.ExpertProfiles (UserId) VALUES (@id);
            COMMIT;
            SELECT @changed;
            """, ("@id", id), ("@email", email), ("@first", names[0]), ("@last", names.Length == 2 ? names[1] : ""),
            ("@role", role), ("@active", active));
        return (int)command.ExecuteScalar()! == 1;
    }

    public EmailConfirmationChallenge? ReserveConfirmationEmail(Account account)
    {
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var codeHash = passwords.HashPassword(account.Email, code);
        using var connection = database.Open();
        using var command = Database.Command(connection, """
            UPDATE dbo.Users SET EmailConfirmationSentAt=SYSUTCDATETIME(),EmailConfirmationCodeHash=@hash
            OUTPUT inserted.EmailConfirmationSentAt
            WHERE UserId=@id AND Email=@email AND IsActive=1 AND EmailConfirmationRequired=1 AND EmailConfirmedAt IS NULL
              AND (EmailConfirmationSentAt IS NULL OR EmailConfirmationSentAt<=DATEADD(minute,-1,SYSUTCDATETIME()))
            """, ("@id", account.Id), ("@email", account.Email), ("@hash", codeHash));
        return command.ExecuteScalar() is DateTime sentAt ? new EmailConfirmationChallenge(sentAt, code) : null;
    }

    public bool ConfirmEmail(int userId, string email, string code)
    {
        using var connection = database.Open();
        using var read = Database.Command(connection, """
            SELECT EmailConfirmationCodeHash,EmailConfirmationSentAt FROM dbo.Users
            WHERE UserId=@id AND Email=@email AND IsActive=1 AND EmailConfirmationRequired=1 AND EmailConfirmedAt IS NULL
            """, ("@id", userId), ("@email", email));
        string? hash;
        DateTime sentAt;
        using (var reader = read.ExecuteReader())
        {
            if (!reader.Read() || reader.IsDBNull(0) || reader.IsDBNull(1)) return false;
            hash = reader.GetString(0);
            sentAt = reader.GetDateTime(1);
        }
        if (sentAt <= DateTime.UtcNow.AddHours(-24)
            || passwords.VerifyHashedPassword(email, hash, code) == PasswordVerificationResult.Failed) return false;
        using var apply = Database.Command(connection, """
            UPDATE dbo.Users SET EmailConfirmedAt=SYSUTCDATETIME(),EmailConfirmationCodeHash=NULL,UpdatedAt=SYSUTCDATETIME()
            WHERE UserId=@id AND Email=@email AND IsActive=1 AND EmailConfirmationRequired=1
              AND EmailConfirmedAt IS NULL AND EmailConfirmationSentAt=@sentAt AND EmailConfirmationCodeHash=@hash
            """, ("@id", userId), ("@email", email), ("@hash", hash));
        apply.Parameters.Add("@sentAt", System.Data.SqlDbType.DateTime2).Value = sentAt;
        return apply.ExecuteNonQuery() == 1;
    }

    public bool ConfirmEmail(EmailVerification verification)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, """
            UPDATE dbo.Users SET EmailConfirmedAt=SYSUTCDATETIME(),EmailConfirmationCodeHash=NULL,UpdatedAt=SYSUTCDATETIME()
            WHERE UserId=@id AND Email=@email AND IsActive=1 AND EmailConfirmationRequired=1
                AND EmailConfirmedAt IS NULL AND EmailConfirmationSentAt=@sentAt
            """, ("@id", verification.UserId), ("@email", verification.Email));
        command.Parameters.Add("@sentAt", System.Data.SqlDbType.DateTime2).Value = verification.SentAt;
        return command.ExecuteNonQuery() == 1;
    }

    public bool SetActive(int id, bool active)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, """
            UPDATE dbo.Users SET IsActive = @active, UpdatedAt = SYSUTCDATETIME() WHERE UserId = @id
            """, ("@id", id), ("@active", active));
        return command.ExecuteNonQuery() == 1;
    }

    public bool Delete(int id)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        // The plan-onboarding marker of employers and experts has no cascade, so it goes first.
        // Any other linked record still blocks the delete, and the rollback keeps the marker.
        using var command = Database.Command(connection, """
            IF OBJECT_ID('dbo.WorkspacePlanOnboarding','U') IS NOT NULL
                EXEC sp_executesql N'DELETE dbo.WorkspacePlanOnboarding WHERE UserId=@user', N'@user int', @user=@id;
            SET NOCOUNT ON;
            DELETE FROM dbo.Users WHERE UserId = @id;
            SELECT @@ROWCOUNT;
            """, ("@id", id));
        command.Transaction = transaction;
        var deleted = (int)command.ExecuteScalar()! == 1;
        transaction.Commit();
        return deleted;
    }

    public DateTime? ReservePasswordReset(Account account)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, """
            UPDATE dbo.Users SET PasswordResetSentAt=SYSUTCDATETIME()
            OUTPUT inserted.PasswordResetSentAt
            WHERE UserId=@id AND Email=@email AND IsActive=1
              AND (PasswordResetSentAt IS NULL OR PasswordResetSentAt<=DATEADD(minute,-1,SYSUTCDATETIME()))
            """, ("@id", account.Id), ("@email", account.Email));
        return command.ExecuteScalar() is DateTime sentAt ? sentAt : null;
    }

    public bool ResetPassword(PasswordResetVerification verification, string password)
    {
        if (password.Length is < 8 or > 128) return false;
        using var connection = database.Open();
        using var command = Database.Command(connection, """
            UPDATE dbo.Users SET PasswordHash=@hash,PasswordResetSentAt=NULL,UpdatedAt=SYSUTCDATETIME()
            WHERE UserId=@id AND Email=@email AND IsActive=1 AND PasswordResetSentAt=@sentAt
                AND PasswordResetSentAt>=DATEADD(hour,-1,SYSUTCDATETIME())
            """, ("@hash", passwords.HashPassword(verification.Email, password)),
            ("@id", verification.UserId), ("@email", verification.Email));
        command.Parameters.Add("@sentAt", System.Data.SqlDbType.DateTime2).Value = verification.SentAt;
        return command.ExecuteNonQuery() == 1;
    }

    public bool CanResetPassword(PasswordResetVerification verification)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, """
            SELECT 1 FROM dbo.Users WHERE UserId=@id AND Email=@email AND IsActive=1
                AND PasswordResetSentAt=@sentAt AND PasswordResetSentAt>=DATEADD(hour,-1,SYSUTCDATETIME())
            """, ("@id", verification.UserId), ("@email", verification.Email));
        command.Parameters.Add("@sentAt", System.Data.SqlDbType.DateTime2).Value = verification.SentAt;
        return command.ExecuteScalar() is int;
    }
}
