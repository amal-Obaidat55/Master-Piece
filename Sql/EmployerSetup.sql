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
