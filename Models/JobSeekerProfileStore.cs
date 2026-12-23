using Microsoft.Data.SqlClient;

namespace SpeakUp.Models;

public partial class JobSeekerStore
{
    public SeekerProfile Profile(int user) => Read("""
        SELECT CONCAT(u.FirstName,' ',u.LastName),u.Email,u.Phone,p.DesiredRole,p.Summary,u.CreatedAt,
            CAST(IIF(p.AvatarImage IS NULL,0,1) AS bit),COALESCE(s.Theme,'light'),COALESCE(s.LanguageCode,''),
            ISNULL(s.PracticeReminders,1),ISNULL(s.PracticeReports,1),ISNULL(s.ProductUpdates,0)
        FROM dbo.Users u JOIN dbo.JobSeekerProfiles p ON p.UserId=u.UserId
        LEFT JOIN dbo.UserSettings s ON s.UserId=u.UserId WHERE u.UserId=@user
        """, r => new SeekerProfile
    {
        Name = r.GetString(0).Trim(), Email = r.GetString(1), Phone = Text(r, 2), TargetRole = Text(r, 3),
        Headline = Text(r, 4), Created = r.GetDateTime(5), HasAvatar = r.GetBoolean(6), Theme = r.GetString(7),
        LanguageId = r.GetString(8), EmailReminders = r.GetBoolean(9), ReportEmails = r.GetBoolean(10),
        ProductEmails = r.GetBoolean(11)
    }, ("@user", user)).Single();

    public bool SaveProfile(int user, SeekerProfile profile)
    {
        var parts = profile.Name.Trim().Split(' ', 2, StringSplitOptions.TrimEntries);
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        try
        {
            using var save = Command(connection, transaction, """
                UPDATE dbo.Users SET FirstName=@first,LastName=@last,Email=@email,Phone=@phone,UpdatedAt=SYSUTCDATETIME()
                    ,EmailConfirmedAt=CASE WHEN Email<>@email THEN NULL ELSE EmailConfirmedAt END
                    ,EmailConfirmationSentAt=CASE WHEN Email<>@email THEN NULL ELSE EmailConfirmationSentAt END
                    ,EmailConfirmationCodeHash=CASE WHEN Email<>@email THEN NULL ELSE EmailConfirmationCodeHash END
                WHERE UserId=@user AND Role='job_seeker';
                UPDATE dbo.JobSeekerProfiles SET DesiredRole=@role,Summary=@summary,UpdatedAt=SYSUTCDATETIME() WHERE UserId=@user;
                """, ("@user", user), ("@first", parts[0]), ("@last", parts.Length == 2 ? parts[1] : ""),
                ("@email", profile.Email.Trim()), ("@phone", profile.Phone), ("@role", profile.TargetRole), ("@summary", profile.Headline));
            save.ExecuteNonQuery();
            transaction.Commit();
            return true;
        }
        catch (SqlException e) when (e.Number is 2601 or 2627) { return false; }
    }

    public void Preferences(int user, string theme, string language, bool reminders, bool reports, bool updates) => Write("""
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;
        IF NOT EXISTS (SELECT 1 FROM dbo.UserSettings WITH (UPDLOCK,HOLDLOCK) WHERE UserId=@user)
            INSERT dbo.UserSettings (UserId) VALUES (@user);
        UPDATE dbo.UserSettings SET Theme=@theme,LanguageCode=@language,PracticeReminders=@reminders,PracticeReports=@reports,
            ProductUpdates=@updates,UpdatedAt=SYSUTCDATETIME() WHERE UserId=@user;
        COMMIT;
        """, ("@user", user), ("@theme", theme), ("@language", language), ("@reminders", reminders), ("@reports", reports), ("@updates", updates));

    public bool WantsUpdates(int user) => Scalar("""
        SELECT COUNT(*) FROM dbo.UserSettings WHERE UserId=@user AND ProductUpdates=1
        """, ("@user", user)) > 0;

    public SeekerFile? Avatar(int user) => Read("""
        SELECT AvatarImage,AvatarType FROM dbo.JobSeekerProfiles WHERE UserId=@user AND AvatarImage IS NOT NULL
        """, r => new SeekerFile("Profile photo", (byte[])r[0], r.GetString(1)), ("@user", user)).SingleOrDefault();

    public void SaveAvatar(int user, SeekerFile file) => Write("""
        UPDATE dbo.JobSeekerProfiles SET AvatarImage=@image,AvatarType=@type,UpdatedAt=SYSUTCDATETIME() WHERE UserId=@user
        """, ("@user", user), ("@image", file.Content), ("@type", file.Type));

