using Microsoft.Data.SqlClient;

namespace SpeakUp.Models;

public partial class EmployerStore(Database database)
{
    public SeekerFile? ResumeFile(int owner, int application) => Read("""
        SELECT r.FileName,r.FileContent,r.FileType
        FROM dbo.JobApplications a JOIN dbo.Jobs j ON j.JobId=a.JobId
        JOIN dbo.Resumes r ON r.ResumeId=a.ResumeId AND r.UserId=a.CandidateUserId
        WHERE a.ApplicationId=@application AND j.PostedByUserId=@owner AND r.FileContent IS NOT NULL
        """, r => new SeekerFile(r.GetString(0), (byte[])r[1], r.GetString(2)),
        ("@owner", owner), ("@application", application)).SingleOrDefault();

    public EmployerAccess Access(int user) => Read("""
        SELECT c.OwnerUserId, c.CompanyId, 'owner' FROM dbo.Companies c WHERE c.OwnerUserId = @user
        UNION ALL
        SELECT c.OwnerUserId, c.CompanyId, tm.Role FROM dbo.CompanyTeamMembers tm
        JOIN dbo.Companies c ON c.CompanyId = tm.CompanyId JOIN dbo.Users owner ON owner.UserId = c.OwnerUserId
        WHERE tm.UserId = @user AND tm.AcceptedAt IS NOT NULL AND owner.Role = 'employer' AND owner.IsActive = 1
        """, r => new EmployerAccess(r.GetInt32(0), r.GetInt32(1), r.GetString(2)), ("@user", user))
        .OrderBy(a => a.Role == "owner" ? 0 : 1).ThenBy(a => a.CompanyId).FirstOrDefault()
        ?? new EmployerAccess(user, null, "owner");

    public List<HiringCandidate> Candidates(int owner, int? job = null, int? application = null)
    {
        var knownSkills = Read("SELECT Name FROM dbo.Skills", row => row.GetString(0));
        return Read("""
            SELECT a.ApplicationId, j.JobId, j.Title, CONCAT(u.FirstName, ' ', u.LastName), u.Email,
                p.Headline, p.Location, p.Summary, p.YearsExperience,
                (SELECT STRING_AGG(CONVERT(nvarchar(max), s.Name), CHAR(31))
                    FROM dbo.UserSkills us JOIN dbo.Skills s ON s.SkillId = us.SkillId WHERE us.UserId = u.UserId),
                r.FileName, r.ExtractedText, a.Status, a.MatchScore,
                (SELECT STRING_AGG(CONVERT(nvarchar(max), s.Name), CHAR(31))
                    FROM dbo.JobSkills js JOIN dbo.Skills s ON js.SkillId = s.SkillId WHERE js.JobId = j.JobId AND js.IsRequired = 1),
                j.Requirements
            FROM dbo.JobApplications a JOIN dbo.Jobs j ON j.JobId = a.JobId
            JOIN dbo.Users u ON u.UserId = a.CandidateUserId
            JOIN dbo.JobSeekerProfiles p ON p.UserId = u.UserId
            LEFT JOIN dbo.Resumes r ON r.ResumeId = a.ResumeId AND r.UserId = a.CandidateUserId
            WHERE j.PostedByUserId = @owner AND (@job IS NULL OR j.JobId = @job)
                AND (@application IS NULL OR a.ApplicationId = @application)
            ORDER BY a.AppliedAt DESC, a.ApplicationId DESC
            """, row => Candidate(row, knownSkills), ("@owner", owner), ("@job", job), ("@application", application));
    }

    private static HiringCandidate Candidate(SqlDataReader row, IReadOnlyList<string> knownSkills)
    {
        var skills = Skills(Text(row, 9));
        var required = Skills(Text(row, 14));
        var requirements = Text(row, 15);
        if (required.Length == 0 && !string.IsNullOrWhiteSpace(requirements))
            required = knownSkills.Where(skill => EmployerText.MentionsSkill(requirements, skill)).ToArray();
        var matched = skills.Intersect(required, StringComparer.OrdinalIgnoreCase).ToArray();
        decimal? score = Number(row, 13);
        if (required.Length > 0)
            score = 100m * matched.Length / required.Length;
        return new HiringCandidate(row.GetInt32(0), row.GetInt32(1), row.GetString(2), row.GetString(3).Trim(),
            row.GetString(4), Text(row, 5), Text(row, 6), Text(row, 7), Number(row, 8), skills,
            Text(row, 10), Text(row, 11), row.GetString(12), score, matched, required.Length > 0);
    }

