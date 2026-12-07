USE SpeakUpAI;
GO
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF COL_LENGTH('dbo.InterviewSessions', 'PracticeLanguage') IS NULL
    ALTER TABLE dbo.InterviewSessions ADD PracticeLanguage VARCHAR(20) NULL, PracticeLevel VARCHAR(60) NULL,
        PracticeDifficulty VARCHAR(60) NULL, PracticeFocus NVARCHAR(500) NULL, PracticeDescription NVARCHAR(MAX) NULL,
        PracticeResumeId INT NULL, ReminderMinutes INT NOT NULL DEFAULT 0, RemindedAt DATETIME2 NULL, PracticeSeconds INT NULL;

IF COL_LENGTH('dbo.InterviewAnswers', 'Recording') IS NULL
    ALTER TABLE dbo.InterviewAnswers ADD Recording VARBINARY(MAX) NULL, RecordingType VARCHAR(40) NULL,
        PracticeHint NVARCHAR(300) NULL, PracticeLimit INT NULL;

IF COL_LENGTH('dbo.Resumes', 'FileContent') IS NULL
    ALTER TABLE dbo.Resumes ADD FileContent VARBINARY(MAX) NULL, FileType VARCHAR(100) NULL;

IF COL_LENGTH('dbo.InterviewSessions', 'PracticePosition') IS NULL
    ALTER TABLE dbo.InterviewSessions ADD PracticePosition INT NOT NULL DEFAULT 0;

IF COL_LENGTH('dbo.CVAnalyses', 'JobDescription') IS NULL
    ALTER TABLE dbo.CVAnalyses ADD JobTitle NVARCHAR(100) NULL, JobDescription NVARCHAR(MAX) NULL;

IF COL_LENGTH('dbo.JobSeekerProfiles', 'AvatarImage') IS NULL
    ALTER TABLE dbo.JobSeekerProfiles ADD AvatarImage VARBINARY(MAX) NULL, AvatarType VARCHAR(40) NULL;

IF COL_LENGTH('dbo.UserSettings', 'PracticeReminders') IS NULL
    ALTER TABLE dbo.UserSettings ADD PracticeReminders BIT NOT NULL DEFAULT 1,
        PracticeReports BIT NOT NULL DEFAULT 1, ProductUpdates BIT NOT NULL DEFAULT 0;

IF OBJECT_ID('dbo.SavedJobDescriptions', 'U') IS NULL
    CREATE TABLE dbo.SavedJobDescriptions (
        DescriptionId INT IDENTITY PRIMARY KEY,
        UserId INT NOT NULL REFERENCES dbo.JobSeekerProfiles(UserId) ON DELETE CASCADE,
        Title NVARCHAR(100) NOT NULL,
        Body NVARCHAR(MAX) NOT NULL,
        CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
    );

IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID('dbo.InterviewAnswers') AND name='AnswerText' AND system_type_id=167)
BEGIN
    ALTER TABLE dbo.InterviewAnswers ALTER COLUMN AnswerText NVARCHAR(MAX) NULL;
    ALTER TABLE dbo.InterviewAnswers ALTER COLUMN QuestionText NVARCHAR(MAX) NOT NULL;
    ALTER TABLE dbo.InterviewSessions ALTER COLUMN Title NVARCHAR(200) NOT NULL;
    ALTER TABLE dbo.Resumes ALTER COLUMN ExtractedText NVARCHAR(MAX) NULL;
    ALTER TABLE dbo.Resumes ALTER COLUMN FileName NVARCHAR(260) NOT NULL;
    ALTER TABLE dbo.JobSeekerProfiles ALTER COLUMN Summary NVARCHAR(MAX) NULL;
    ALTER TABLE dbo.JobSeekerProfiles ALTER COLUMN DesiredRole NVARCHAR(150) NULL;
    ALTER TABLE dbo.Users ALTER COLUMN FirstName NVARCHAR(100) NOT NULL;
    ALTER TABLE dbo.Users ALTER COLUMN LastName NVARCHAR(100) NOT NULL;
END;

IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID('dbo.InterviewAnswers') AND name='StarSituation' AND system_type_id=167)
BEGIN
    ALTER TABLE dbo.InterviewAnswers ALTER COLUMN StarSituation NVARCHAR(MAX) NULL;
    ALTER TABLE dbo.InterviewAnswers ALTER COLUMN StarTask NVARCHAR(MAX) NULL;
    ALTER TABLE dbo.InterviewAnswers ALTER COLUMN StarAction NVARCHAR(MAX) NULL;
    ALTER TABLE dbo.InterviewAnswers ALTER COLUMN StarResult NVARCHAR(MAX) NULL;
END;

IF COL_LENGTH('dbo.InterviewSessions', 'PracticeReviewPending') IS NULL
    ALTER TABLE dbo.InterviewSessions ADD PracticeReviewPending BIT NOT NULL DEFAULT 0;
IF COL_LENGTH('dbo.InterviewSessions', 'PracticeQuestionModel') IS NULL
    ALTER TABLE dbo.InterviewSessions ADD PracticeQuestionModel NVARCHAR(100) NULL;