    public bool DeleteAccount(int user, string passwordHash) => Scalar("""
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;
        IF NOT EXISTS (SELECT 1 FROM dbo.Users WITH (UPDLOCK) WHERE UserId=@user AND Role='job_seeker' AND PasswordHash=@hash)
        BEGIN
            COMMIT;
            SELECT 0;
            RETURN;
        END;
        DELETE dbo.ExpertReviews WHERE CandidateUserId=@user OR BookingId IN (SELECT BookingId FROM dbo.ExpertBookings WHERE CandidateUserId=@user);
        DELETE dbo.ExpertBookings WHERE CandidateUserId=@user;
        UPDATE dbo.TrainingPlanItems SET SourceInterviewId=NULL WHERE SourceInterviewId IN
            (SELECT InterviewId FROM dbo.InterviewSessions WHERE CandidateUserId=@user);
        DELETE dbo.InterviewSessions WHERE CandidateUserId=@user;
        DELETE h FROM dbo.HiringInterviews h JOIN dbo.JobApplications a ON a.ApplicationId=h.ApplicationId WHERE a.CandidateUserId=@user;
        UPDATE dbo.InterviewSessions SET ApplicationId=NULL WHERE ApplicationId IN
            (SELECT ApplicationId FROM dbo.JobApplications WHERE CandidateUserId=@user);
        DELETE dbo.JobApplications WHERE CandidateUserId=@user;
        UPDATE dbo.ApplicationStageHistory SET ChangedByUserId=NULL WHERE ChangedByUserId=@user;
        UPDATE dbo.InterviewQuestions SET CreatedByUserId=NULL WHERE CreatedByUserId=@user;
        UPDATE dbo.ContentBlocks SET UpdatedByUserId=NULL WHERE UpdatedByUserId=@user;
        UPDATE dbo.PlatformSchedules SET CreatedByUserId=NULL WHERE CreatedByUserId=@user;
        -- Preserve business records if this account previously held an employer or expert role.
        IF EXISTS (SELECT 1 FROM dbo.Companies WHERE OwnerUserId=@user)
            OR EXISTS (SELECT 1 FROM dbo.Jobs WHERE PostedByUserId=@user)
            OR EXISTS (SELECT 1 FROM dbo.HiringInterviews WHERE CreatedByUserId=@user)
            OR EXISTS (SELECT 1 FROM dbo.ExpertBookings WHERE ExpertUserId=@user)
            OR EXISTS (SELECT 1 FROM dbo.ExpertReviews WHERE ExpertUserId=@user)
        BEGIN
            DELETE dbo.JobSeekerProfiles WHERE UserId=@user;
            DELETE dbo.Notifications WHERE UserId=@user;
            DELETE dbo.UserSettings WHERE UserId=@user;
            DELETE dbo.CompanyTeamMembers WHERE UserId=@user;
            UPDATE dbo.Users SET Email=CONCAT('deleted-',NEWID(),'@speakup.invalid'),PasswordHash='deleted', FirstName='Deleted',
                LastName='account',Phone=NULL,AvatarUrl=NULL,IsActive=0,UpdatedAt=SYSUTCDATETIME() WHERE UserId=@user;
        END
        ELSE
        BEGIN
            DELETE dbo.CompanyTeamMembers WHERE UserId=@user;
            DELETE dbo.Users WHERE UserId=@user;
        END;
        COMMIT;
        SELECT 1;
        """, ("@user", user), ("@hash", passwordHash)) == 1;

    public List<int> DueReminderUsers(bool practiceEnabled = true) => Read("""
        SELECT DISTINCT UserId FROM (
            SELECT CandidateUserId AS UserId FROM dbo.InterviewSessions
            WHERE @practice=1 AND Status='scheduled' AND ReminderMinutes>0 AND RemindedAt IS NULL
                AND ScheduledAt>=SYSUTCDATETIME() AND DATEADD(minute,-ReminderMinutes,ScheduledAt)<=SYSUTCDATETIME()
            UNION
            SELECT CandidateUserId FROM dbo.JobApplications
            WHERE CandidateFollowUpOn<=@today AND CandidateFollowUpNotified=0
                AND Status NOT IN ('hired','rejected','withdrawn')
        ) due
        """, reader => reader.GetInt32(0), ("@today", TrainingSchedule.Today), ("@practice", practiceEnabled));

    public void Reminders(int user, bool practiceEnabled = true) => Write("""
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;
        DECLARE @due TABLE (Id INT,Title NVARCHAR(200),Starts DATETIME2);
        UPDATE dbo.InterviewSessions SET RemindedAt=SYSUTCDATETIME()
        OUTPUT inserted.InterviewId,inserted.Title,inserted.ScheduledAt INTO @due
        WHERE CandidateUserId=@user AND @practice=1 AND Status='scheduled' AND ReminderMinutes>0 AND RemindedAt IS NULL
            AND ScheduledAt>=SYSUTCDATETIME() AND DATEADD(minute,-ReminderMinutes,ScheduledAt)<=SYSUTCDATETIME()
            AND NOT EXISTS (SELECT 1 FROM dbo.UserSettings WHERE UserId=@user AND PracticeReminders=0);
        INSERT dbo.Notifications (UserId,Title,Message,TargetUrl)
        SELECT @user,'Practice reminder',CONCAT(Title,' is scheduled for ',CONVERT(varchar(16),Starts,120),' UTC.'),
            CONCAT('/JobSeeker/History#interview-',Id) FROM @due;

        DECLARE @followUps TABLE (Id INT,Title NVARCHAR(200));
        UPDATE dbo.JobApplications SET CandidateFollowUpNotified=1
        OUTPUT inserted.ApplicationId,inserted.SubmittedJobTitle INTO @followUps
        WHERE CandidateUserId=@user AND CandidateFollowUpOn<=@today AND CandidateFollowUpNotified=0
              AND Status NOT IN ('hired','rejected','withdrawn');
        INSERT dbo.Notifications (UserId,Title,Message,TargetUrl)
        SELECT @user,'Application follow-up',CASE WHEN Title IS NULL THEN 'You have a follow-up due for a job application.'
            ELSE CONCAT('Follow up on your application for ',Title,'.') END,
            CONCAT('/JobSeeker/ApplicationDetails?application=',f.Id,'#follow-up')
        FROM @followUps f;
        COMMIT;
        """, ("@user", user), ("@today", TrainingSchedule.Today), ("@practice", practiceEnabled));
}
