USE SpeakUpAI;
GO

IF COL_LENGTH('dbo.Jobs', 'Department') IS NULL
    ALTER TABLE dbo.Jobs ADD Department NVARCHAR(60) NULL;
IF COL_LENGTH('dbo.Jobs', 'ExperienceLevel') IS NULL
    ALTER TABLE dbo.Jobs ADD ExperienceLevel NVARCHAR(60) NULL;
IF COL_LENGTH('dbo.Jobs', 'Requirements') IS NULL
    ALTER TABLE dbo.Jobs ADD Requirements NVARCHAR(MAX) NULL;
IF COL_LENGTH('dbo.Jobs', 'SalaryRange') IS NULL
    ALTER TABLE dbo.Jobs ADD SalaryRange NVARCHAR(150) NULL;
IF COL_LENGTH('dbo.Jobs', 'HiringManager') IS NULL
    ALTER TABLE dbo.Jobs ADD HiringManager NVARCHAR(100) NULL;
IF COL_LENGTH('dbo.JobSeekerProfiles', 'PreparationGoal') IS NULL
    ALTER TABLE dbo.JobSeekerProfiles ADD PreparationGoal INT NULL;
IF COL_LENGTH('dbo.Companies', 'CompanySize') IS NULL
    ALTER TABLE dbo.Companies ADD CompanySize NVARCHAR(60) NULL;
IF COL_LENGTH('dbo.Companies', 'CompanyValues') IS NULL
    ALTER TABLE dbo.Companies ADD CompanyValues NVARCHAR(300) NULL;
IF COL_LENGTH('dbo.Companies', 'UpdatedAt') IS NULL
    ALTER TABLE dbo.Companies ADD UpdatedAt DATETIME2 NULL;
IF COL_LENGTH('dbo.Companies', 'ContactEmail') IS NULL
    ALTER TABLE dbo.Companies ADD ContactEmail NVARCHAR(255) NULL;
IF COL_LENGTH('dbo.ExpertProfiles', 'SessionMinutes') IS NULL
    ALTER TABLE dbo.ExpertProfiles ADD SessionMinutes INT NULL;
IF COL_LENGTH('dbo.Users', 'EmailConfirmationRequired') IS NULL
    ALTER TABLE dbo.Users ADD EmailConfirmationRequired BIT NOT NULL DEFAULT 0;
IF COL_LENGTH('dbo.Users', 'EmailConfirmedAt') IS NULL
    ALTER TABLE dbo.Users ADD EmailConfirmedAt DATETIME2 NULL;
IF COL_LENGTH('dbo.Users', 'EmailConfirmationSentAt') IS NULL
    ALTER TABLE dbo.Users ADD EmailConfirmationSentAt DATETIME2 NULL;
IF COL_LENGTH('dbo.Users', 'EmailConfirmationCodeHash') IS NULL
    ALTER TABLE dbo.Users ADD EmailConfirmationCodeHash NVARCHAR(512) NULL;
IF COL_LENGTH('dbo.Users', 'PasswordResetSentAt') IS NULL
    ALTER TABLE dbo.Users ADD PasswordResetSentAt DATETIME2 NULL;
GO

IF OBJECT_ID('dbo.NotificationEmailQueue', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.NotificationEmailQueue (
        NotificationId INT NOT NULL PRIMARY KEY,
        UserId INT NOT NULL,
        DeliveryState NVARCHAR(16) NOT NULL CONSTRAINT DF_NotificationEmailQueue_State DEFAULT N'pending',
        Attempts TINYINT NOT NULL CONSTRAINT DF_NotificationEmailQueue_Attempts DEFAULT 0,
        NextAttemptAt DATETIME2 NOT NULL CONSTRAINT DF_NotificationEmailQueue_Next DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_NotificationEmailQueue_Updated DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_NotificationEmailQueue_Notification FOREIGN KEY (NotificationId) REFERENCES dbo.Notifications(NotificationId) ON DELETE CASCADE
    );
END;
GO

CREATE OR ALTER TRIGGER dbo.QueueNotificationEmail
ON dbo.Notifications
AFTER INSERT
AS
BEGIN
    SET NOCOUNT ON;
    INSERT dbo.NotificationEmailQueue (NotificationId, UserId)
    SELECT i.NotificationId, i.UserId
    FROM inserted i
    JOIN dbo.Users u ON u.UserId=i.UserId
    WHERE u.IsActive=1 AND (u.EmailConfirmationRequired=0 OR u.EmailConfirmedAt IS NOT NULL);
END;
GO