IF COL_LENGTH('dbo.InterviewSessions', 'PracticeQuestionCount') IS NULL
    ALTER TABLE dbo.InterviewSessions ADD PracticeQuestionCount INT NULL;
IF COL_LENGTH('dbo.InterviewAnswers', 'Transcript') IS NULL
    ALTER TABLE dbo.InterviewAnswers ADD Transcript NVARCHAR(MAX) NULL;
IF COL_LENGTH('dbo.InterviewAnswers', 'AiEvidence') IS NULL
    ALTER TABLE dbo.InterviewAnswers ADD AiEvidence NVARCHAR(500) NULL;
IF COL_LENGTH('dbo.InterviewAnswers', 'PracticeDeliveryJson') IS NULL
    ALTER TABLE dbo.InterviewAnswers ADD PracticeDeliveryJson NVARCHAR(240) NULL;
IF COL_LENGTH('dbo.InterviewReports', 'AiModel') IS NULL
    ALTER TABLE dbo.InterviewReports ADD AiModel NVARCHAR(100) NULL;
IF COL_LENGTH('dbo.InterviewReports', 'PracticeCommunicationJson') IS NULL
    ALTER TABLE dbo.InterviewReports ADD PracticeCommunicationJson NVARCHAR(MAX) NULL;
IF COL_LENGTH('dbo.CVAnalyses', 'AiModel') IS NULL
    ALTER TABLE dbo.CVAnalyses ADD AiModel NVARCHAR(100) NULL;

IF COL_LENGTH('dbo.CVAnalyses', 'CandidateUserId') IS NULL
BEGIN
    ALTER TABLE dbo.CVAnalyses ADD CandidateUserId INT NULL, ResumeFileName NVARCHAR(260) NULL;
    DECLARE @resumeConstraint SYSNAME=(SELECT name FROM sys.foreign_keys
        WHERE parent_object_id=OBJECT_ID('dbo.CVAnalyses') AND referenced_object_id=OBJECT_ID('dbo.Resumes'));
    IF @resumeConstraint IS NOT NULL
    BEGIN
        DECLARE @dropResumeConstraint NVARCHAR(400)=N'ALTER TABLE dbo.CVAnalyses DROP CONSTRAINT ' + QUOTENAME(@resumeConstraint);
        EXEC sys.sp_executesql @dropResumeConstraint;
    END;
    ALTER TABLE dbo.CVAnalyses ALTER COLUMN ResumeId INT NULL;
    ALTER TABLE dbo.CVAnalyses ADD CONSTRAINT FK_CVAnalyses_Resume FOREIGN KEY (ResumeId) REFERENCES dbo.Resumes(ResumeId);
    EXEC sys.sp_executesql N'
        UPDATE a SET CandidateUserId=r.UserId, ResumeFileName=r.FileName
        FROM dbo.CVAnalyses a JOIN dbo.Resumes r ON r.ResumeId=a.ResumeId;
        ALTER TABLE dbo.CVAnalyses ALTER COLUMN CandidateUserId INT NOT NULL;
        ALTER TABLE dbo.CVAnalyses ALTER COLUMN ResumeFileName NVARCHAR(260) NOT NULL;
        ALTER TABLE dbo.CVAnalyses ADD CONSTRAINT FK_CVAnalyses_Candidate
            FOREIGN KEY (CandidateUserId) REFERENCES dbo.JobSeekerProfiles(UserId) ON DELETE CASCADE;
        CREATE INDEX IX_CVAnalyses_Candidate ON dbo.CVAnalyses(CandidateUserId, CreatedAt DESC, CVAnalysisId DESC);';
END;

IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID('dbo.InterviewAnswers') AND name='Feedback' AND system_type_id=167)
    ALTER TABLE dbo.InterviewAnswers ALTER COLUMN Feedback NVARCHAR(MAX) NULL;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID('dbo.InterviewReports') AND name='Summary' AND system_type_id=167)
BEGIN
    ALTER TABLE dbo.InterviewReports ALTER COLUMN Summary NVARCHAR(MAX) NULL;
    ALTER TABLE dbo.InterviewReports ALTER COLUMN StrengthsJson NVARCHAR(MAX) NULL;
    ALTER TABLE dbo.InterviewReports ALTER COLUMN ImprovementsJson NVARCHAR(MAX) NULL;
    ALTER TABLE dbo.InterviewReports ALTER COLUMN RecommendationsJson NVARCHAR(MAX) NULL;
END;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID('dbo.TrainingPlanItems') AND name='Title' AND system_type_id=167)
BEGIN
    ALTER TABLE dbo.TrainingPlanItems ALTER COLUMN Title NVARCHAR(200) NOT NULL;
    ALTER TABLE dbo.TrainingPlanItems ALTER COLUMN Description NVARCHAR(MAX) NULL;
END;

IF COL_LENGTH('dbo.TrainingPlanItems', 'VideoTopic') IS NULL
    ALTER TABLE dbo.TrainingPlanItems ADD VideoTopic VARCHAR(30) NULL;
