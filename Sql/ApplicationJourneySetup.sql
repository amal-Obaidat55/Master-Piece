USE SpeakUpAI;
GO

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF COL_LENGTH('dbo.JobApplications', 'SubmittedJobTitle') IS NULL
    ALTER TABLE dbo.JobApplications ADD SubmittedJobTitle NVARCHAR(200) NULL,
        SubmittedCompanyName NVARCHAR(200) NULL, SubmittedJobDescription NVARCHAR(MAX) NULL,
        SubmittedJobRequirements NVARCHAR(MAX) NULL, SubmittedResumeName NVARCHAR(260) NULL;

IF COL_LENGTH('dbo.JobApplications', 'CandidateFollowUpOn') IS NULL
    ALTER TABLE dbo.JobApplications ADD CandidateFollowUpOn DATE NULL, CandidateNotes NVARCHAR(2000) NULL,
        CandidateFollowUpNotified BIT NOT NULL CONSTRAINT DF_JobApplications_CandidateFollowUpNotified DEFAULT 0;

IF COL_LENGTH('dbo.JobApplications', 'CandidatePostingUrl') IS NULL
    ALTER TABLE dbo.JobApplications ADD CandidatePostingUrl NVARCHAR(1000) NULL, CandidateCompanyResearch NVARCHAR(MAX) NULL;

IF COL_LENGTH('dbo.InterviewSessions', 'PracticeApplicationId') IS NULL
    ALTER TABLE dbo.InterviewSessions ADD PracticeApplicationId INT NULL;

COMMIT;
GO
