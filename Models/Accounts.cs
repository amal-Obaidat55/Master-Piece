using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;

namespace SpeakUp.Models;

public record Account(int Id, string Email, string FirstName, string LastName, string Role, string PasswordHash, bool Active)
{
    public string Name => $"{FirstName} {LastName}".Trim();
}

public record AccountRow(int Id, string Name, string Email, string Role, bool Active, int Interviews, DateTime Joined)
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
            SELECT UserId, Email, FirstName, LastName, Role, PasswordHash, IsActive
            FROM dbo.Users WHERE {filter}
            """, ("@value", value));
        using var reader = command.ExecuteReader();
        return reader.Read() ? new Account(reader.GetInt32(0), reader.GetString(1), reader.GetString(2),
            reader.GetString(3), reader.GetString(4), reader.GetString(5), reader.GetBoolean(6)) : null;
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
        string role = "job_seeker", bool active = true)
    {
        var names = name.Split(' ', 2, StringSplitOptions.TrimEntries);
        var firstName = names[0];
        var lastName = names.Length == 2 ? names[1] : "";
        var hash = passwords.HashPassword(email, password);
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        using var insert = Database.Command(connection, """
            INSERT dbo.Users (Email, PasswordHash, FirstName, LastName, Role, IsActive)
            OUTPUT INSERTED.UserId
            VALUES (@email, @hash, @first, @last, @role, @active)
            """, ("@email", email), ("@hash", hash), ("@first", firstName), ("@last", lastName),
            ("@role", role), ("@active", active));
        insert.Transaction = transaction;
        try
        {
            var id = (int)insert.ExecuteScalar()!;
            var addProfile = role switch
            {
                "job_seeker" => "INSERT dbo.JobSeekerProfiles (UserId, PreparationGoal) VALUES (@id, @goal)",
                "expert" => "INSERT dbo.ExpertProfiles (UserId) VALUES (@id)",
                _ => null
            };
            if (addProfile is not null)
            {
                using var profile = Database.Command(connection, addProfile, ("@id", id), ("@goal", goal));
                profile.Transaction = transaction;
                profile.ExecuteNonQuery();
            }
            transaction.Commit();
            return new Account(id, email, firstName, lastName, role, hash, active);
        }
        catch (SqlException error) when (error.Number is 2601 or 2627)
        {
            return null;
        }
    }

    public List<AccountRow> List()
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, """
            SELECT UserId, CONCAT(FirstName, ' ', LastName), Email, Role, IsActive,
                (SELECT COUNT(*) FROM dbo.InterviewSessions WHERE CandidateUserId = u.UserId),
                CreatedAt
            FROM dbo.Users u ORDER BY CreatedAt DESC, UserId DESC
            """);
        using var reader = command.ExecuteReader();
        var users = new List<AccountRow>();
        while (reader.Read())
            users.Add(new AccountRow(reader.GetInt32(0), reader.GetString(1).Trim(), reader.GetString(2),
                reader.GetString(3), reader.GetBoolean(4), reader.GetInt32(5), reader.GetDateTime(6)));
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
        using var command = Database.Command(connection, "DELETE FROM dbo.Users WHERE UserId = @id", ("@id", id));
        return command.ExecuteNonQuery() == 1;
    }
}
