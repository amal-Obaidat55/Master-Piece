-- Additive migration: no current accounts, evaluation data, or payments are changed.
-- Execute in the SpeakUp database. Safe to rerun.
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;
BEGIN TRANSACTION;
IF OBJECT_ID('dbo.SeekerSubscriptions','U') IS NULL
    CREATE TABLE dbo.SeekerSubscriptions (
        UserId INT NOT NULL PRIMARY KEY REFERENCES dbo.Users(UserId) ON DELETE CASCADE,
        TrialStartedAt DATETIME2 NULL,
        TestPaidThrough DATETIME2 NULL
    );
-- Only newly registered seekers get a pending onboarding row. Existing accounts are not changed.
IF OBJECT_ID('dbo.SeekerPlanOnboarding','U') IS NULL
    CREATE TABLE dbo.SeekerPlanOnboarding (
        UserId INT NOT NULL PRIMARY KEY REFERENCES dbo.Users(UserId) ON DELETE CASCADE,
        PresentedAt DATETIME2 NULL
    );
IF OBJECT_ID('dbo.SeekerSubscriptionPayments','U') IS NULL
BEGIN
    CREATE TABLE dbo.SeekerSubscriptionPayments (
        PaymentId UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
        UserId INT NOT NULL REFERENCES dbo.Users(UserId) ON DELETE CASCADE,
        Mode VARCHAR(16) NOT NULL CHECK(Mode IN ('demo','sandbox')),
        Status VARCHAR(32) NOT NULL CHECK(Status IN ('created','initiating','awaiting_confirmation','confirming','demo_confirmed','sandbox_confirmed','rejected','uncertain','refunded')),
        Amount DECIMAL(12,3) NOT NULL CHECK(Amount>0),
        Currency CHAR(3) NOT NULL CHECK(Currency='JOD'),
        MessageId NVARCHAR(160) NULL,
        InstructionId NVARCHAR(160) NULL,
        ConfirmationId NVARCHAR(160) NULL,
        CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
    );
    CREATE INDEX IX_SeekerSubscriptionPayments_User ON dbo.SeekerSubscriptionPayments(UserId, CreatedAt DESC);
    CREATE UNIQUE INDEX UX_SeekerSubscriptionPayments_Message ON dbo.SeekerSubscriptionPayments(MessageId) WHERE MessageId IS NOT NULL;
    CREATE UNIQUE INDEX UX_SeekerSubscriptionPayments_Confirmation ON dbo.SeekerSubscriptionPayments(ConfirmationId) WHERE ConfirmationId IS NOT NULL;
END;
-- New offerings are additive. Old confirmed payments retain their amounts and product history.
IF COL_LENGTH('dbo.SeekerSubscriptions','InterviewCredits') IS NULL
    ALTER TABLE dbo.SeekerSubscriptions ADD InterviewCredits INT NOT NULL CONSTRAINT DF_SeekerSubscriptions_InterviewCredits DEFAULT 0 WITH VALUES;
IF COL_LENGTH('dbo.SeekerSubscriptionPayments','Product') IS NULL
    ALTER TABLE dbo.SeekerSubscriptionPayments ADD Product VARCHAR(16) NOT NULL CONSTRAINT DF_SeekerSubscriptionPayments_Product DEFAULT 'monthly' WITH VALUES;
IF OBJECT_ID('dbo.CK_SeekerSubscriptionPayments_Product','C') IS NULL
    EXEC(N'ALTER TABLE dbo.SeekerSubscriptionPayments ADD CONSTRAINT CK_SeekerSubscriptionPayments_Product CHECK(Product IN (''monthly'',''interview''))');
IF OBJECT_ID('dbo.CK_SeekerSubscriptions_InterviewCredits','C') IS NULL
    EXEC(N'ALTER TABLE dbo.SeekerSubscriptions ADD CONSTRAINT CK_SeekerSubscriptions_InterviewCredits CHECK(InterviewCredits>=0)');
-- Older installations: allow the 'refunded' status used when a plan is cancelled within 24 hours.
DECLARE @statusCheck SYSNAME=(SELECT TOP(1) name FROM sys.check_constraints WHERE parent_object_id=OBJECT_ID('dbo.SeekerSubscriptionPayments')
    AND definition LIKE '%awaiting_confirmation%' AND definition NOT LIKE '%refunded%');
IF @statusCheck IS NOT NULL
BEGIN
    DECLARE @dropStatusCheck NVARCHAR(400)=N'ALTER TABLE dbo.SeekerSubscriptionPayments DROP CONSTRAINT '+QUOTENAME(@statusCheck);
    EXEC(@dropStatusCheck);
    EXEC(N'ALTER TABLE dbo.SeekerSubscriptionPayments ADD CONSTRAINT CK_SeekerSubscriptionPayments_Status CHECK(Status IN (''created'',''initiating'',''awaiting_confirmation'',''confirming'',''demo_confirmed'',''sandbox_confirmed'',''rejected'',''uncertain'',''refunded''))');
END;
IF OBJECT_ID('dbo.SeekerSubscriptionUsage','U') IS NULL
BEGIN
    CREATE TABLE dbo.SeekerSubscriptionUsage (
        UserId INT NOT NULL REFERENCES dbo.Users(UserId) ON DELETE CASCADE,
        Feature VARCHAR(32) NOT NULL,
        OperationId NVARCHAR(100) NOT NULL,
        CompletedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_SeekerSubscriptionUsage PRIMARY KEY(UserId, Feature, OperationId)
    );
    CREATE INDEX IX_SeekerSubscriptionUsage_Period ON dbo.SeekerSubscriptionUsage(UserId,Feature,CompletedAt);
END;
COMMIT;
