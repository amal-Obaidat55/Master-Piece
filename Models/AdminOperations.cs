namespace SpeakUp.Models;

public partial class AdminStore
{
    public bool SchedulePractice(int candidate,string title,string type,int duration,DateTime starts,int maximumDaily)
        => Write("""
            INSERT dbo.InterviewSessions (CandidateUserId,Title,InterviewType,Status,ScheduledAt,DurationMinutes)
            SELECT @user,@title,@type,'scheduled',@starts,@duration
            WHERE (SELECT COUNT(*) FROM dbo.InterviewSessions WITH (UPDLOCK,HOLDLOCK)
                WHERE CandidateUserId=@user AND Status<>'cancelled' AND ScheduledAt>=CONVERT(date,@starts)
                AND ScheduledAt<DATEADD(day,1,CONVERT(date,@starts)))<@maximum
            """,("@user",candidate),("@title",title),("@type",type),("@starts",starts),("@duration",duration),("@maximum",maximumDaily))==1;

    public List<AdminSchedule> Schedules()
    {
        var schedules = Read("""
        SELECT i.InterviewId,'interview',i.Title,CONCAT(u.FirstName,' ',u.LastName),'AI practice',
            i.ScheduledAt,DATEADD(minute,i.DurationMinutes,i.ScheduledAt),i.Status,CAST(NULL AS varchar(max))
        FROM dbo.InterviewSessions i JOIN dbo.Users u ON u.UserId=i.CandidateUserId WHERE i.ScheduledAt IS NOT NULL
        UNION ALL
        SELECT b.BookingId,'booking',b.Title,CONCAT(u.FirstName,' ',u.LastName),CONCAT(e.FirstName,' ',e.LastName),
            b.StartsAt,b.EndsAt,b.Status,b.CandidateNotes
        FROM dbo.ExpertBookings b JOIN dbo.Users u ON u.UserId=b.CandidateUserId JOIN dbo.Users e ON e.UserId=b.ExpertUserId
        UNION ALL
        SELECT h.HiringInterviewId,'hiring_interview',j.Title,CONCAT(u.FirstName,' ',u.LastName),h.Interviewer,
            h.StartsAt,CAST(NULL AS datetime2),h.Status,h.Message
        FROM dbo.HiringInterviews h JOIN dbo.JobApplications a ON a.ApplicationId=h.ApplicationId
        JOIN dbo.Jobs j ON j.JobId=a.JobId JOIN dbo.Users u ON u.UserId=a.CandidateUserId
        ORDER BY 6 DESC,1 DESC
        """, r => new AdminSchedule(r.GetInt32(0),r.GetString(1),r.GetString(2),r.GetString(3).Trim(),
            r.GetString(4).Trim(),r.GetDateTime(5),Date(r,6),r.GetString(7),Text(r,8)));
        if (Read("SELECT OBJECT_ID('dbo.ExpertPublishedSessions','U')", r => !r.IsDBNull(0)).Single())
            schedules.AddRange(Read("""
                SELECT s.SessionId,'published_session',s.Title,'Offer (not a booking)',CONCAT(e.FirstName,' ',e.LastName),
                    s.StartsAt,s.EndsAt,CASE WHEN s.IsPublished=1 THEN 'published' ELSE 'draft' END,s.Description
                FROM dbo.ExpertPublishedSessions s JOIN dbo.Users e ON e.UserId=s.ExpertUserId
                """, r => new AdminSchedule(r.GetInt32(0),r.GetString(1),r.GetString(2),r.GetString(3).Trim(),
                    r.GetString(4).Trim(),r.GetDateTime(5),Date(r,6),r.GetString(7),Text(r,8))));
        return schedules.OrderByDescending(item => item.Date).ThenByDescending(item => item.Id).ToList();
    }

    public bool CancelSchedule(string kind,int id)
    {
        var sql = kind switch
        {
            "interview" => "UPDATE dbo.InterviewSessions SET Status='cancelled' WHERE InterviewId=@id AND Status='scheduled'",
            "booking" => "UPDATE dbo.ExpertBookings SET Status='cancelled' WHERE BookingId=@id AND Status IN ('booked','confirmed')",
            _ => null
        };
        return sql is not null && Write(sql,("@id",id)) == 1;
    }

