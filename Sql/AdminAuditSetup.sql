-- Additive, repeatable migration. Existing accounts and payments are untouched.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID('dbo.AdminAuditEvents','U') IS NULL
BEGIN
    CREATE TABLE dbo.AdminAuditEvents (
        EventId BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_AdminAuditEvents PRIMARY KEY,
        OccurredAt DATETIME2 NOT NULL CONSTRAINT DF_AdminAuditEvents_OccurredAt DEFAULT SYSUTCDATETIME(),
        ActorUserId INT NULL,
        ActorRole VARCHAR(24) NOT NULL,
        Action VARCHAR(64) NOT NULL,
        TargetType VARCHAR(48) NOT NULL,
        TargetId NVARCHAR(100) NOT NULL,
        Outcome VARCHAR(16) NOT NULL,
        Summary NVARCHAR(240) NOT NULL,
        EventKey NVARCHAR(180) NULL,
        CONSTRAINT CK_AdminAuditEvents_Outcome CHECK(Outcome IN ('success','failed'))
    );
    CREATE INDEX IX_AdminAuditEvents_OccurredAt ON dbo.AdminAuditEvents(OccurredAt DESC,EventId DESC);
    CREATE UNIQUE INDEX UX_AdminAuditEvents_EventKey ON dbo.AdminAuditEvents(EventKey) WHERE EventKey IS NOT NULL;
END;
EXEC(N'CREATE OR ALTER TRIGGER dbo.AdminAuditEvents_Immutable ON dbo.AdminAuditEvents
INSTEAD OF UPDATE, DELETE AS
BEGIN
    THROW 50001, ''Audit events are append-only.'', 1;
END');
COMMIT TRANSACTION;
