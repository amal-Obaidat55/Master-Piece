using Microsoft.Data.SqlClient;

namespace SpeakUp.Models;

public partial class JobStore(Database database)
{
    private const string OpenJob = "j.Status = 'open' AND COALESCE(j.ReviewStatus,'Pending') <> 'Flagged' AND (j.ExpiresAt IS NULL OR j.ExpiresAt >= CONVERT(date, SYSUTCDATETIME()))";
    private const string SavedJob = "EXISTS (SELECT 1 FROM dbo.SavedJobs s WHERE s.UserId = @user AND s.JobId = j.JobId)";
    private const string AppliedJob = "EXISTS (SELECT 1 FROM dbo.JobApplications a WHERE a.CandidateUserId = @user AND a.JobId = j.JobId)";

    public List<Job> FindJobs(int user, bool savedOnly = false) =>
        ReadJobs(savedOnly ? SavedJob : OpenJob, user);

    public Job? FindJob(int user, int id) =>
        ReadJobs($"j.JobId = @id AND (({OpenJob}) OR {AppliedJob} OR {SavedJob})", user, id).SingleOrDefault();

    public List<Job> EmployerJobs(int user) => ReadJobs("j.PostedByUserId = @user", user);

    public Job? EmployerJob(int user, int id) =>
        ReadJobs("j.PostedByUserId = @user AND j.JobId = @id", user, id).SingleOrDefault();

