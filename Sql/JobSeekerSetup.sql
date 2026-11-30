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

COMMIT;
GO
