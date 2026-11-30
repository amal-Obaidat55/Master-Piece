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
IF COL_LENGTH('dbo.ExpertProfiles', 'SessionMinutes') IS NULL
    ALTER TABLE dbo.ExpertProfiles ADD SessionMinutes INT NULL;
GO
