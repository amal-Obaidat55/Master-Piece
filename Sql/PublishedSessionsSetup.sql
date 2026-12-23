USE SpeakUpAI;
GO

IF OBJECT_ID('dbo.ExpertPublishedSessions', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ExpertPublishedSessions (
        SessionId INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        ExpertUserId INT NOT NULL REFERENCES dbo.ExpertProfiles(UserId) ON DELETE CASCADE,
        Title NVARCHAR(120) NOT NULL,
        Description NVARCHAR(2000) NULL,
        StartsAt DATETIME2 NOT NULL,
        EndsAt DATETIME2 NOT NULL,
        Price DECIMAL(10,2) NOT NULL CHECK (Price >= 0),
        Currency VARCHAR(3) NOT NULL,
        IsPublished BIT NOT NULL DEFAULT 1,
        CONSTRAINT CK_ExpertPublishedSessions_Time CHECK (EndsAt > StartsAt)
    );
    CREATE INDEX IX_ExpertPublishedSessions_ExpertTime
        ON dbo.ExpertPublishedSessions (ExpertUserId, StartsAt) INCLUDE (EndsAt, IsPublished);
END;
GO

IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID('dbo.ExpertBookings') AND name='Title' AND system_type_id=167)
    ALTER TABLE dbo.ExpertBookings ALTER COLUMN Title NVARCHAR(200) NOT NULL;
GO
