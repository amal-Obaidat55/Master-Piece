namespace SpeakUp.Models;

public sealed record CoachCandidateProfile(string? TargetRole, string? ProfileSummary, bool HasReviewedCv,
    decimal? LatestCvMatchScore, string? LatestPracticeRole, decimal? LatestPracticeScore, string? LatestLanguageLevel,
    int CompletedTrainingTasks, int TotalTrainingTasks, string? LatestWeaknesses = null, string? CurrentTraining = null);

public partial class JobSeekerStore
{
    public string[] CoachTrainingVideoUrls(int user, string preference) => Read("""
        SELECT DISTINCT t.VideoTopic,t.Category,i.PracticeLanguage,i.InterviewType
        FROM dbo.TrainingPlanItems t
        LEFT JOIN dbo.InterviewSessions i ON i.InterviewId=t.SourceInterviewId AND i.CandidateUserId=t.UserId
        WHERE t.UserId=@user
        """, r => TrainingSchedule.Video(TrainingSchedule.VideoTopic(Text(r, 0), Text(r, 1), Text(r, 3)),
            Text(r, 2) is { } language && !string.IsNullOrWhiteSpace(language) ? language : preference), ("@user", user))
        .OfType<TrainingVideo>().Select(video => video.Url).Distinct(StringComparer.Ordinal).ToArray();

    public CoachCandidateProfile? CoachProfile(int user) => Read("""
        SELECT p.DesiredRole,p.Summary,j.HasCv,cv.OverallScore,practice.Title,practice.OverallScore,
            practice.PracticeCommunicationJson,j.CompletedTasks,j.TotalTasks,practice.ImprovementsJson,
            (SELECT STRING_AGG(CONVERT(NVARCHAR(MAX),CONCAT(t.Title,N': ',t.Description)),N' | ')
             FROM dbo.TrainingPlanItems t WHERE t.UserId=p.UserId AND t.SourceInterviewId=j.InterviewId AND t.Status<>'completed')
        FROM dbo.JobSeekerProfiles p
        JOIN dbo.Users u ON u.UserId=p.UserId AND u.Role='job_seeker' AND u.IsActive=1
        JOIN dbo.CandidateJourney j ON j.UserId=p.UserId
        OUTER APPLY (
            SELECT TOP (1) a.OverallScore FROM dbo.CVAnalyses a
            WHERE a.CandidateUserId=p.UserId AND a.Status='completed'
            ORDER BY a.CreatedAt DESC,a.CVAnalysisId DESC
        ) cv
        OUTER APPLY (
            SELECT TOP (1) i.Title,i.OverallScore,r.PracticeCommunicationJson,r.ImprovementsJson
            FROM dbo.InterviewSessions i JOIN dbo.InterviewReports r ON r.InterviewId=i.InterviewId
            WHERE i.CandidateUserId=p.UserId AND i.Status='completed' AND i.ApplicationId IS NULL
            ORDER BY COALESCE(i.CompletedAt,i.StartedAt,i.CreatedAt) DESC,i.InterviewId DESC
        ) practice
        WHERE p.UserId=@user
        """, r => new CoachCandidateProfile(Text(r, 0), Text(r, 1), r.GetBoolean(2), Amount(r, 3), Text(r, 4),
            Amount(r, 5), InterviewCommunicationReview.Read(Text(r, 6))?.Language?.Level, r.GetInt32(7), r.GetInt32(8), Text(r, 9), Text(r, 10)),
        ("@user", user)).SingleOrDefault();
}
