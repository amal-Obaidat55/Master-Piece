USE SpeakUpAI;
GO

IF COL_LENGTH('dbo.InterviewOptions', 'Description') IS NULL
    ALTER TABLE dbo.InterviewOptions ADD Description NVARCHAR(500) NULL;
IF COL_LENGTH('dbo.InterviewOptions', 'Direction') IS NULL
    ALTER TABLE dbo.InterviewOptions ADD Direction VARCHAR(3) NULL;
IF COL_LENGTH('dbo.InterviewQuestions', 'CandidateHint') IS NULL
    ALTER TABLE dbo.InterviewQuestions ADD CandidateHint NVARCHAR(300) NULL, Seniority VARCHAR(100) NULL,
        LanguageCode VARCHAR(20) NULL, TimeLimitSeconds INT NULL, Tags NVARCHAR(300) NULL, ReviewerNotes NVARCHAR(MAX) NULL;
IF COL_LENGTH('dbo.Resumes', 'ReviewStatus') IS NULL
    ALTER TABLE dbo.Resumes ADD ReviewStatus VARCHAR(12) NOT NULL DEFAULT 'Pending'
        CHECK (ReviewStatus IN ('Pending','Reviewed','Flagged'));
IF COL_LENGTH('dbo.Jobs', 'ReviewStatus') IS NULL
    ALTER TABLE dbo.Jobs ADD ReviewStatus VARCHAR(12) NOT NULL DEFAULT 'Pending'
        CHECK (ReviewStatus IN ('Pending','Reviewed','Flagged'));
IF COL_LENGTH('dbo.ContentBlocks', 'SortOrder') IS NULL
    ALTER TABLE dbo.ContentBlocks ADD SortOrder INT NOT NULL DEFAULT 0,
        LinkUrl NVARCHAR(1000) NULL, DisplayType VARCHAR(20) NULL;
GO

IF OBJECT_ID('dbo.AdminEmailBatches', 'U') IS NULL
    CREATE TABLE dbo.AdminEmailBatches (
        BatchId INT IDENTITY PRIMARY KEY, Subject NVARCHAR(160) NOT NULL,
        MessageBody NVARCHAR(MAX) NOT NULL, CreatedBy INT NOT NULL,
        CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
    );
IF OBJECT_ID('dbo.AdminEmailDeliveries', 'U') IS NULL
    CREATE TABLE dbo.AdminEmailDeliveries (
        DeliveryId INT IDENTITY PRIMARY KEY, BatchId INT NOT NULL REFERENCES dbo.AdminEmailBatches(BatchId),
        UserId INT NOT NULL, Recipient NVARCHAR(254) NOT NULL,
        Outcome VARCHAR(16) NOT NULL CHECK (Outcome IN ('sending','accepted','failed','unconfirmed')),
        AttemptCount INT NOT NULL DEFAULT 1, LastAttemptAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
        Detail VARCHAR(32) NULL
    );
GO

IF NOT EXISTS (SELECT 1 FROM dbo.InterviewOptions WHERE OptionType = 'level')
    INSERT dbo.InterviewOptions (OptionType, OptionValue, DisplayLabel, SortOrder)
    VALUES ('level','beginner','Beginner',1), ('level','intermediate','Intermediate',2), ('level','advanced','Advanced',3);
IF NOT EXISTS (SELECT 1 FROM dbo.InterviewOptions WHERE OptionType = 'language')
    INSERT dbo.InterviewOptions (OptionType, OptionValue, DisplayLabel, SortOrder, Direction)
    VALUES ('language','en','English',1,'ltr'), ('language','ar','Arabic',2,'rtl');
GO

IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID('dbo.InterviewQuestions') AND name='QuestionText' AND system_type_id=167)
    ALTER TABLE dbo.InterviewQuestions ALTER COLUMN QuestionText NVARCHAR(MAX) NOT NULL;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID('dbo.InterviewQuestions') AND name='InterviewType' AND system_type_id=167 AND max_length BETWEEN 1 AND 99 AND is_nullable=1)
    ALTER TABLE dbo.InterviewQuestions ALTER COLUMN InterviewType VARCHAR(100) NULL;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID('dbo.ContentBlocks') AND name='Body' AND system_type_id=167)
BEGIN
    ALTER TABLE dbo.ContentBlocks ALTER COLUMN Title NVARCHAR(200) NOT NULL;
    ALTER TABLE dbo.ContentBlocks ALTER COLUMN Body NVARCHAR(MAX) NOT NULL;
END;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID('dbo.Notifications') AND name='Message' AND system_type_id=167)
    ALTER TABLE dbo.Notifications ALTER COLUMN Message NVARCHAR(MAX) NOT NULL;
GO

IF NOT EXISTS (SELECT 1 FROM dbo.ContentBlocks WHERE AudienceRole='admin' AND ContentKey='seed:landing-faq')
BEGIN
    SET XACT_ABORT ON;
    BEGIN TRANSACTION;
    INSERT dbo.ContentBlocks (AudienceRole,ContentKey,Title,Body,IsPublished,SortOrder) VALUES
    ('admin','faq:default-1',N'Do I need a camera?',N'You need a microphone to answer out loud. A camera is optional and you can turn it off in the interview room.',1,1),
    ('admin','faq:default-2',N'How is my interview scored?',N'After the last question, the AI reviews each answer and gives a score per skill, an overall score, and written feedback you can act on.',1,2),
    ('admin','faq:default-3',N'What do I do with the CV analyzer?',N'Upload your CV and paste the job description. You will see how well they match, which keywords are missing, and an optimized version you can download.',1,3),
    ('admin','faq:default-4',N'Can I practice the same interview again?',N'Yes. Open any past report and schedule a new interview from it. Your dashboard keeps every score so you can compare attempts.',1,4),
    ('admin','faq:default-5',N'Who can see my answers and CV?',N'Your sessions are tied to your account. You can review or delete your data any time from your profile.',1,5);
    INSERT dbo.ContentBlocks (AudienceRole,ContentKey,Title,Body)
    VALUES ('admin','seed:landing-faq','Landing FAQ','Imported');
    COMMIT;
END;
GO