    public bool ChangeStage(int owner, int user, int application, string stage, bool shortlist)
    {
        return Result("""
            SET NOCOUNT ON;
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            DECLARE @change TABLE (OldStatus VARCHAR(20), Candidate INT, Job INT);
            UPDATE a SET Status = @stage, UpdatedAt = SYSUTCDATETIME()
            OUTPUT deleted.Status, inserted.CandidateUserId, inserted.JobId INTO @change
            FROM dbo.JobApplications a JOIN dbo.Jobs j ON j.JobId = a.JobId
            WHERE a.ApplicationId = @application AND j.PostedByUserId = @owner AND a.Status <> 'withdrawn'
                AND a.Status <> @stage AND (@shortlist = 0 OR a.Status = 'applied');
            INSERT dbo.ApplicationStageHistory (ApplicationId, ChangedByUserId, OldStatus, NewStatus)
            SELECT @application, @user, OldStatus, @stage FROM @change;
            INSERT dbo.Notifications (UserId, Title, Message, TargetUrl)
            SELECT c.Candidate, 'Application update', CONCAT('Your application for ', j.Title, ' is now ', @label, '.'),
                CONCAT('/Job%20seeker/application-details.html?application=', @application, '#application-timeline')
            FROM @change c JOIN dbo.Jobs j ON j.JobId = c.Job;
            IF @stage IN ('rejected', 'hired')
                UPDATE dbo.HiringInterviews SET Status = 'cancelled'
                WHERE ApplicationId = @application AND Status IN ('pending', 'confirmed') AND StartsAt > SYSUTCDATETIME()
                    AND EXISTS (SELECT 1 FROM @change);
            COMMIT;
            SELECT COUNT(*) FROM @change;
            """, ("@owner", owner), ("@user", user), ("@application", application), ("@stage", stage),
            ("@shortlist", shortlist), ("@label", EmployerText.Stage(stage).ToLowerInvariant()));
    }

    public List<HiringInterview> Interviews(int user, bool forCandidate = false, int? application = null) => Read($"""
        SELECT h.HiringInterviewId, a.ApplicationId, CONCAT(u.FirstName, ' ', u.LastName), j.Title, c.Name,
            h.StartsAt, h.Interviewer, h.Format, h.Status, h.Message
        FROM dbo.HiringInterviews h JOIN dbo.JobApplications a ON a.ApplicationId = h.ApplicationId
        JOIN dbo.Jobs j ON j.JobId = a.JobId JOIN dbo.Companies c ON c.CompanyId = j.CompanyId
        JOIN dbo.Users u ON u.UserId = a.CandidateUserId
        WHERE {(forCandidate ? "a.CandidateUserId" : "j.PostedByUserId")} = @user
            AND (@application IS NULL OR a.ApplicationId=@application)
        ORDER BY CASE WHEN h.StartsAt >= SYSUTCDATETIME() AND h.Status IN ('pending','confirmed') THEN 0 ELSE 1 END,
            CASE WHEN h.StartsAt >= SYSUTCDATETIME() THEN h.StartsAt END, h.StartsAt DESC, h.HiringInterviewId DESC
        """, r => new HiringInterview(r.GetInt32(0), r.GetInt32(1), r.GetString(2).Trim(), r.GetString(3),
            r.GetString(4), r.GetDateTime(5), r.GetString(6), r.GetString(7), r.GetString(8), Text(r, 9)),
        ("@user", user), ("@application", application));

