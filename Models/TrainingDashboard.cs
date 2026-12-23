namespace SpeakUp.Models;

public sealed record TrainingPlanSummary(int? InterviewId, string? Title, DateTime? Date, decimal? Score,
    bool HasReport, int Tasks, int Completed, int InProgress)
{
    public string Link => InterviewId is int id ? $"/JobSeeker/AiTrainingPlan?interview={id}" : "/JobSeeker/AiTrainingPlan?scope=independent";
    public int CompletionPercent => PercentComplete(Completed, Tasks);
    public static int PercentComplete(int completed, int total)
    {
        if (total <= 0 || completed <= 0) return 0;
        if (completed >= total) return 100;
        return Math.Min(99, (int)Math.Round(completed * 100m / total, MidpointRounding.AwayFromZero));
    }
}

public sealed record TrainingDashboard(IReadOnlyList<TrainingPlanSummary> History, TrainingPlanSummary? Selected,
    IReadOnlyList<TrainingItem> Tasks, CandidateJourney Journey);

public partial class JobSeekerStore
{
    public List<TrainingPlanSummary> TrainingHistory(int user)
    {
        var plans = Read("""
        WITH plans AS (
            SELECT SourceInterviewId, COUNT(*) AS Total,
                SUM(CASE WHEN Status='completed' THEN 1 ELSE 0 END) AS Done,
                SUM(CASE WHEN Status='in_progress' THEN 1 ELSE 0 END) AS Active
            FROM dbo.TrainingPlanItems WHERE UserId=@user GROUP BY SourceInterviewId
        )
        SELECT i.InterviewId,i.Title,COALESCE(i.CompletedAt,i.StartedAt,i.CreatedAt) AS PracticeDate,i.OverallScore,
            CAST(CASE WHEN r.ReportId IS NULL THEN 0 ELSE 1 END AS bit),ISNULL(p.Total,0),ISNULL(p.Done,0),ISNULL(p.Active,0)
        FROM dbo.InterviewSessions i LEFT JOIN plans p ON p.SourceInterviewId=i.InterviewId
        LEFT JOIN dbo.InterviewReports r ON r.InterviewId=i.InterviewId
        WHERE i.CandidateUserId=@user AND i.ApplicationId IS NULL AND (r.ReportId IS NOT NULL OR p.Total>0)
        UNION ALL
        SELECT NULL,NULL,NULL,NULL,CAST(0 AS bit),Total,Done,Active FROM plans WHERE SourceInterviewId IS NULL
        ORDER BY PracticeDate DESC,InterviewId DESC
        """, r => new TrainingPlanSummary(Number(r,0),Text(r,1),Date(r,2),Amount(r,3),r.GetBoolean(4),
            r.GetInt32(5),r.GetInt32(6),r.GetInt32(7)), ("@user", user));
        var tasks = Training(user).ToLookup(task => task.InterviewId);
        return plans.Select(plan => plan with { Tasks = tasks[plan.InterviewId].Count(),
            Completed = tasks[plan.InterviewId].Count(task => task.Status == "completed"),
            InProgress = tasks[plan.InterviewId].Count(task => task.Status == "in_progress") }).ToList();
    }
}
