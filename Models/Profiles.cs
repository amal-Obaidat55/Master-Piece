using System.ComponentModel.DataAnnotations;
using Microsoft.Data.SqlClient;

namespace SpeakUp.Models;

public class CompanyProfile
{
    [Required, StringLength(200)]
    public string Name { get; set; } = "";

    [EmailAddress, StringLength(255)]
    public string? ContactEmail { get; set; }

    [Url, StringLength(500)]
    public string? Website { get; set; }

    [StringLength(120)]
    public string? Industry { get; set; }

    [StringLength(60)]
    public string? Size { get; set; }

    [StringLength(150)]
    public string? Location { get; set; }

    [StringLength(12000)]
    public string? Description { get; set; }

    [StringLength(300)]
    public string? Values { get; set; }

    public DateTime? Updated { get; set; }
}

public class ExpertProfile
{
    [Required, StringLength(80)]
    public string Name { get; set; } = "";

    [StringLength(200)]
    public string? Title { get; set; }

    [StringLength(200)]
    public string? Company { get; set; }

    [Range(0, 80)]
    public int? Experience { get; set; }

    [Range(1, 99999999)]
    public decimal? Price { get; set; }

    [StringLength(12000)]
    public string? Bio { get; set; }

    [StringLength(1200)]
    public string? Specialties { get; set; }

    public int Duration { get; set; } = 45;
    public string Currency { get; set; } = "JD";
    public string? Location { get; set; }
}

public class Profiles(Database database)
{
    /// <summary>False until the current Sql/MvcSetup.sql has run on this database.</summary>
    internal static bool HasCompanyEmail(SqlConnection connection, SqlTransaction? transaction = null)
    {
        using var command = Database.Command(connection, "SELECT CASE WHEN COL_LENGTH('dbo.Companies', 'ContactEmail') IS NULL THEN 0 ELSE 1 END");
        command.Transaction = transaction;
        return (int)command.ExecuteScalar()! == 1;
    }

    public CompanyProfile Company(int user)
    {
        using var connection = database.Open();
        var email = HasCompanyEmail(connection) ? "ContactEmail" : "CAST(NULL AS NVARCHAR(255))";
        using var command = Database.Command(connection, $"""
            SELECT TOP (1) Name, Website, Industry, CompanySize, Location, Description, CompanyValues, UpdatedAt, {email}
            FROM dbo.Companies WHERE OwnerUserId = @user ORDER BY CompanyId
            """, ("@user", user));
        using var reader = command.ExecuteReader();
        return reader.Read() ? new CompanyProfile
        {
            Name = reader.GetString(0), Website = Text(1), Industry = Text(2), Size = Text(3),
            Location = Text(4), Description = Text(5), Values = Text(6),
            Updated = reader.IsDBNull(7) ? null : reader.GetDateTime(7), ContactEmail = Text(8)
        } : new CompanyProfile();

        string? Text(int index) => reader.IsDBNull(index) ? null : reader.GetString(index);
    }