    public bool Invite(int owner, int user, HiringInvitation invite, DateTime starts)
    {
        return Result("""
            SET NOCOUNT ON;
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            DECLARE @status VARCHAR(20), @candidate INT, @title NVARCHAR(200);
            SELECT @status = a.Status, @candidate = a.CandidateUserId, @title = j.Title
            FROM dbo.JobApplications a WITH (UPDLOCK) JOIN dbo.Jobs j ON j.JobId = a.JobId
            JOIN dbo.Users u ON u.UserId = a.CandidateUserId AND u.IsActive = 1
            WHERE a.ApplicationId = @application AND j.JobId = @job AND j.PostedByUserId = @owner AND j.Status <> 'removed';
            IF @status IS NULL OR @status NOT IN ('applied','screening','interview')
                OR @starts <= SYSUTCDATETIME()
                OR EXISTS (SELECT 1 FROM dbo.HiringInterviews WHERE ApplicationId = @application
                    AND Status IN ('pending','confirmed') AND StartsAt >= SYSUTCDATETIME())
            BEGIN
                COMMIT;
                SELECT 0;
                RETURN;
            END;
            INSERT dbo.HiringInterviews (ApplicationId, CreatedByUserId, StartsAt, Format, Interviewer, Message)
            VALUES (@application, @user, @starts, @format, @interviewer, @message);
            DECLARE @invitation INT=CONVERT(INT,SCOPE_IDENTITY());
            IF @status <> 'interview'
            BEGIN
                UPDATE dbo.JobApplications SET Status = 'interview', UpdatedAt = SYSUTCDATETIME() WHERE ApplicationId = @application;
                INSERT dbo.ApplicationStageHistory (ApplicationId, ChangedByUserId, OldStatus, NewStatus)
                VALUES (@application, @user, @status, 'interview');
            END;
            INSERT dbo.Notifications (UserId, Title, Message, TargetUrl)
            VALUES (@candidate, 'Interview invitation', CONCAT('You have an interview invitation for ', @title, '.'),
                CONCAT('/Job%20seeker/application-details.html?application=', @application, '#hiring-interview-', @invitation));
            COMMIT;
            SELECT 1;
            """, ("@owner", owner), ("@user", user), ("@application", invite.Application), ("@job", invite.Job),
            ("@starts", starts), ("@format", invite.Format), ("@interviewer", invite.Interviewer.Trim()), ("@message", invite.Message));
    }

    public bool ChangeInterview(int user, int id, string status, bool forCandidate)
    {
        string filter = forCandidate
            ? "a.CandidateUserId = @user AND h.Status = 'pending' AND h.StartsAt > SYSUTCDATETIME()"
            : """
              j.PostedByUserId = @user AND ((@status = 'cancelled' AND h.Status IN ('pending', 'confirmed'))
                  OR (@status = 'completed' AND h.Status = 'confirmed' AND h.StartsAt <= SYSUTCDATETIME()))
              """;
        return Result($"""
            SET NOCOUNT ON;
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            DECLARE @changed TABLE (ApplicationId INT, InterviewCreator INT);
            UPDATE h SET Status = @status
            OUTPUT inserted.ApplicationId, inserted.CreatedByUserId INTO @changed
            FROM dbo.HiringInterviews h JOIN dbo.JobApplications a ON a.ApplicationId = h.ApplicationId
            JOIN dbo.Jobs j ON j.JobId = a.JobId
            WHERE h.HiringInterviewId = @id AND {filter};
            INSERT dbo.Notifications (UserId, Title, Message, TargetUrl)
            SELECT {(forCandidate ? "recipient.UserId" : "a.CandidateUserId")}, 'Interview update',
                CONCAT('The interview for ', j.Title, ' was ', @status, '.'),
                {(forCandidate ? "'/Employer/interview-management.html'" : "CONCAT('/Job%20seeker/application-details.html?application=', ch.ApplicationId, '#hiring-interview-', @id)")}
            FROM @changed ch JOIN dbo.JobApplications a ON a.ApplicationId = ch.ApplicationId
            JOIN dbo.Jobs j ON j.JobId = a.JobId
            {(forCandidate ? """
            CROSS APPLY (SELECT j.PostedByUserId AS UserId UNION SELECT ch.InterviewCreator) recipient
            JOIN dbo.Users u ON u.UserId = recipient.UserId AND u.IsActive = 1 AND u.Role = 'employer'
            LEFT JOIN dbo.UserSettings s ON s.UserId = recipient.UserId
            WHERE COALESCE(s.NotifyHiringInterviews, 1) = 1
            """ : "")};
            COMMIT;
            SELECT COUNT(*) FROM @changed;
            """, ("@user", user), ("@id", id), ("@status", status));
    }

    private List<T> Read<T>(string sql, Func<SqlDataReader, T> read, params (string, object?)[] args)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, sql, args);
        using var rows = command.ExecuteReader();
        var result = new List<T>();
        while (rows.Read()) result.Add(read(rows));
        return result;
    }

    private bool Result(string sql, params (string, object?)[] args)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, sql, args);
        return (int)command.ExecuteScalar()! > 0;
    }

    private static string? Text(SqlDataReader row, int index) => row.IsDBNull(index) ? null : row.GetString(index);
    private static decimal? Number(SqlDataReader row, int index) => row.IsDBNull(index) ? null : row.GetDecimal(index);
    private static string[] Skills(string? value) => value?.Split((char)31, StringSplitOptions.RemoveEmptyEntries) ?? [];
}
