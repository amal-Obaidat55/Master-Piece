using Microsoft.Data.SqlClient;

namespace SpeakUp.Models;

public sealed class EmployerExperienceStore(Database database)
{
    public EmployerAnalytics Analytics(int owner)
    {
        var jobs = Read("""
            SELECT j.JobId,j.Title,j.Status,j.ViewCount,COUNT(a.ApplicationId),
                SUM(CASE WHEN a.Status='applied' THEN 1 ELSE 0 END),
                SUM(CASE WHEN a.Status='screening' THEN 1 ELSE 0 END),
                SUM(CASE WHEN a.Status='interview' THEN 1 ELSE 0 END),
                SUM(CASE WHEN a.Status='offer' THEN 1 ELSE 0 END),
                SUM(CASE WHEN a.Status='hired' THEN 1 ELSE 0 END),
                SUM(CASE WHEN a.Status='rejected' THEN 1 ELSE 0 END)
            FROM dbo.Jobs j LEFT JOIN dbo.JobApplications a ON a.JobId=j.JobId
            WHERE j.PostedByUserId=@owner AND j.Status<>'removed'
            GROUP BY j.JobId,j.Title,j.Status,j.ViewCount
            ORDER BY COALESCE(MAX(j.PostedAt),MAX(j.CreatedAt)) DESC,j.JobId DESC
            """, r => new EmployerJobMetric(r.GetInt32(0),r.GetString(1),r.GetString(2),r.GetInt32(3),r.GetInt32(4),
                r.GetInt32(5),r.GetInt32(6),r.GetInt32(7),r.GetInt32(8),r.GetInt32(9),r.GetInt32(10)), ("@owner",owner));
        var total = jobs.Sum(j => j.Applicants);
        var hired = jobs.Sum(j => j.Hired);
        return new EmployerAnalytics(jobs,total,jobs.Sum(j=>j.New),jobs.Sum(j=>j.Screening),jobs.Sum(j=>j.Interviews),
            jobs.Sum(j=>j.Offers),hired,jobs.Sum(j=>j.Rejected),total == 0 ? 0 : Math.Round(100m*hired/total,1),
            jobs.Count == 0 ? 0 : Math.Round((decimal)total/jobs.Count,1));
    }

    public HiringScorecard? Scorecard(int owner, int user, int application) => Read("""
        SELECT s.SkillsScore,s.ExperienceScore,s.CommunicationScore,s.RoleFitScore,s.Notes,s.UpdatedAt
        FROM dbo.HiringScorecards s JOIN dbo.JobApplications a ON a.ApplicationId=s.ApplicationId
        JOIN dbo.Jobs j ON j.JobId=a.JobId
        WHERE s.ApplicationId=@application AND s.EvaluatorUserId=@user AND j.PostedByUserId=@owner
        """, r => new HiringScorecard(r.GetInt32(0),r.GetInt32(1),r.GetInt32(2),r.GetInt32(3),Text(r,4),r.GetDateTime(5)),
        ("@owner",owner),("@user",user),("@application",application)).SingleOrDefault();

    public List<HiringScorecardReview> Reviews(int owner,int application)=>Read("""
        SELECT CONCAT(u.FirstName,' ',u.LastName),s.SkillsScore,s.ExperienceScore,s.CommunicationScore,s.RoleFitScore,s.Notes,s.UpdatedAt
        FROM dbo.HiringScorecards s JOIN dbo.Users u ON u.UserId=s.EvaluatorUserId
        JOIN dbo.JobApplications a ON a.ApplicationId=s.ApplicationId JOIN dbo.Jobs j ON j.JobId=a.JobId
        WHERE j.PostedByUserId=@owner AND s.ApplicationId=@application ORDER BY s.UpdatedAt DESC
        """,r=>new HiringScorecardReview(r.GetString(0).Trim(),new HiringScorecard(r.GetInt32(1),r.GetInt32(2),
          r.GetInt32(3),r.GetInt32(4),Text(r,5),r.GetDateTime(6))),("@owner",owner),("@application",application));