    public bool SaveCompany(int user, CompanyProfile company)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, """
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            DECLARE @owner INT = (SELECT UserId FROM dbo.Users WITH (UPDLOCK) WHERE UserId = @user);
            IF EXISTS (SELECT 1 FROM dbo.CompanyTeamMembers WHERE UserId = @owner AND AcceptedAt IS NOT NULL)
            BEGIN
                COMMIT;
                SELECT 0;
                RETURN;
            END;
            DECLARE @company INT = (SELECT TOP (1) CompanyId FROM dbo.Companies WITH (UPDLOCK, HOLDLOCK)
                WHERE OwnerUserId = @user ORDER BY CompanyId);
            IF @company IS NULL
                INSERT dbo.Companies (OwnerUserId, Name, Website, Industry, CompanySize, Location, Description, CompanyValues, UpdatedAt)
                VALUES (@user, @name, @website, @industry, @size, @location, @description, @values, SYSUTCDATETIME());
            ELSE
                UPDATE dbo.Companies SET Name = @name, Website = @website, Industry = @industry, CompanySize = @size,
                    Location = @location, Description = @description, CompanyValues = @values, UpdatedAt = SYSUTCDATETIME()
                WHERE CompanyId = @company AND OwnerUserId = @user;
            COMMIT;
            SELECT 1;
            """, ("@user", user), ("@name", company.Name.Trim()), ("@website", company.Website), ("@industry", company.Industry),
            ("@size", company.Size), ("@location", company.Location), ("@description", company.Description), ("@values", company.Values));
        if ((int)command.ExecuteScalar()! != 1) return false;
        if (HasCompanyEmail(connection))
        {
            using var contact = Database.Command(connection, """
                UPDATE dbo.Companies SET ContactEmail = @email
                WHERE CompanyId = (SELECT TOP (1) CompanyId FROM dbo.Companies WHERE OwnerUserId = @user ORDER BY CompanyId)
                """, ("@user", user), ("@email", company.ContactEmail));
            contact.ExecuteNonQuery();
        }
        return true;
    }

    public ExpertProfile Expert(int user)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, """
            SELECT CONCAT(u.FirstName, ' ', u.LastName), p.Headline, p.Organization, p.YearsExperience, p.HourlyRate,
                p.Bio, p.SessionMinutes, p.Currency, p.Location,
                (SELECT STRING_AGG(s.Specialty, ', ') FROM dbo.ExpertSpecialties s WHERE s.ExpertUserId = u.UserId)
            FROM dbo.Users u LEFT JOIN dbo.ExpertProfiles p ON p.UserId = u.UserId
            WHERE u.UserId = @user
            """, ("@user", user));
        using var reader = command.ExecuteReader();
        return reader.Read() ? new ExpertProfile
        {
            Name = reader.GetString(0).Trim(), Title = Text(1), Company = Text(2),
            Experience = reader.IsDBNull(3) ? null : reader.GetInt32(3),
            Price = reader.IsDBNull(4) ? null : reader.GetDecimal(4),
            Bio = Text(5), Duration = reader.IsDBNull(6) ? 45 : reader.GetInt32(6),
            Currency = Text(7) ?? "JD", Location = Text(8), Specialties = Text(9)
        } : new ExpertProfile();

        string? Text(int index) => reader.IsDBNull(index) ? null : reader.GetString(index);
    }

    public void SaveExpert(int user, ExpertProfile profile)
    {
        var names = profile.Name.Trim().Split(' ', 2, StringSplitOptions.TrimEntries);
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        using var command = Database.Command(connection, """
            UPDATE dbo.Users SET FirstName = @first, LastName = @last, UpdatedAt = SYSUTCDATETIME() WHERE UserId = @user;
            IF NOT EXISTS (SELECT 1 FROM dbo.ExpertProfiles WHERE UserId = @user)
                INSERT dbo.ExpertProfiles (UserId) VALUES (@user);
            UPDATE dbo.ExpertProfiles SET Headline = @title, Organization = @company, YearsExperience = @experience,
                HourlyRate = @price, Bio = @bio, SessionMinutes = @duration
            WHERE UserId = @user;
            DELETE FROM dbo.ExpertSpecialties WHERE ExpertUserId = @user;
            """, ("@user", user), ("@first", names[0]), ("@last", names.Length == 2 ? names[1] : ""), ("@title", profile.Title),
            ("@company", profile.Company), ("@experience", profile.Experience), ("@price", profile.Price),
            ("@bio", profile.Bio), ("@duration", profile.Duration));
        command.Transaction = transaction;
        command.ExecuteNonQuery();

        foreach (var specialty in (profile.Specialties ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            using var insert = Database.Command(connection, """
                INSERT dbo.ExpertSpecialties (ExpertUserId, Specialty)
                SELECT @user, @specialty
                WHERE NOT EXISTS (SELECT 1 FROM dbo.ExpertSpecialties WHERE ExpertUserId = @user AND Specialty = @specialty)
                """, ("@user", user), ("@specialty", specialty));
            insert.Transaction = transaction;
            insert.ExecuteNonQuery();
        }
        transaction.Commit();
    }
}
