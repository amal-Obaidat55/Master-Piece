USE SpeakUpAI;
GO
IF COL_LENGTH('dbo.NotificationEmailQueue', 'AcceptedAt') IS NULL
    ALTER TABLE dbo.NotificationEmailQueue ADD AcceptedAt DATETIME2 NULL;
IF COL_LENGTH('dbo.NotificationEmailQueue', 'LastError') IS NULL
    ALTER TABLE dbo.NotificationEmailQueue ADD LastError NVARCHAR(80) NULL;
GO