    public bool SaveScorecard(int owner,int user,int application,HiringScorecardInput score)
    {
        using var connection=database.Open();
        using var command=Database.Command(connection,"""
            MERGE dbo.HiringScorecards WITH (HOLDLOCK) AS target
            USING (SELECT @application ApplicationId,@user EvaluatorUserId) AS source
              ON target.ApplicationId=source.ApplicationId AND target.EvaluatorUserId=source.EvaluatorUserId
            WHEN MATCHED THEN UPDATE SET SkillsScore=@skills,ExperienceScore=@experience,
              CommunicationScore=@communication,RoleFitScore=@fit,Notes=@notes,UpdatedAt=SYSUTCDATETIME()
            WHEN NOT MATCHED AND EXISTS (SELECT 1 FROM dbo.JobApplications a JOIN dbo.Jobs j ON j.JobId=a.JobId
              WHERE a.ApplicationId=@application AND j.PostedByUserId=@owner)
              THEN INSERT(ApplicationId,EvaluatorUserId,SkillsScore,ExperienceScore,CommunicationScore,RoleFitScore,Notes)
                   VALUES(@application,@user,@skills,@experience,@communication,@fit,@notes);
            SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.HiringScorecards WHERE ApplicationId=@application AND EvaluatorUserId=@user) THEN 1 ELSE 0 END;
            """,("@owner",owner),("@user",user),("@application",application),("@skills",score.Skills!.Value),
            ("@experience",score.Experience!.Value),("@communication",score.Communication!.Value),("@fit",score.RoleFit!.Value),("@notes",score.Notes));
        return (int)command.ExecuteScalar()! == 1;
    }

    public List<EmployerMessage> Messages(int owner) => Read("""
        SELECT m.MessageId,m.ApplicationId,CONCAT(u.FirstName,' ',u.LastName),j.Title,m.Subject,m.Body,m.SentAt,
               CONCAT(sender.FirstName,' ',sender.LastName)
        FROM dbo.EmployerMessages m JOIN dbo.JobApplications a ON a.ApplicationId=m.ApplicationId
        JOIN dbo.Jobs j ON j.JobId=a.JobId JOIN dbo.Users u ON u.UserId=a.CandidateUserId
        JOIN dbo.Users sender ON sender.UserId=m.SenderUserId
        WHERE j.PostedByUserId=@owner ORDER BY m.SentAt DESC,m.MessageId DESC
        """,r=>new EmployerMessage(r.GetInt32(0),r.GetInt32(1),r.GetString(2).Trim(),r.GetString(3),
            r.GetString(4),r.GetString(5),r.GetDateTime(6),r.GetString(7).Trim()),("@owner",owner));

    public bool SendMessage(int owner,int sender,int application,string subject,string body)
    {
        using var connection=database.Open();
        using var command=Database.Command(connection,"""
            SET XACT_ABORT ON; BEGIN TRANSACTION;
            DECLARE @candidate INT,@job INT,@title NVARCHAR(200);
            SELECT @candidate=a.CandidateUserId,@job=j.JobId,@title=j.Title FROM dbo.JobApplications a
              JOIN dbo.Jobs j ON j.JobId=a.JobId JOIN dbo.Users u ON u.UserId=a.CandidateUserId AND u.IsActive=1
              WHERE a.ApplicationId=@application AND j.PostedByUserId=@owner;
            IF @candidate IS NULL BEGIN ROLLBACK; SELECT 0; RETURN; END;
            INSERT dbo.EmployerMessages(ApplicationId,SenderUserId,Subject,Body)
              VALUES(@application,@sender,@subject,@body);
            INSERT dbo.Notifications(UserId,Title,Message,TargetUrl)
              VALUES(@candidate,@subject,@body,
                CONCAT('/Job%20seeker/application-details.html?application=',@application,'#employer-message'));
            COMMIT; SELECT 1;
            """,("@owner",owner),("@sender",sender),("@application",application),
            ("@subject",subject.Trim()),("@body",body.Trim()));
        return (int)command.ExecuteScalar()! == 1;
    }

    private List<T> Read<T>(string sql,Func<SqlDataReader,T> map,params (string,object?)[] args)
    {
        using var connection=database.Open(); using var command=Database.Command(connection,sql,args);
        using var reader=command.ExecuteReader(); var rows=new List<T>(); while(reader.Read()) rows.Add(map(reader)); return rows;
    }
    private static string? Text(SqlDataReader r,int i)=>r.IsDBNull(i)?null:r.GetString(i);
}
