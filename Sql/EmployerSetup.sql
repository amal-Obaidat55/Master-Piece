USE SpeakUpAI;
GO

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF COL_LENGTH('dbo.Jobs', 'ViewCount') IS NULL
    ALTER TABLE dbo.Jobs ADD ViewCount INT NOT NULL DEFAULT 0;

IF COL_LENGTH('dbo.UserSettings', 'EmployerTimeZone') IS NULL
    ALTER TABLE dbo.UserSettings ADD EmployerTimeZone VARCHAR(40) NOT NULL DEFAULT 'Asia/Amman',
        NotifyNewApplications BIT NOT NULL DEFAULT 1,
        NotifyHiringInterviews BIT NOT NULL DEFAULT 1,
        NotifyCandidateMatches BIT NOT NULL DEFAULT 0;

IF OBJECT_ID('dbo.CompanyTeamMembers', 'U') IS NULL
    CREATE TABLE dbo.CompanyTeamMembers (
        UserId INT PRIMARY KEY REFERENCES dbo.Users(UserId),
        CompanyId INT NOT NULL REFERENCES dbo.Companies(CompanyId),
        Role VARCHAR(20) NOT NULL CHECK (Role IN ('recruiter', 'manager', 'admin')),
        AcceptedAt DATETIME2 NULL
    );

IF OBJECT_ID('dbo.HiringInterviews', 'U') IS NULL
    CREATE TABLE dbo.HiringInterviews (
        HiringInterviewId INT IDENTITY PRIMARY KEY,
        ApplicationId INT NOT NULL REFERENCES dbo.JobApplications(ApplicationId),
        CreatedByUserId INT NOT NULL REFERENCES dbo.Users(UserId),
        StartsAt DATETIME2 NOT NULL,
        Format VARCHAR(20) NOT NULL CHECK (Format IN ('Video call', 'On-site', 'Phone')),
        Interviewer NVARCHAR(100) NOT NULL,
        Message NVARCHAR(1000) NULL,
        Status VARCHAR(20) NOT NULL DEFAULT 'pending'
            CHECK (Status IN ('pending', 'confirmed', 'declined', 'cancelled', 'completed')),
        CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
    );

IF OBJECT_ID('dbo.HiringScorecards', 'U') IS NULL
    CREATE TABLE dbo.HiringScorecards (
        ScorecardId INT IDENTITY PRIMARY KEY,
        ApplicationId INT NOT NULL REFERENCES dbo.JobApplications(ApplicationId),
        EvaluatorUserId INT NOT NULL REFERENCES dbo.Users(UserId),
        SkillsScore TINYINT NOT NULL CHECK (SkillsScore BETWEEN 1 AND 5),
        ExperienceScore TINYINT NOT NULL CHECK (ExperienceScore BETWEEN 1 AND 5),
        CommunicationScore TINYINT NOT NULL CHECK (CommunicationScore BETWEEN 1 AND 5),
        RoleFitScore TINYINT NOT NULL CHECK (RoleFitScore BETWEEN 1 AND 5),
        Notes NVARCHAR(2400) NULL,
        UpdatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
        CONSTRAINT UQ_HiringScorecards_Application_Evaluator UNIQUE (ApplicationId, EvaluatorUserId)
    );

IF OBJECT_ID('dbo.EmployerMessages', 'U') IS NULL
    CREATE TABLE dbo.EmployerMessages (
        MessageId INT IDENTITY PRIMARY KEY,
        ApplicationId INT NOT NULL REFERENCES dbo.JobApplications(ApplicationId),
        SenderUserId INT NOT NULL REFERENCES dbo.Users(UserId),
        Subject NVARCHAR(180) NOT NULL,
        Body NVARCHAR(MAX) NOT NULL,
        SentAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
    );
IF COL_LENGTH('dbo.EmployerMessages', 'Body') IS NOT NULL
   AND EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID('dbo.EmployerMessages') AND name='Body' AND max_length<>-1)
    ALTER TABLE dbo.EmployerMessages ALTER COLUMN Body NVARCHAR(MAX) NOT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.EmployerMessages') AND name='IX_EmployerMessages_Application_SentAt')
    CREATE INDEX IX_EmployerMessages_Application_SentAt ON dbo.EmployerMessages(ApplicationId, SentAt DESC);

IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.Jobs') AND name = 'Title' AND system_type_id = 167)
BEGIN
    ALTER TABLE dbo.Jobs ALTER COLUMN Title NVARCHAR(200) NOT NULL;
    ALTER TABLE dbo.Jobs ALTER COLUMN Description NVARCHAR(MAX) NOT NULL;
    ALTER TABLE dbo.Jobs ALTER COLUMN Location NVARCHAR(150) NULL;
END;

IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.Companies') AND name = 'Name' AND system_type_id = 167)
BEGIN
    ALTER TABLE dbo.Companies ALTER COLUMN Name NVARCHAR(200) NOT NULL;
    ALTER TABLE dbo.Companies ALTER COLUMN Description NVARCHAR(MAX) NULL;
    ALTER TABLE dbo.Companies ALTER COLUMN Location NVARCHAR(150) NULL;
    ALTER TABLE dbo.Companies ALTER COLUMN Industry NVARCHAR(120) NULL;
END;

COMMIT;
GO
