-- Additive and repeatable. Existing seeker subscriptions and payments are untouched.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID('dbo.WorkspaceSubscriptions','U') IS NULL
    CREATE TABLE dbo.WorkspaceSubscriptions (
        UserId INT NOT NULL PRIMARY KEY REFERENCES dbo.Users(UserId),
        Role VARCHAR(16) NOT NULL CHECK(Role IN ('employer','expert')),
        TestPaidThrough DATETIME2 NULL
    );
IF OBJECT_ID('dbo.WorkspacePlanOnboarding','U') IS NULL
    CREATE TABLE dbo.WorkspacePlanOnboarding (
        UserId INT NOT NULL PRIMARY KEY REFERENCES dbo.Users(UserId),
        Role VARCHAR(16) NOT NULL CHECK(Role IN ('employer','expert')),
        PresentedAt DATETIME2 NULL
    );
IF OBJECT_ID('dbo.WorkspaceSubscriptionPayments','U') IS NULL
BEGIN
    CREATE TABLE dbo.WorkspaceSubscriptionPayments (
        PaymentId UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
        UserId INT NOT NULL REFERENCES dbo.Users(UserId),
        Role VARCHAR(16) NOT NULL CHECK(Role IN ('employer','expert')),
        Product VARCHAR(24) NOT NULL CHECK(Product IN ('employer_pro','expert_pro')),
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
    CREATE INDEX IX_WorkspaceSubscriptionPayments_User ON dbo.WorkspaceSubscriptionPayments(UserId,CreatedAt DESC);
    CREATE UNIQUE INDEX UX_WorkspaceSubscriptionPayments_Message ON dbo.WorkspaceSubscriptionPayments(MessageId) WHERE MessageId IS NOT NULL;
    CREATE UNIQUE INDEX UX_WorkspaceSubscriptionPayments_Confirmation ON dbo.WorkspaceSubscriptionPayments(ConfirmationId) WHERE ConfirmationId IS NOT NULL;
END;
-- Older installations: allow the 'refunded' status used when a plan is cancelled within 24 hours.
DECLARE @statusCheck SYSNAME=(SELECT TOP(1) name FROM sys.check_constraints WHERE parent_object_id=OBJECT_ID('dbo.WorkspaceSubscriptionPayments')
    AND definition LIKE '%awaiting_confirmation%' AND definition NOT LIKE '%refunded%');
IF @statusCheck IS NOT NULL
BEGIN
    DECLARE @dropStatusCheck NVARCHAR(400)=N'ALTER TABLE dbo.WorkspaceSubscriptionPayments DROP CONSTRAINT '+QUOTENAME(@statusCheck);
    EXEC(@dropStatusCheck);
    EXEC(N'ALTER TABLE dbo.WorkspaceSubscriptionPayments ADD CONSTRAINT CK_WorkspaceSubscriptionPayments_Status CHECK(Status IN (''created'',''initiating'',''awaiting_confirmation'',''confirming'',''demo_confirmed'',''sandbox_confirmed'',''rejected'',''uncertain'',''refunded''))');
END;
IF OBJECT_ID('dbo.WorkspaceSubscriptionUsage','U') IS NULL
BEGIN
    CREATE TABLE dbo.WorkspaceSubscriptionUsage (
        UserId INT NOT NULL REFERENCES dbo.Users(UserId),
        Role VARCHAR(16) NOT NULL CHECK(Role IN ('employer','expert')),
        Feature VARCHAR(32) NOT NULL CHECK(Feature IN ('candidate_analysis','session_published')),
        OperationId NVARCHAR(100) NOT NULL,
        CompletedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_WorkspaceSubscriptionUsage PRIMARY KEY(UserId,Role,Feature,OperationId)
    );
    CREATE INDEX IX_WorkspaceSubscriptionUsage_Period ON dbo.WorkspaceSubscriptionUsage(UserId,Role,Feature,CompletedAt);
END;
COMMIT TRANSACTION;