IF COL_LENGTH('dbo.InterviewSessions', 'EmployerContextJson') IS NULL
    ALTER TABLE dbo.InterviewSessions ADD EmployerContextJson NVARCHAR(MAX) NULL;

IF COL_LENGTH('dbo.InterviewSessions', 'RealInterviewDate') IS NULL
    ALTER TABLE dbo.InterviewSessions ADD RealInterviewDate DATE NULL, PracticeCvReviewed BIT NOT NULL DEFAULT 0;
IF COL_LENGTH('dbo.InterviewAnswers', 'PracticeAdapted') IS NULL
    ALTER TABLE dbo.InterviewAnswers ADD PracticeAdapted BIT NOT NULL DEFAULT 0;
IF COL_LENGTH('dbo.InterviewAnswers', 'PracticeResumeAnchor') IS NULL
    ALTER TABLE dbo.InterviewAnswers ADD PracticeResumeAnchor NVARCHAR(160) NULL;

EXEC sys.sp_executesql N'CREATE OR ALTER VIEW dbo.CandidateJourney AS
SELECT p.UserId, cv.HasCv, currentSession.InterviewId, COALESCE(items.Total,0) AS TotalTasks,
    COALESCE(items.Completed,0) AS CompletedTasks,
    CAST(CASE WHEN cv.HasCv=1 AND currentSession.OverallScore>=75 AND previousSession.InterviewId IS NOT NULL
        AND previousItems.Total>0 AND previousItems.Total=previousItems.Completed THEN 1 ELSE 0 END AS bit) AS Unlocked,
    currentSession.OverallScore AS LatestScore, previousSession.OverallScore AS PreviousScore,
    previousSession.InterviewId AS PreviousInterviewId
FROM dbo.JobSeekerProfiles p
CROSS APPLY (SELECT CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.CVAnalyses a
    WHERE a.CandidateUserId=p.UserId AND a.Status=''completed'' AND a.ResumeId IS NOT NULL)
    THEN 1 ELSE 0 END AS bit) AS HasCv) cv
OUTER APPLY (SELECT TOP (1) s.InterviewId,s.CompletedAt,s.OverallScore
    FROM dbo.InterviewSessions s WHERE s.CandidateUserId=p.UserId AND s.Status=''completed'' AND s.PracticeApplicationId IS NULL
    AND (s.PracticeCvReviewed=1 OR EXISTS (SELECT 1 FROM dbo.CVAnalyses a WHERE a.CandidateUserId=p.UserId
        AND a.ResumeId=s.PracticeResumeId AND a.Status=''completed''))
    AND EXISTS (SELECT 1 FROM dbo.InterviewReports r WHERE r.InterviewId=s.InterviewId)
    AND EXISTS (SELECT 1 FROM dbo.InterviewAnswers a WHERE a.InterviewId=s.InterviewId AND
        (NULLIF(LTRIM(RTRIM(a.AnswerText)),'''') IS NOT NULL OR a.Recording IS NOT NULL))
    ORDER BY s.CompletedAt DESC,s.InterviewId DESC) currentSession
OUTER APPLY (SELECT TOP (1) s.InterviewId,s.CompletedAt,s.OverallScore
    FROM dbo.InterviewSessions s WHERE s.CandidateUserId=p.UserId AND s.Status=''completed'' AND s.PracticeApplicationId IS NULL
    AND (s.PracticeCvReviewed=1 OR EXISTS (SELECT 1 FROM dbo.CVAnalyses a WHERE a.CandidateUserId=p.UserId
        AND a.ResumeId=s.PracticeResumeId AND a.Status=''completed''))
    AND EXISTS (SELECT 1 FROM dbo.InterviewReports r WHERE r.InterviewId=s.InterviewId)
    AND EXISTS (SELECT 1 FROM dbo.InterviewAnswers a WHERE a.InterviewId=s.InterviewId AND
        (NULLIF(LTRIM(RTRIM(a.AnswerText)),'''') IS NOT NULL OR a.Recording IS NOT NULL))
    AND (s.CompletedAt<currentSession.CompletedAt OR (s.CompletedAt=currentSession.CompletedAt AND s.InterviewId<currentSession.InterviewId))
    ORDER BY s.CompletedAt DESC,s.InterviewId DESC) previousSession
OUTER APPLY (SELECT COUNT(*) AS Total, SUM(CASE WHEN t.Status=''completed'' THEN 1 ELSE 0 END) AS Completed
    FROM dbo.TrainingPlanItems t WHERE t.UserId=p.UserId AND t.SourceInterviewId=currentSession.InterviewId) items
OUTER APPLY (SELECT COUNT(*) AS Total, SUM(CASE WHEN t.Status=''completed'' THEN 1 ELSE 0 END) AS Completed
    FROM dbo.TrainingPlanItems t WHERE t.UserId=p.UserId AND t.SourceInterviewId=previousSession.InterviewId) previousItems;';

COMMIT;
GO
