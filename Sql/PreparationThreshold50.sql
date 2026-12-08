USE SpeakUpAI;
GO
CREATE OR ALTER VIEW dbo.CandidateJourney AS
SELECT p.UserId, cv.HasCv, currentSession.InterviewId, COALESCE(items.Total,0) AS TotalTasks,
    COALESCE(items.Completed,0) AS CompletedTasks,
    CAST(CASE WHEN cv.HasCv=1 AND currentSession.OverallScore>=50 THEN 1 ELSE 0 END AS bit) AS Unlocked,
    currentSession.OverallScore AS LatestScore, previousSession.OverallScore AS PreviousScore,
    previousSession.InterviewId AS PreviousInterviewId
FROM dbo.JobSeekerProfiles p
CROSS APPLY (SELECT CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.CVAnalyses a
    WHERE a.CandidateUserId=p.UserId AND a.Status='completed' AND a.ResumeId IS NOT NULL)
    THEN 1 ELSE 0 END AS bit) AS HasCv) cv
OUTER APPLY (SELECT TOP (1) s.InterviewId,s.CompletedAt,s.OverallScore
    FROM dbo.InterviewSessions s WHERE s.CandidateUserId=p.UserId AND s.Status='completed' AND s.PracticeApplicationId IS NULL
    AND (s.PracticeCvReviewed=1 OR EXISTS (SELECT 1 FROM dbo.CVAnalyses a WHERE a.CandidateUserId=p.UserId
        AND a.ResumeId=s.PracticeResumeId AND a.Status='completed'))
    AND EXISTS (SELECT 1 FROM dbo.InterviewReports r WHERE r.InterviewId=s.InterviewId)
    AND EXISTS (SELECT 1 FROM dbo.InterviewAnswers a WHERE a.InterviewId=s.InterviewId AND
        (NULLIF(LTRIM(RTRIM(a.AnswerText)),'') IS NOT NULL OR a.Recording IS NOT NULL))
    ORDER BY s.CompletedAt DESC,s.InterviewId DESC) currentSession
OUTER APPLY (SELECT TOP (1) s.InterviewId,s.CompletedAt,s.OverallScore
    FROM dbo.InterviewSessions s WHERE s.CandidateUserId=p.UserId AND s.Status='completed' AND s.PracticeApplicationId IS NULL
    AND (s.PracticeCvReviewed=1 OR EXISTS (SELECT 1 FROM dbo.CVAnalyses a WHERE a.CandidateUserId=p.UserId
        AND a.ResumeId=s.PracticeResumeId AND a.Status='completed'))
    AND EXISTS (SELECT 1 FROM dbo.InterviewReports r WHERE r.InterviewId=s.InterviewId)
    AND EXISTS (SELECT 1 FROM dbo.InterviewAnswers a WHERE a.InterviewId=s.InterviewId AND
        (NULLIF(LTRIM(RTRIM(a.AnswerText)),'') IS NOT NULL OR a.Recording IS NOT NULL))
    AND (s.CompletedAt<currentSession.CompletedAt OR (s.CompletedAt=currentSession.CompletedAt AND s.InterviewId<currentSession.InterviewId))
    ORDER BY s.CompletedAt DESC,s.InterviewId DESC) previousSession
OUTER APPLY (SELECT COUNT(*) AS Total, SUM(CASE WHEN t.Status='completed' THEN 1 ELSE 0 END) AS Completed
    FROM dbo.TrainingPlanItems t WHERE t.UserId=p.UserId AND t.SourceInterviewId=currentSession.InterviewId) items
OUTER APPLY (SELECT COUNT(*) AS Total, SUM(CASE WHEN t.Status='completed' THEN 1 ELSE 0 END) AS Completed
    FROM dbo.TrainingPlanItems t WHERE t.UserId=p.UserId AND t.SourceInterviewId=previousSession.InterviewId) previousItems;
GO
