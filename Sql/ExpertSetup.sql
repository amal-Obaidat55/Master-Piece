USE SpeakUpAI;
GO

IF COL_LENGTH('dbo.ExpertProfiles', 'AvailabilityTimeZone') IS NULL
    ALTER TABLE dbo.ExpertProfiles ADD AvailabilityTimeZone VARCHAR(80) NULL;

-- Expert profiles are written in Arabic too.
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID('dbo.ExpertProfiles') AND name='Headline' AND system_type_id=167)
BEGIN
    ALTER TABLE dbo.ExpertProfiles ALTER COLUMN Headline NVARCHAR(200) NULL;
    ALTER TABLE dbo.ExpertProfiles ALTER COLUMN Organization NVARCHAR(200) NULL;
    ALTER TABLE dbo.ExpertProfiles ALTER COLUMN Location NVARCHAR(150) NULL;
    ALTER TABLE dbo.ExpertProfiles ALTER COLUMN Bio NVARCHAR(MAX) NULL;
END;

IF COL_LENGTH('dbo.ExpertBookings', 'Focus') IS NULL
    ALTER TABLE dbo.ExpertBookings ADD Focus NVARCHAR(120) NULL;

IF COL_LENGTH('dbo.ExpertBookings', 'Currency') IS NULL
    ALTER TABLE dbo.ExpertBookings ADD Currency VARCHAR(3) NULL;

IF OBJECT_ID('dbo.ExpertBlockedDates', 'U') IS NULL
    CREATE TABLE dbo.ExpertBlockedDates (
        ExpertUserId INT NOT NULL REFERENCES dbo.ExpertProfiles(UserId) ON DELETE CASCADE,
        BlockedDate DATE NOT NULL,
        Note NVARCHAR(300) NULL,
        PRIMARY KEY (ExpertUserId, BlockedDate)
    );
GO

IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID('dbo.ExpertBookings') AND name='CandidateNotes' AND system_type_id=167)
BEGIN
    ALTER TABLE dbo.ExpertBookings ALTER COLUMN CandidateNotes NVARCHAR(MAX) NULL;
    ALTER TABLE dbo.ExpertBookings ALTER COLUMN ExpertNotes NVARCHAR(MAX) NULL;
END;
GO