    private List<Job> ReadJobs(string filter, int user, int id = 0)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, $"""
            SELECT j.JobId, j.Title, j.Description, j.Location, j.EmploymentType, j.WorkplaceType,
                j.Department, j.ExperienceLevel, j.Requirements, j.HiringManager, j.ExpiresAt, j.PostedAt,
                c.Name, j.Status,
                COALESCE(j.SalaryRange, CASE WHEN j.SalaryMin IS NOT NULL AND j.SalaryMax IS NOT NULL
                    THEN CONCAT(j.Currency, ' ', j.SalaryMin, ' – ', j.SalaryMax) END),
                CASE WHEN {SavedJob} THEN 1 ELSE 0 END,
                (SELECT a.ApplicationId FROM dbo.JobApplications a WHERE a.CandidateUserId=@user AND a.JobId=j.JobId),
                (SELECT COUNT(*) FROM dbo.JobApplications a WHERE a.JobId = j.JobId), j.ViewCount, j.ReviewStatus
            FROM dbo.Jobs j JOIN dbo.Companies c ON c.CompanyId = j.CompanyId
            WHERE {filter}
            ORDER BY COALESCE(j.PostedAt, j.CreatedAt) DESC, j.JobId DESC
            """, ("@user", user), ("@id", id));
        using var reader = command.ExecuteReader();
        var jobs = new List<Job>();
        while (reader.Read())
        {
            jobs.Add(new Job
            {
                Id = reader.GetInt32(0), Title = reader.GetString(1), Description = reader.GetString(2),
                Location = Text(reader, 3), EmploymentType = Text(reader, 4), Workplace = Text(reader, 5),
                Department = Text(reader, 6), ExperienceLevel = Text(reader, 7), Requirements = Text(reader, 8),
                HiringManager = Text(reader, 9), Deadline = Date(reader, 10), Posted = Date(reader, 11),
                Company = reader.GetString(12), Status = reader.GetString(13), SalaryRange = Text(reader, 14),
                Saved = reader.GetInt32(15) == 1, ApplicationId = reader.IsDBNull(16) ? null : reader.GetInt32(16), Applicants = reader.GetInt32(17),
                Views = reader.GetInt32(18), ReviewStatus = Text(reader, 19)
            });
        }
        return jobs;
    }

    public bool SaveJob(int user, Job job, bool draft)
    {
        const string insert = """
            INSERT dbo.Jobs (CompanyId, PostedByUserId, Title, Description, Location, EmploymentType,
                WorkplaceType, Department, ExperienceLevel, Requirements, SalaryRange, HiringManager,
                ExpiresAt, Status, PostedAt)
            OUTPUT inserted.JobId, CAST(NULL AS NVARCHAR(MAX))
            SELECT TOP (1) CompanyId, @user, @title, @description, @location, @employment, @workplace,
                @department, @experience, @requirements, @salary, @manager, @deadline, @status,
                CASE WHEN @status = 'open' THEN SYSUTCDATETIME() END
            FROM dbo.Companies WHERE OwnerUserId = @user ORDER BY CompanyId
            """;
        const string update = """
            UPDATE dbo.Jobs SET Title = @title, Description = @description, Location = @location,
                EmploymentType = @employment, WorkplaceType = @workplace, Department = @department,
                ExperienceLevel = @experience, Requirements = @requirements, SalaryRange = @salary,
                HiringManager = @manager, ExpiresAt = @deadline, Status = @status,
                PostedAt = CASE WHEN @status = 'open' THEN COALESCE(PostedAt, SYSUTCDATETIME()) ELSE PostedAt END
            OUTPUT inserted.JobId, deleted.Requirements
            WHERE JobId = @id AND PostedByUserId = @user AND Status <> 'removed'
            """;
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        using var command = Database.Command(connection, job.Id == 0 ? insert : update,
            ("@id", job.Id), ("@user", user), ("@title", job.Title.Trim()), ("@description", job.Description.Trim()),
            ("@location", job.Location), ("@employment", job.EmploymentType), ("@workplace", job.Workplace),
            ("@department", job.Department), ("@experience", job.ExperienceLevel), ("@requirements", job.Requirements),
            ("@salary", job.SalaryRange), ("@manager", job.HiringManager), ("@deadline", job.Deadline),
            ("@status", draft ? "draft" : "open"));
        command.Transaction = transaction;
        int savedId;
        string? previousRequirements;
        using (var reader = command.ExecuteReader())
        {
            if (!reader.Read()) return false;
            savedId = reader.GetInt32(0);
            previousRequirements = Text(reader, 1);
        }
        if (previousRequirements != job.Requirements && (!string.IsNullOrWhiteSpace(previousRequirements) ||
            !string.IsNullOrWhiteSpace(job.Requirements)))
            SaveRequiredSkills(connection, transaction, savedId, job.Requirements);
        transaction.Commit();
        return true;
    }

    private static void SaveRequiredSkills(SqlConnection connection, SqlTransaction transaction, int job, string? requirements)
    {
        var skills = new List<int>();
        if (!string.IsNullOrWhiteSpace(requirements))
        {
            using var list = Database.Command(connection, "SELECT SkillId, Name FROM dbo.Skills");
            list.Transaction = transaction;
            using var reader = list.ExecuteReader();
            while (reader.Read())
                if (EmployerText.MentionsSkill(requirements, reader.GetString(1))) skills.Add(reader.GetInt32(0));
        }
        using var remove = Database.Command(connection, "DELETE FROM dbo.JobSkills WHERE JobId = @job AND IsRequired = 1", ("@job", job));
        remove.Transaction = transaction;
        remove.ExecuteNonQuery();
        foreach (var skill in skills)
        {
            using var add = Database.Command(connection, """
                IF EXISTS (SELECT 1 FROM dbo.JobSkills WHERE JobId = @job AND SkillId = @skill)
                    UPDATE dbo.JobSkills SET IsRequired = 1 WHERE JobId = @job AND SkillId = @skill;
                ELSE
                    INSERT dbo.JobSkills (JobId, SkillId, IsRequired) VALUES (@job, @skill, 1);
                """, ("@job", job), ("@skill", skill));
            add.Transaction = transaction;
            add.ExecuteNonQuery();
        }
    }

    public void ChangeSaved(int user, int id, bool save)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, save ? $"""
            INSERT dbo.SavedJobs (UserId, JobId)
            SELECT @user, j.JobId FROM dbo.Jobs j
            WHERE j.JobId = @id AND {OpenJob}
              AND NOT EXISTS (SELECT 1 FROM dbo.SavedJobs WITH (UPDLOCK, HOLDLOCK) WHERE UserId = @user AND JobId = @id)
            """ : "DELETE FROM dbo.SavedJobs WHERE UserId = @user AND JobId = @id",
            ("@user", user), ("@id", id));
        command.ExecuteNonQuery();
    }

    public int? Apply(int user, int id)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, $"""
            SET NOCOUNT ON;
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            DECLARE @submitted TABLE (ApplicationId INT);
            DECLARE @owner INT=(SELECT UserId FROM dbo.JobSeekerProfiles WITH (UPDLOCK) WHERE UserId=@user);
            INSERT dbo.JobApplications (JobId, CandidateUserId, ResumeId, SubmittedJobTitle, SubmittedCompanyName,
                SubmittedJobDescription, SubmittedJobRequirements, SubmittedResumeName)
            OUTPUT inserted.ApplicationId INTO @submitted
            SELECT j.JobId, @user, resume.ResumeId, j.Title, c.Name, j.Description, j.Requirements, resume.FileName
            FROM dbo.Jobs j WITH (UPDLOCK) JOIN dbo.Companies c ON c.CompanyId=j.CompanyId
            CROSS APPLY (SELECT TOP (1) r.ResumeId,r.FileName FROM dbo.Resumes r
                WHERE r.UserId=@user AND EXISTS (SELECT 1 FROM dbo.CVAnalyses a WHERE a.ResumeId=r.ResumeId
                    AND a.CandidateUserId=@user AND a.Status='completed') ORDER BY r.IsPrimary DESC,r.UploadedAt DESC,r.ResumeId DESC) resume
            WHERE j.JobId = @id AND {OpenJob}
              AND EXISTS (SELECT 1 FROM dbo.CandidateJourney WHERE UserId=@owner AND Unlocked=1)
              AND NOT EXISTS (SELECT 1 FROM dbo.JobApplications WITH (UPDLOCK, HOLDLOCK)
                WHERE JobId = @id AND CandidateUserId = @user)
            INSERT dbo.ApplicationStageHistory (ApplicationId, ChangedByUserId, NewStatus)
            SELECT ApplicationId, @user, 'applied' FROM @submitted;

            INSERT dbo.Notifications (UserId, Title, Message, TargetUrl)
            SELECT @user, 'Application submitted', CONCAT('Your application for ', j.Title, ' was submitted.'),
                CONCAT('/JobSeeker/ApplicationDetails?application=', s.ApplicationId)
            FROM @submitted s JOIN dbo.Jobs j ON j.JobId=@id;

            INSERT dbo.Notifications (UserId, Title, Message, TargetUrl)
            SELECT recipient.UserId, 'New application received', CONCAT(u.FirstName, ' ', u.LastName, ' applied for ', j.Title, '.'),
                CONCAT('/Employer/CandidateProfile?application=', s.ApplicationId)
            FROM @submitted s JOIN dbo.Jobs j ON j.JobId = @id JOIN dbo.Users u ON u.UserId = @user
            CROSS APPLY (
                SELECT j.PostedByUserId AS UserId
                UNION
                SELECT tm.UserId FROM dbo.CompanyTeamMembers tm WHERE tm.CompanyId = j.CompanyId AND tm.AcceptedAt IS NOT NULL
            ) recipient
            JOIN dbo.Users r ON r.UserId = recipient.UserId AND r.IsActive = 1 AND r.Role = 'employer'
            LEFT JOIN dbo.UserSettings settings ON settings.UserId = recipient.UserId
            WHERE COALESCE(settings.NotifyNewApplications, 1) = 1;
            INSERT dbo.Notifications (UserId, Title, Message, TargetUrl)
            SELECT settings.UserId, 'Candidate match', CONCAT('An applicant matches the required skills for ', j.Title, '.'),
                CONCAT('/Employer/AiCandidateMatching?job=', j.JobId)
            FROM @submitted s JOIN dbo.Jobs j ON j.JobId = @id
            JOIN dbo.UserSettings settings ON settings.NotifyCandidateMatches = 1
            JOIN dbo.Users r ON r.UserId = settings.UserId AND r.IsActive = 1 AND r.Role = 'employer'
            WHERE (settings.UserId = j.PostedByUserId OR EXISTS (SELECT 1 FROM dbo.CompanyTeamMembers tm
                WHERE tm.UserId = settings.UserId AND tm.CompanyId = j.CompanyId AND tm.AcceptedAt IS NOT NULL))
                AND EXISTS (SELECT 1 FROM dbo.JobSkills js WHERE js.JobId = j.JobId AND js.IsRequired = 1)
                AND NOT EXISTS (SELECT 1 FROM dbo.JobSkills js WHERE js.JobId = j.JobId AND js.IsRequired = 1
                    AND NOT EXISTS (SELECT 1 FROM dbo.UserSkills us WHERE us.UserId = @user AND us.SkillId = js.SkillId));
            COMMIT;
            SELECT ApplicationId FROM @submitted;
            """, ("@user", user), ("@id", id));
        return command.ExecuteScalar() as int?;
    }

    public void RecordView(int id)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, $"""
            UPDATE j SET ViewCount = ViewCount + 1 FROM dbo.Jobs j WHERE j.JobId = @id AND {OpenJob}
            """, ("@id", id));
        command.ExecuteNonQuery();
    }

    public bool SetStatus(int owner, int id, string status)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, """
            UPDATE dbo.Jobs SET Status = @status
            WHERE PostedByUserId = @owner AND JobId = @id
                AND ((@status = 'paused' AND Status = 'open') OR (@status = 'closed' AND Status IN ('open','paused'))
                    OR (@status = 'open' AND Status = 'paused' AND (ExpiresAt IS NULL OR ExpiresAt >= CONVERT(date, SYSUTCDATETIME()))))
            """, ("@owner", owner), ("@id", id), ("@status", status));
        return command.ExecuteNonQuery() == 1;
    }

    public List<ApplicationRow> CandidateApplications(int user) =>
        Applications("a.CandidateUserId = @user", user, null, forCandidate: true);

    public List<ApplicationRow> EmployerApplications(int user, int? id) =>
        Applications("j.PostedByUserId = @user AND (@id IS NULL OR j.JobId = @id)", user, id);

    private List<ApplicationRow> Applications(string filter, int user, int? id, bool forCandidate = false)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, $"""
            SELECT j.JobId, {(forCandidate ? "COALESCE(a.SubmittedJobTitle,j.Title), COALESCE(a.SubmittedCompanyName,c.Name)" : "j.Title, c.Name")}, a.Status, a.AppliedAt,
                CONCAT(u.FirstName, ' ', u.LastName), p.Headline, a.MatchScore, a.ApplicationId, a.UpdatedAt
            FROM dbo.JobApplications a
            JOIN dbo.Jobs j ON a.JobId = j.JobId
            JOIN dbo.Companies c ON c.CompanyId = j.CompanyId
            JOIN dbo.Users u ON a.CandidateUserId = u.UserId
            JOIN dbo.JobSeekerProfiles p ON p.UserId = u.UserId
            WHERE {filter}
            ORDER BY a.AppliedAt DESC, a.ApplicationId DESC
            """, ("@user", user), ("@id", id));
        using var reader = command.ExecuteReader();
        var results = new List<ApplicationRow>();
        while (reader.Read())
            results.Add(new ApplicationRow(reader.GetInt32(0), reader.GetString(1), reader.GetString(2),
                reader.GetString(3), reader.GetDateTime(4), reader.GetString(5).Trim(), Text(reader, 6),
                reader.IsDBNull(7) ? null : reader.GetDecimal(7), reader.GetInt32(8), reader.GetDateTime(9)));
        return results;
    }

    private static string? Text(SqlDataReader reader, int index) => reader.IsDBNull(index) ? null : reader.GetString(index);
    private static DateTime? Date(SqlDataReader reader, int index) => reader.IsDBNull(index) ? null : reader.GetDateTime(index);
}