    public List<AdminDocument> Documents() => Read("""
        SELECT r.ResumeId,'cv',r.FileName,CONCAT(u.FirstName,' ',u.LastName),r.UploadedAt,r.ReviewStatus,r.ExtractedText,r.FileUrl
        FROM dbo.Resumes r JOIN dbo.Users u ON u.UserId=r.UserId
        UNION ALL
        SELECT j.JobId,'job',j.Title,c.Name,j.CreatedAt,j.ReviewStatus,j.Description,CAST(NULL AS varchar(1000))
        FROM dbo.Jobs j JOIN dbo.Companies c ON c.CompanyId=j.CompanyId
        ORDER BY 5 DESC,1 DESC
        """,r => new AdminDocument(r.GetInt32(0),r.GetString(1),r.GetString(2),r.GetString(3).Trim(),r.GetDateTime(4),
            r.GetString(5),Text(r,6),Text(r,7)));

    public Dictionary<int,int> ResumeAnalyses() => Read("""
        SELECT ResumeId,COUNT(*) FROM dbo.CVAnalyses WHERE ResumeId IS NOT NULL GROUP BY ResumeId
        """,r => (r.GetInt32(0),r.GetInt32(1))).ToDictionary(x => x.Item1,x => x.Item2);

    public bool ReviewDocument(string kind,int id,string status) => Write(kind == "cv"
        ? "UPDATE dbo.Resumes SET ReviewStatus=@status WHERE ResumeId=@id"
        : "UPDATE dbo.Jobs SET ReviewStatus=@status WHERE JobId=@id AND NOT (ReviewStatus='Flagged' AND @status='Pending')",
        ("@id",id),("@status",status)) == 1;

    public bool DeleteResume(int id) => Write("""
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;
        DECLARE @owner INT=(SELECT UserId FROM dbo.Resumes WHERE ResumeId=@id);
        DECLARE @lockedOwner INT=(SELECT UserId FROM dbo.JobSeekerProfiles WITH (UPDLOCK) WHERE UserId=@owner);
        UPDATE dbo.JobApplications SET ResumeId=NULL WHERE ResumeId=@id;
        UPDATE dbo.InterviewSessions SET PracticeResumeId=NULL WHERE PracticeResumeId=@id;
        DELETE dbo.CVAnalyses WHERE ResumeId=@id AND CandidateUserId=@lockedOwner;
        DELETE dbo.Resumes WHERE ResumeId=@id;
        COMMIT;
        """,("@id",id)) > 0;

    public int Broadcast(string message,string? url,bool admins) => Write("""
        INSERT dbo.Notifications (UserId,Title,Message,TargetUrl)
        SELECT UserId,'SpeakUp',@message,@url FROM dbo.Users WHERE IsActive=1 AND (@admins=0 OR Role='admin')
        """,("@message",message),("@url",url),("@admins",admins));

    public List<AdminNotification> Notifications(int user, int count) => Read("""
        SELECT TOP (@count) NotificationId,Title,Message,TargetUrl,IsRead,CreatedAt
        FROM dbo.Notifications WHERE UserId=@user ORDER BY CreatedAt DESC,NotificationId DESC
        """,r => new AdminNotification(r.GetInt32(0),r.GetString(1),r.GetString(2),LegacyRoutes.SavedLink(Text(r,3)),
            r.GetBoolean(4),r.GetDateTime(5)),("@user",user),("@count",count));

    public void MarkRead(int user) => Write("UPDATE dbo.Notifications SET IsRead=1 WHERE UserId=@user AND IsRead=0",("@user",user));

    public void DismissNotification(int user, int id) => Write("""
        DELETE dbo.Notifications WHERE NotificationId=@id AND UserId=@user
        """,("@id",id),("@user",user));

    public string? DisabledPage(string normalizedPath) => Read("""
        SELECT Body FROM dbo.ContentBlocks WHERE AudienceRole='admin' AND ContentKey=@key AND IsPublished=1
        """,r => r.GetString(0),("@key","access:" + normalizedPath)).SingleOrDefault();

    public string? Welcome(string role) => Read("""
        SELECT Body FROM dbo.ContentBlocks
        WHERE AudienceRole=@role AND ContentKey='dashboard-welcome' AND IsPublished=1
        """,r => r.GetString(0),("@role",role)).SingleOrDefault();

    public void SaveWelcome(Dictionary<string,string> copy,int user,bool publish)
    {
        using var connection=database.Open();
        using var transaction=connection.BeginTransaction();
        Save("admin","config:copy-draft","copy-draft",System.Text.Json.JsonSerializer.Serialize(copy),true);
        if (publish)
            foreach (var (role, message) in copy)
                Save(role,"dashboard-welcome","Dashboard welcome",message,message.Length>0);
        transaction.Commit();

        void Save(string role,string key,string title,string body,bool published)
        {
            using var command=Database.Command(connection,UpsertContentSql,("@role",role),("@key",key),("@title",title),
                ("@body",body),("@published",published),("@user",user));
            command.Transaction=transaction;
            command.ExecuteNonQuery();
        }
    }
}
