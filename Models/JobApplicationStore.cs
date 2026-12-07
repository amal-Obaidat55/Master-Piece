using System.Text.Json;

namespace SpeakUp.Models;

public record ApplicationEvent(string Status, DateTime At);

public record CandidateApplication(int Id, int JobId, string Title, string Company, string Status, DateTime AppliedAt,
    DateTime UpdatedAt, string Description, string? Requirements, bool HasPostingSnapshot, int? ResumeId,
    string? ResumeName, bool HasResumeFile, DateTime? FollowUpOn, string? Notes, IReadOnlyList<ApplicationEvent> Events,
    string? PostingUrl = null, EmployerResearch? Research = null)
{
    public bool IsClosed => Status is "hired" or "rejected" or "withdrawn";
    public string Url => Link(Id);
    public static string Link(int id) => $"/Job%20seeker/application-details.html?application={id}";
}

public sealed record CandidateApplicationView(CandidateApplication Application, IReadOnlyList<HiringInterview> Interviews,
    IReadOnlyList<PracticeRow> Practice, CvAnalysis? CvAnalysis)
{
    public HiringInterview? NextInterview(DateTime now) => Interviews.FirstOrDefault(item =>
        item.Starts > now && item.Status is "pending" or "confirmed");
}

public sealed record ApplicationFollowUp(int Id, string Role, DateTime Due);

public partial class JobStore
{
    public CandidateApplication? CandidateApplicationDetails(int user, int id)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction(System.Data.IsolationLevel.RepeatableRead);
        using var command = Database.Command(connection, """
            SELECT a.ApplicationId,a.JobId,COALESCE(a.SubmittedJobTitle,j.Title),COALESCE(a.SubmittedCompanyName,c.Name),
                a.Status,a.AppliedAt,a.UpdatedAt,COALESCE(a.SubmittedJobDescription,j.Description),
                CASE WHEN a.SubmittedJobDescription IS NULL THEN j.Requirements ELSE a.SubmittedJobRequirements END,
                CAST(IIF(a.SubmittedJobDescription IS NULL,0,1) AS bit),a.ResumeId,
                COALESCE(a.SubmittedResumeName,r.FileName),CAST(IIF(r.FileContent IS NULL,0,1) AS bit),
                a.CandidateFollowUpOn,a.CandidateNotes,a.CandidatePostingUrl,a.CandidateCompanyResearch
            FROM dbo.JobApplications a JOIN dbo.Jobs j ON j.JobId=a.JobId JOIN dbo.Companies c ON c.CompanyId=j.CompanyId
            LEFT JOIN dbo.Resumes r ON r.ResumeId=a.ResumeId AND r.UserId=a.CandidateUserId
            WHERE a.ApplicationId=@id AND a.CandidateUserId=@user;
            SELECT h.NewStatus,h.ChangedAt FROM dbo.ApplicationStageHistory h
            JOIN dbo.JobApplications a ON a.ApplicationId=h.ApplicationId
            WHERE h.ApplicationId=@id AND a.CandidateUserId=@user ORDER BY h.ChangedAt,h.StageHistoryId;
            """, ("@id", id), ("@user", user));
        command.Transaction = transaction;
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        var application = new CandidateApplication(reader.GetInt32(0), reader.GetInt32(1), reader.GetString(2),
            reader.GetString(3), reader.GetString(4), reader.GetDateTime(5), reader.GetDateTime(6), reader.GetString(7),
            Text(reader, 8), reader.GetBoolean(9), reader.IsDBNull(10) ? null : reader.GetInt32(10), Text(reader, 11),
            reader.GetBoolean(12), Date(reader, 13), Text(reader, 14), [], Text(reader, 15), ReadResearch(Text(reader, 16)));
        var events = new List<ApplicationEvent>();
        if (reader.NextResult())
            while (reader.Read()) events.Add(new(reader.GetString(0), reader.GetDateTime(1)));
        reader.Close();
        transaction.Commit();
        if (events.Count == 0 || events[0].Status != "applied") events.Insert(0, new("applied", application.AppliedAt));
        if (events[^1].Status != application.Status) events.Add(new(application.Status, application.UpdatedAt));
        return application with { Events = events };
    }

    private static EmployerResearch? ReadResearch(string? value)
    {
        try { return value is null ? null : JsonSerializer.Deserialize<EmployerResearch>(value); }
        catch (JsonException) { return null; }
    }

    public bool SaveCandidateResearch(int user, int id, string? url, EmployerResearch? research)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, """
            UPDATE dbo.JobApplications SET CandidateCompanyResearch=CASE WHEN @research IS NOT NULL THEN @research
                WHEN ISNULL(CandidatePostingUrl,'')=ISNULL(@url,'') THEN CandidateCompanyResearch END,
                CandidatePostingUrl=@url WHERE CandidateUserId=@user AND ApplicationId=@id
            """, ("@user", user), ("@id", id), ("@url", url), ("@research", research is null ? null : JsonSerializer.Serialize(research)));
        return command.ExecuteNonQuery() == 1;
    }

    public SeekerFile? CandidateApplicationResume(int user, int id)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, """
            SELECT COALESCE(a.SubmittedResumeName,r.FileName),r.FileContent,r.FileType
            FROM dbo.JobApplications a JOIN dbo.Resumes r ON r.ResumeId=a.ResumeId AND r.UserId=a.CandidateUserId
            WHERE a.ApplicationId=@id AND a.CandidateUserId=@user AND r.FileContent IS NOT NULL
            """, ("@id", id), ("@user", user));
        using var reader = command.ExecuteReader();
        return reader.Read() ? new(reader.GetString(0), (byte[])reader[1], Text(reader, 2) ?? "application/octet-stream") : null;
    }

    public bool SaveCandidateFollowUp(int user, int id, DateOnly? due, string? notes)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, """
            UPDATE dbo.JobApplications SET CandidateFollowUpOn=@due, CandidateNotes=@notes,
                CandidateFollowUpNotified=CASE WHEN CandidateFollowUpOn=@due THEN CandidateFollowUpNotified ELSE 0 END
            WHERE ApplicationId=@id AND CandidateUserId=@user AND (@due IS NULL OR Status NOT IN ('hired','rejected','withdrawn'))
            """, ("@id", id), ("@user", user), ("@due", due?.ToDateTime(TimeOnly.MinValue)), ("@notes", notes));
        return command.ExecuteNonQuery() == 1;
    }

    public List<ApplicationFollowUp> CandidateFollowUps(int user, DateTime through)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, """
            SELECT TOP (3) a.ApplicationId,COALESCE(a.SubmittedJobTitle,j.Title),a.CandidateFollowUpOn
            FROM dbo.JobApplications a JOIN dbo.Jobs j ON j.JobId=a.JobId
            WHERE a.CandidateUserId=@user AND a.CandidateFollowUpOn<=@through AND a.Status NOT IN ('hired','rejected','withdrawn')
            ORDER BY a.CandidateFollowUpOn,a.ApplicationId
            """, ("@user", user), ("@through", through));
        using var reader = command.ExecuteReader();
        var results = new List<ApplicationFollowUp>();
        while (reader.Read()) results.Add(new(reader.GetInt32(0), reader.GetString(1), reader.GetDateTime(2)));
        return results;
    }
}
