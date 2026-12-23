using System.Text.Json;
using Microsoft.Data.SqlClient;
using SpeakUp.Ai;

namespace SpeakUp.Models;

public partial class JobSeekerStore(Database database)
{
    private const string InterviewQuery = """
        SELECT i.InterviewId,i.Title,i.InterviewType,i.Status,i.OverallScore,i.CreatedAt,i.ScheduledAt,
            i.CompletedAt,i.StartedAt,i.DurationMinutes,i.PracticeSeconds,CAST(IIF(r.ReportId IS NULL,0,1) AS bit)
        FROM dbo.InterviewSessions i LEFT JOIN dbo.InterviewReports r ON r.InterviewId=i.InterviewId
        WHERE i.CandidateUserId=@user
        """;

    public List<PracticeRow> Interviews(int user) =>
        Read(InterviewQuery + " ORDER BY i.CreatedAt DESC,i.InterviewId DESC", Interview, ("@user", user));

    public List<PracticeRow> ApplicationPractice(int user, int application) => Read(
        InterviewQuery + " AND i.PracticeApplicationId=@application ORDER BY i.CreatedAt DESC,i.InterviewId DESC",
        Interview, ("@user", user), ("@application", application));

    public string? PracticeLanguage(int user, int interview) => Read("""
        SELECT PracticeLanguage FROM dbo.InterviewSessions WHERE CandidateUserId=@user AND InterviewId=@id
        """, r => Text(r, 0), ("@user", user), ("@id", interview)).SingleOrDefault();

    public string[] RecentPracticeQuestions(int user, PracticeSetup setup) => Read("""
        SELECT TOP (100) a.QuestionText
        FROM dbo.InterviewAnswers a
        JOIN dbo.InterviewSessions i ON i.InterviewId=a.InterviewId
        WHERE i.CandidateUserId=@user AND i.Status IN ('completed','in_progress')
            AND i.InterviewType=@type AND ISNULL(i.PracticeLanguage,'')=ISNULL(@language,'')
            AND ISNULL(i.PracticeResumeId,0)=ISNULL(@resume,0)
            AND LOWER(LTRIM(RTRIM(i.Title)))=LOWER(LTRIM(RTRIM(@title)))
        ORDER BY i.StartedAt DESC,i.InterviewId DESC,a.AnswerId DESC
        """, r => r.GetString(0), ("@user", user), ("@type", setup.TypeId),
        ("@language", setup.LanguageId), ("@resume", setup.CvId), ("@title", setup.JobTitle)).ToArray();

    public string[] PriorTrainingTopics(int user, int interview) => Read("""
        SELECT TOP (20) CONCAT(t.Title,N': ',t.Description)
        FROM dbo.TrainingPlanItems t
        JOIN dbo.InterviewSessions source ON source.InterviewId=t.SourceInterviewId AND source.CandidateUserId=t.UserId
        JOIN dbo.InterviewSessions activeSession ON activeSession.InterviewId=@interview AND activeSession.CandidateUserId=@user
        WHERE t.UserId=@user AND source.Status='completed' AND source.PracticeApplicationId IS NULL
            AND source.CompletedAt<activeSession.StartedAt
        ORDER BY source.CompletedAt DESC,t.PlanItemId DESC
        """, r => r.GetString(0), ("@user", user), ("@interview", interview)).ToArray();

    public List<PracticeComparisonSession> RecentPracticeReports(int user) => Read("""
        SELECT TOP (50) i.InterviewId,i.Title,i.InterviewType,i.PracticeLanguage,
            COALESCE(i.CompletedAt,i.StartedAt,i.CreatedAt),i.RealInterviewDate,i.PracticeLevel,i.PracticeDifficulty
        FROM dbo.InterviewSessions i
        WHERE i.CandidateUserId=@user AND i.Status='completed' AND i.ApplicationId IS NULL
            AND EXISTS (SELECT 1 FROM dbo.InterviewReports r WHERE r.InterviewId=i.InterviewId)
        ORDER BY COALESCE(i.CompletedAt,i.StartedAt,i.CreatedAt) DESC,i.InterviewId DESC
        """, r => new PracticeComparisonSession(r.GetInt32(0), r.GetString(1), r.GetString(2), Text(r, 3), r.GetDateTime(4), Date(r, 5), Text(r, 6), Text(r, 7)),
        ("@user", user));

    public PracticeRoom? Room(int user, int id)
    {
        var interview = Read(InterviewQuery + " AND i.InterviewId=@id", Interview, ("@user", user), ("@id", id)).SingleOrDefault();
        if (interview is null) return null;
        var saved = Read("""
            SELECT PracticeLanguage,PracticeLevel,PracticeDifficulty,PracticeFocus,PracticeDescription,PracticeResumeId,
                ReminderMinutes, (SELECT COUNT(*) FROM dbo.InterviewAnswers a WHERE a.InterviewId=i.InterviewId), PracticePosition,
                PracticeReviewPending,PracticeQuestionModel,RealInterviewDate,PracticeQuestionCount,EmployerContextJson,PracticeApplicationId
            FROM dbo.InterviewSessions i WHERE InterviewId=@id AND CandidateUserId=@user
            """, r => (Settings: new PracticeSetup
        {
            JobTitle = interview.Title, TypeId = interview.Type, DurationMin = interview.Duration ?? 15,
            LanguageId = Text(r, 0), LevelId = Text(r, 1), DifficultyId = Text(r, 2), Focus = Text(r, 3),
            JobDescription = Text(r, 4), CvId = Number(r, 5), ReminderMin = r.GetInt32(6),
            QuestionCount = r.GetInt32(7) is > 0 and var count ? count : Number(r, 12) ?? 8,
            RealInterviewDate = Date(r, 11),
            ApplicationId = Number(r, 14),
            CompanyName = ResearchSettings(Text(r, 13))?.CompanyName,
            CompanyWebsite = ResearchSettings(Text(r, 13))?.CompanyWebsite,
            JobPostingUrl = ResearchSettings(Text(r, 13))?.JobPostingUrl,
            EmployerResearch = ResearchSettings(Text(r, 13))?.EmployerResearch
        }, Position: r.GetInt32(8), Pending: r.GetBoolean(9), QuestionModel: Text(r, 10)), ("@user", user), ("@id", id)).SingleOrDefault();
        if (saved.Settings is null) return null;
        var questions = Read("""
            SELECT a.AnswerId,a.QuestionId,a.QuestionText,a.PracticeHint,COALESCE(a.PracticeLimit,120),
                a.AnswerText,CAST(CASE WHEN a.Recording IS NULL THEN 0 ELSE 1 END AS bit),a.PracticeAdapted,a.Transcript,a.PracticeResumeAnchor
            FROM dbo.InterviewAnswers a JOIN dbo.InterviewSessions i ON i.InterviewId=a.InterviewId
            WHERE a.InterviewId=@id AND i.CandidateUserId=@user ORDER BY a.AnswerId
            """, r => new PracticeQuestion(r.GetInt32(0), Number(r, 1), r.GetString(2), Text(r, 3), r.GetInt32(4), Text(r, 5),
                r.GetBoolean(6), r.GetBoolean(7), Text(r, 8), Text(r, 9)),
            ("@user", user), ("@id", id));
        if (interview.Status == "in_progress" && !saved.Pending)
            for (var index = saved.Position; index < questions.Count; index++)
            {
                var question = questions[index];
                var anchor = question.ResumeAnchor ?? CvEvidence.NamedTechnology(question.Text);
                if (question.SavedText is not null || question.SavedTranscript is not null || question.HasRecording ||
                    !InterviewQuestionLogic.ToolOnly(anchor) || InterviewQuestionLogic.Coherent(question.Text, anchor)) continue;
                var replacement = InterviewQuestionLogic.ToolQuestion(anchor!, index, saved.Settings);
                var changed = Write("""
                    UPDATE a SET QuestionText=@text,QuestionId=NULL,PracticeHint=NULL,PracticeAdapted=1,PracticeResumeAnchor=@anchor
                    FROM dbo.InterviewAnswers a JOIN dbo.InterviewSessions i ON i.InterviewId=a.InterviewId
                    WHERE a.AnswerId=@answer AND a.InterviewId=@interview AND i.CandidateUserId=@user AND i.Status='in_progress'
                        AND i.PracticeReviewPending=0 AND i.PracticePosition<=@position
                        AND a.AnswerText IS NULL AND a.Transcript IS NULL AND a.Recording IS NULL
                    """, ("@text", replacement), ("@anchor", anchor), ("@answer", question.Id), ("@interview", id), ("@user", user), ("@position", index));
                if (changed == 1) questions[index] = question with { Text = replacement, BankId = null, Hint = null, ResumeAnchor = anchor, Adapted = true };
            }
        return new PracticeRoom(interview, saved.Settings, questions, saved.Position, saved.Pending, saved.QuestionModel);
    }

    public int? Start(int user, PracticeSetup setup, IEnumerable<PracticeQuestion> questions, int daily, string? questionModel)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        using var insert = Command(connection, transaction, """
            DECLARE @owner INT=(SELECT UserId FROM dbo.Users WITH (UPDLOCK) WHERE UserId=@user AND IsActive=1 AND Role='job_seeker');
            INSERT dbo.InterviewSessions (CandidateUserId,Title,InterviewType,Status,ScheduledAt,DurationMinutes,StartedAt,
                PracticeLanguage,PracticeLevel,PracticeDifficulty,PracticeFocus,PracticeDescription,PracticeResumeId,ReminderMinutes,PracticeQuestionModel,RealInterviewDate,PracticeCvReviewed,PracticeQuestionCount,EmployerContextJson,PracticeApplicationId)
            OUTPUT inserted.InterviewId
            SELECT @owner,@title,@type,CASE WHEN @when IS NULL THEN 'in_progress' ELSE 'scheduled' END,@when,@duration,
                CASE WHEN @when IS NULL THEN SYSUTCDATETIME() END,@language,@level,@difficulty,@focus,@description,@resume,@reminder,@model,@deadline,1,@questionCount,@employerContext,@application
            WHERE @owner IS NOT NULL AND EXISTS (SELECT 1 FROM dbo.CVAnalyses WHERE CandidateUserId=@owner AND ResumeId=@resume AND Status='completed')
              AND (@application IS NULL OR EXISTS (SELECT 1 FROM dbo.JobApplications WHERE ApplicationId=@application AND CandidateUserId=@owner))
              AND (SELECT COUNT(*) FROM dbo.InterviewSessions WHERE CandidateUserId=@owner AND Status<>'cancelled'
                  AND CONVERT(date,COALESCE(ScheduledAt,StartedAt,CreatedAt))=CONVERT(date,COALESCE(@when,SYSUTCDATETIME()))) < @daily
            """, ("@user", user), ("@title", setup.JobTitle.Trim()), ("@type", setup.TypeId), ("@when", setup.ScheduledUtc?.UtcDateTime),
            ("@duration", setup.DurationMin), ("@language", setup.LanguageId), ("@level", setup.LevelId), ("@difficulty", setup.DifficultyId),
            ("@questionCount", Math.Clamp(setup.QuestionCount, 1, 40)),
            ("@employerContext", JsonSerializer.Serialize(new { setup.CompanyName, setup.CompanyWebsite, setup.JobPostingUrl, setup.EmployerResearch })),
            ("@focus", setup.Focus), ("@description", setup.JobDescription), ("@resume", setup.CvId),
            ("@reminder", setup.ReminderMin), ("@daily", daily), ("@model", questionModel), ("@deadline", setup.RealInterviewDate?.Date), ("@application", setup.ApplicationId));
        if (insert.ExecuteScalar() is not int id) return null;
        InsertQuestions(connection, transaction, id, questions);
        transaction.Commit();
        return id;
    }

    public bool RephrasePendingQuestion(int user, int interview, int position, PracticeQuestion original, PracticeQuestion revised) => Write("""
        UPDATE a SET QuestionText=@text,PracticeHint=@hint,QuestionId=NULL,PracticeResumeAnchor=@anchor,PracticeAdapted=1
        FROM dbo.InterviewAnswers a JOIN dbo.InterviewSessions i ON i.InterviewId=a.InterviewId
        WHERE i.CandidateUserId=@user AND i.InterviewId=@interview AND i.Status='in_progress'
            AND i.PracticeReviewPending=0 AND i.PracticePosition=@position AND a.AnswerId=@answer
            AND a.QuestionText=@original AND a.AnswerText IS NULL AND a.Transcript IS NULL AND a.Recording IS NULL
        """, ("@user", user), ("@interview", interview), ("@position", position), ("@answer", original.Id),
        ("@original", original.Text), ("@text", revised.Text), ("@hint", revised.Hint), ("@anchor", revised.ResumeAnchor)) == 1;

    private static PracticeSetup? ResearchSettings(string? json)
    {
        try { return json is null ? null : JsonSerializer.Deserialize<PracticeSetup>(json); }
        catch (JsonException) { return null; }
    }

    public void EnsureQuestions(int user, int id, IReadOnlyList<PracticeQuestion> questions, string? questionModel)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        using var lockRoom = Command(connection, transaction, """
            SELECT i.InterviewId FROM dbo.InterviewSessions i WITH (UPDLOCK) WHERE i.InterviewId=@id
              AND i.CandidateUserId=@user AND i.Status IN ('scheduled','in_progress')
              AND NOT EXISTS (SELECT 1 FROM dbo.InterviewAnswers WHERE InterviewId=i.InterviewId)
            """, ("@id", id), ("@user", user));
        if (lockRoom.ExecuteScalar() is int)
        {
            InsertQuestions(connection, transaction, id, questions);
            using var update = Command(connection, transaction, """
                UPDATE dbo.InterviewSessions SET PracticeQuestionModel=@model WHERE InterviewId=@id
                """, ("@id", id), ("@model", questionModel));
            update.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    private static void InsertQuestions(SqlConnection connection, SqlTransaction transaction, int id,
        IEnumerable<PracticeQuestion> questions)
    {
        foreach (var question in questions)
        {
            using var add = Command(connection, transaction, """
                INSERT dbo.InterviewAnswers (InterviewId,QuestionId,QuestionText,PracticeHint,PracticeLimit,PracticeResumeAnchor)
                VALUES (@id,(SELECT QuestionId FROM dbo.InterviewQuestions WHERE QuestionId=@bank),@text,@hint,@limit,@anchor)
                """, ("@id", id), ("@bank", question.BankId), ("@text", question.Text), ("@hint", question.Hint),
                ("@limit", question.Limit), ("@anchor", question.ResumeAnchor));
            add.ExecuteNonQuery();
        }
    }

    public bool SaveProgress(int user, PracticeRoom room, IReadOnlyList<PracticeAnswer> answers, int seconds, bool draft, int position)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        var id = room.Interview.Id;
        using var claim = Command(connection, transaction, """
            UPDATE dbo.InterviewSessions SET Status='in_progress',PracticeReviewPending=@pending,
                StartedAt=COALESCE(StartedAt,DATEADD(second,-@seconds,SYSUTCDATETIME())),
                PracticeSeconds=@seconds,PracticePosition=@position
            WHERE CandidateUserId=@user AND InterviewId=@id AND Status IN ('scheduled','in_progress')
                AND PracticeReviewPending=0 AND (ScheduledAt IS NULL OR ScheduledAt<=SYSUTCDATETIME())
            """, ("@user", user), ("@id", id), ("@seconds", seconds), ("@pending", !draft), ("@position", position));
        if (claim.ExecuteNonQuery() != 1) return false;

        for (var index = 0; index < answers.Count; index++)
            SaveAnswer(connection, transaction, id, room.Questions[index].Id, answers[index]);
        transaction.Commit();
        return true;
    }

    public bool AdvancePractice(int user, PracticeRoom room, int index, PracticeAnswer answer, PracticeQuestion? followUp, int seconds)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        var id = room.Interview.Id;
        using var claim = Command(connection, transaction, """
            UPDATE dbo.InterviewSessions SET Status='in_progress', PracticePosition=@position + 1,
                StartedAt=COALESCE(StartedAt,DATEADD(second,-@seconds,SYSUTCDATETIME())),
                PracticeSeconds=CASE WHEN ISNULL(PracticeSeconds,0)>@seconds THEN PracticeSeconds ELSE @seconds END
            WHERE CandidateUserId=@user AND InterviewId=@id AND Status IN ('scheduled','in_progress')
            AND PracticeReviewPending=0 AND PracticePosition=@position AND (ScheduledAt IS NULL OR ScheduledAt<=SYSUTCDATETIME());
            """, ("@user", user), ("@id", id), ("@position", index), ("@seconds", seconds));
        if (claim.ExecuteNonQuery() != 1) return false;
        SaveAnswer(connection, transaction, id, room.Questions[index].Id, answer);
        using var rewrite = Command(connection, transaction, """
            UPDATE dbo.InterviewAnswers SET PracticeAdapted=1,
                QuestionText=COALESCE(@text,QuestionText),
                PracticeHint=CASE WHEN @text IS NULL THEN PracticeHint ELSE @hint END,
                PracticeResumeAnchor=CASE WHEN @text IS NULL THEN PracticeResumeAnchor ELSE @anchor END,
                QuestionId=CASE WHEN @text IS NULL THEN QuestionId END
            WHERE InterviewId=@id AND AnswerId=@next AND PracticeAdapted=0 AND AnsweredAt IS NULL;
            """, ("@id", id), ("@next", room.Questions[index + 1].Id), ("@text", followUp?.Text), ("@hint", followUp?.Hint),
            ("@anchor", followUp?.ResumeAnchor));
        rewrite.ExecuteNonQuery();
        transaction.Commit();
        return true;
    }

    private static void SaveAnswer(SqlConnection connection, SqlTransaction transaction, int id, int answerId, PracticeAnswer answer)
    {
        if (!answer.Clear && answer.Text is null && answer.Audio is null && !answer.KeepRecording) return;
        var provided = answer.Text is not null || answer.Audio is not null || answer.KeepRecording;
        using var save = Command(connection, transaction, """
            UPDATE dbo.InterviewAnswers SET AnswerText=CASE WHEN @keep=1 THEN AnswerText ELSE @text END,
                Recording=CASE WHEN @keep=1 THEN Recording ELSE CONVERT(varbinary(max),@audio) END,
                RecordingType=CASE WHEN @keep=1 THEN RecordingType ELSE @type END,
                AnsweredAt=CASE WHEN @provided=1 THEN SYSUTCDATETIME() END,
                Score=NULL,Feedback=NULL,Transcript=@transcript,AiEvidence=NULL,
                PracticeDeliveryJson=CASE WHEN @keep=1 THEN PracticeDeliveryJson ELSE @delivery END,
                StarSituation=NULL,StarTask=NULL,StarAction=NULL,StarResult=NULL
            WHERE InterviewId=@id AND AnswerId=@answer;
            """, ("@id", id), ("@answer", answerId), ("@text", answer.Text), ("@audio", answer.Audio),
            ("@type", answer.AudioType), ("@provided", provided), ("@transcript", answer.Transcript), ("@keep", answer.KeepRecording),
            ("@delivery", answer.Delivery is null ? null : JsonSerializer.Serialize(answer.Delivery, JsonSerializerOptions.Web)));
        save.ExecuteNonQuery();
    }

    public List<PracticeAnswer> AnswersForReview(int user, int id) => Read("""
            SELECT a.AnswerText,a.Recording,a.RecordingType,a.Transcript,a.PracticeDeliveryJson
        FROM dbo.InterviewAnswers a JOIN dbo.InterviewSessions i ON i.InterviewId=a.InterviewId
        WHERE i.InterviewId=@id AND i.CandidateUserId=@user AND i.Status='in_progress' AND i.PracticeReviewPending=1
        ORDER BY a.AnswerId
        """, r => new PracticeAnswer(Text(r, 0), r.IsDBNull(1) ? null : (byte[])r[1], Text(r, 2),
            Transcript: Text(r, 3), Delivery: AnswerDelivery.Read(Text(r, 4))),
        ("@user", user), ("@id", id));

    public bool CompleteReview(int user, PracticeRoom room, InterviewReview review)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        var id = room.Interview.Id;
        using var ownerLock = Command(connection, transaction,
            "SELECT UserId FROM dbo.JobSeekerProfiles WITH (UPDLOCK) WHERE UserId=@user", ("@user", user));
        if (ownerLock.ExecuteScalar() is null) return false;
        var previousJourney = ReadJourney(connection, transaction, user);
        var average = review.RubricScore ?? review.Answers.Select(answer => answer.Score).Average();
        using var claim = Command(connection, transaction, """
            UPDATE dbo.InterviewSessions SET Status='completed',PracticeReviewPending=0,
                CompletedAt=SYSUTCDATETIME(),OverallScore=@score
            WHERE CandidateUserId=@user AND InterviewId=@id AND Status='in_progress' AND PracticeReviewPending=1
            """, ("@user", user), ("@id", id), ("@score", average));
        if (claim.ExecuteNonQuery() != 1) return false;

        for (var index = 0; index < review.Answers.Count; index++)
        {
            var answer = review.Answers[index];
            using var save = Command(connection, transaction, """
                UPDATE dbo.InterviewAnswers SET Transcript=@transcript,Score=@score,Feedback=@feedback,AiEvidence=@evidence,
                    StarSituation=@situation,StarTask=@task,StarAction=@action,StarResult=@result
                WHERE InterviewId=@id AND AnswerId=@answer
                """, ("@id", id), ("@answer", room.Questions[index].Id), ("@transcript", answer.Transcript),
                ("@score", answer.Score), ("@feedback", answer.Feedback), ("@evidence", answer.Evidence),
                ("@situation", answer.Situation), ("@task", answer.Task), ("@action", answer.Action), ("@result", answer.Result));
            save.ExecuteNonQuery();
        }
        foreach (var criterion in review.Criteria)
        {
            using var save = Command(connection, transaction, """
                INSERT dbo.InterviewScoreBreakdown (InterviewId,Criterion,Score) VALUES (@id,@name,@score)
                """, ("@id", id), ("@name", criterion.Name), ("@score", criterion.Score));
            save.ExecuteNonQuery();
        }
        var training = review.Training.Count == 0 && average >= 50 ? DevelopmentTraining.For(room) : review.Training;
        for (var index = 0; index < training.Count; index++)
        {
            var exercise = training[index];
            using var save = Command(connection, transaction, """
                INSERT dbo.TrainingPlanItems (UserId,SourceInterviewId,Title,Description,Category,DueDate,VideoTopic)
                VALUES (@user,@id,@title,@description,@category,@date,@video)
                """, ("@user", user), ("@id", id), ("@title", exercise.Title), ("@description", TrainingDescription(exercise, room.Settings.LanguageId)), ("@category", exercise.Category),
                ("@date", TrainingSchedule.DueDate(room.Settings.RealInterviewDate, index, training.Count, exercise.DaysUntilDue)),
                ("@video", TrainingSchedule.VideoTopic(exercise, room.Settings.TypeId)));
            save.ExecuteNonQuery();
        }
        using var report = Command(connection, transaction, """
            INSERT dbo.InterviewReports (InterviewId,Summary,StrengthsJson,ImprovementsJson,RecommendationsJson,AiModel,PracticeCommunicationJson)
            VALUES (@id,@summary,@strengths,@improvements,@next,@model,@communication);
            INSERT dbo.Notifications (UserId,Title,Message,TargetUrl)
            SELECT @user,'Practice report ready',@title,CONCAT('/JobSeeker/Report?interview=',@id)
            WHERE NOT EXISTS (SELECT 1 FROM dbo.UserSettings WHERE UserId=@user AND PracticeReports=0);
            """, ("@user", user), ("@id", id), ("@title", room.Interview.Title), ("@summary", review.Summary),
            ("@strengths", JsonSerializer.Serialize(review.Strengths)), ("@improvements", JsonSerializer.Serialize(review.Improvements)),
            ("@next", JsonSerializer.Serialize(review.NextSteps)), ("@model", review.AiModel),
            ("@communication", JsonSerializer.Serialize(review.Communication, JsonSerializerOptions.Web)));
        report.ExecuteNonQuery();
        NotifyJourneyProgress(connection, transaction, user, previousJourney);
        transaction.Commit();
        return true;
    }

    private static string TrainingDescription(TrainingExercise exercise, string? language)
    {
        if (exercise.SourceQuestion <= 0) return exercise.Description;
        var arabic = SpeakUp.Localization.UiLanguage.IsArabic(language);
        return exercise.Description + (arabic ? $"\nمرتبط بإجابة السؤال {exercise.SourceQuestion}." : $"\nBased on answer {exercise.SourceQuestion}.") +
            (exercise.Evidence is { Length: > 0 } evidence ? (arabic ? "\nمن إجابتك: " : "\nFrom your answer: ") + evidence : "") +
            (exercise.SuccessCriteria is { Length: > 0 } success ? (arabic ? "\nمعيار النجاح: " : "\nSuccess criterion: ") + success : "");
    }

    public void EnsureDevelopmentPlan(int user, int interview)
    {
        var room = Room(user, interview);
        if (room?.Interview.Status != "completed" || room.Interview.Score is not (>= 50)) return;
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        using var owner = Command(connection, transaction, "SELECT UserId FROM dbo.JobSeekerProfiles WITH (UPDLOCK) WHERE UserId=@user", ("@user", user));
        if (owner.ExecuteScalar() is null) return;
        using var existing = Command(connection, transaction, "SELECT COUNT(*) FROM dbo.TrainingPlanItems WHERE UserId=@user AND SourceInterviewId=@interview", ("@user", user), ("@interview", interview));
        if ((int)existing.ExecuteScalar()! > 0) return;
        var exercises = DevelopmentTraining.For(room);
        for (var index = 0; index < exercises.Length; index++)
        {
            var exercise = exercises[index];
            using var save = Command(connection, transaction, """
                INSERT dbo.TrainingPlanItems (UserId,SourceInterviewId,Title,Description,Category,DueDate,VideoTopic)
                SELECT @user,@id,@title,@description,@category,@date,@topic
                WHERE EXISTS (SELECT 1 FROM dbo.InterviewSessions WHERE InterviewId=@id AND CandidateUserId=@user AND Status='completed' AND OverallScore>=50)
                """, ("@user", user), ("@id", interview), ("@title", exercise.Title), ("@description", exercise.Description),
                ("@category", exercise.Category), ("@date", TrainingSchedule.DueDate(room.Settings.RealInterviewDate, index, exercises.Length, 1)),
                ("@topic", TrainingSchedule.VideoTopic(exercise, room.Settings.TypeId)));
            save.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    public bool Cancel(int user, int id) => Write("""
        UPDATE dbo.InterviewSessions SET Status='cancelled'
        WHERE CandidateUserId=@user AND InterviewId=@id AND Status IN ('scheduled','in_progress')
        """, ("@user", user), ("@id", id)) == 1;

    public bool DeletePractice(int user, int id) => Scalar("""
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;
        IF EXISTS (SELECT 1 FROM dbo.InterviewSessions WITH (UPDLOCK) WHERE CandidateUserId=@user AND InterviewId=@id)
        BEGIN
            UPDATE dbo.TrainingPlanItems SET SourceInterviewId=NULL WHERE SourceInterviewId=@id;
            DELETE dbo.InterviewSessions WHERE CandidateUserId=@user AND InterviewId=@id;
            DELETE dbo.Notifications WHERE UserId=@user AND TargetUrl IN
                (CONCAT('/JobSeeker/Report?interview=',@id), CONCAT('/JobSeeker/InterviewRoom?interview=',@id),
                 CONCAT('/Job%20seeker/report.html?interview=',@id), CONCAT('/Job%20seeker/interview-room.html?interview=',@id));
            COMMIT;
            SELECT 1;
            RETURN;
        END;
        COMMIT;
        SELECT 0;
        """, ("@user", user), ("@id", id)) > 0;

    public bool Reschedule(int user, int id, DateTime when, int daily) => Write("""
        UPDATE i SET ScheduledAt=@when,RemindedAt=NULL FROM dbo.InterviewSessions i
        WHERE CandidateUserId=@user AND InterviewId=@id AND Status='scheduled'
            AND (SELECT COUNT(*) FROM dbo.InterviewSessions WITH (UPDLOCK,HOLDLOCK)
                WHERE CandidateUserId=@user AND InterviewId<>@id AND Status<>'cancelled'
                AND CONVERT(date,COALESCE(ScheduledAt,StartedAt,CreatedAt))=CONVERT(date,@when))<@daily
        """, ("@user", user), ("@id", id), ("@when", when), ("@daily", daily)) == 1;

    public SeekerFile? Recording(int id, int? user) => Read("""
        SELECT a.Recording,a.RecordingType FROM dbo.InterviewAnswers a JOIN dbo.InterviewSessions i ON i.InterviewId=a.InterviewId
        WHERE a.AnswerId=@id AND a.Recording IS NOT NULL AND (@user IS NULL OR i.CandidateUserId=@user)
        """, r => new SeekerFile("Practice answer", (byte[])r[0], r.GetString(1)), ("@id", id), ("@user", user)).SingleOrDefault();

    public List<TrainingItem> Training(int user, int? interview = null, int? item = null, bool independent = false)
    {
        using var connection = database.Open();
        var tasks = ReadTraining(connection, null, user, interview, independent);
        return item is int id ? tasks.Where(task => task.MemberIds.Contains(id)).ToList() : tasks;
    }

    private static List<TrainingItem> ReadTraining(SqlConnection connection, SqlTransaction? transaction, int user,
        int? interview = null, bool independent = false)
    {
        using var command = Command(connection, transaction, """
        SELECT t.PlanItemId,t.SourceInterviewId,t.Title,t.Description,t.Category,t.DueDate,t.Status,t.VideoTopic,
            i.PracticeLanguage,i.InterviewType
        FROM dbo.TrainingPlanItems t
        LEFT JOIN dbo.InterviewSessions i ON i.InterviewId=t.SourceInterviewId AND i.CandidateUserId=t.UserId
        WHERE t.UserId=@user AND (@interview IS NULL OR t.SourceInterviewId=@interview)
            AND (@independent=0 OR t.SourceInterviewId IS NULL)
        ORDER BY CASE WHEN t.DueDate IS NULL THEN 1 ELSE 0 END,t.DueDate,t.PlanItemId
        """, ("@user", user), ("@interview", interview), ("@independent", independent));
        using var reader = command.ExecuteReader();
        var tasks = new List<TrainingItem>();
        while (reader.Read()) tasks.Add(new(reader.GetInt32(0), Number(reader, 1), reader.GetString(2), Text(reader, 3), Text(reader, 4), Date(reader, 5),
            reader.GetString(6), Text(reader, 7), Text(reader, 8), Text(reader, 9)));
        return TrainingLessons.Separate(tasks);
    }

    public bool SetTraining(int user, int id, string status) =>
        status is "not_started" or "in_progress" && UpdateTraining(user, id, status);

    public bool CompleteTraining(int user, int id, int quizScore, IReadOnlyList<int>? assessedMembers = null) =>
        quizScore is >= TrainingQuiz.PassingScore and <= 100 && UpdateTraining(user, id, "completed", assessedMembers);

    private bool UpdateTraining(int user, int id, string status, IReadOnlyList<int>? assessedMembers = null)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        if (!UpdateTraining(connection, transaction, user, id, status, assessedMembers)) return false;
        transaction.Commit();
        return true;
    }

    private static bool UpdateTraining(SqlConnection connection, SqlTransaction transaction, int user, int id,
        string status, IReadOnlyList<int>? assessedMembers)
    {
        using var ownerLock = Command(connection, transaction,
            "SELECT UserId FROM dbo.JobSeekerProfiles WITH (UPDLOCK) WHERE UserId=@user", ("@user", user));
        if (ownerLock.ExecuteScalar() is null) return false;
        var lesson = ReadTraining(connection, transaction, user).SingleOrDefault(task => task.MemberIds.Contains(id));
        if (lesson is null || (assessedMembers is not null && !lesson.MemberIds.SequenceEqual(assessedMembers.Order()))) return false;
        var previousJourney = status == "completed" ? ReadJourney(connection, transaction, user) : null;
        foreach (var member in lesson.MemberIds)
        {
            using var update = Command(connection, transaction,
                "UPDATE dbo.TrainingPlanItems SET Status=@status WHERE UserId=@user AND PlanItemId=@id",
                ("@status", status), ("@user", user), ("@id", member));
            if (update.ExecuteNonQuery() != 1) return false;
        }
        if (previousJourney is not null) NotifyJourneyProgress(connection, transaction, user, previousJourney);
        return true;
    }

    public CandidateJourney Journey(int user)
    {
        using var connection = database.Open();
        return ReadJourney(connection, null, user);
    }

    private static CandidateJourney ReadJourney(SqlConnection connection, SqlTransaction? transaction, int user)
    {
        using var command = Database.Command(connection, """
            SELECT j.HasCv,j.InterviewId,j.TotalTasks,j.CompletedTasks,j.Unlocked,nextTask.PlanItemId,nextTask.Title,
                j.LatestScore,j.PreviousScore,j.PreviousInterviewId
            FROM dbo.CandidateJourney j
            OUTER APPLY (
                SELECT TOP (1) t.PlanItemId,t.Title FROM dbo.TrainingPlanItems t
                WHERE t.UserId=j.UserId AND t.SourceInterviewId=j.InterviewId AND t.Status<>'completed'
                ORDER BY CASE WHEN t.DueDate IS NULL THEN 1 ELSE 0 END,t.DueDate,t.PlanItemId
            ) nextTask
            WHERE j.UserId=@user
            """, ("@user", user));
        command.Transaction = transaction;
        CandidateJourney journey;
        using (var reader = command.ExecuteReader())
            journey = reader.Read()
            ? new(reader.GetBoolean(0), Number(reader, 1), reader.GetInt32(2), reader.GetInt32(3),
                reader.GetBoolean(4), Number(reader, 5), Text(reader, 6), Amount(reader, 7), Amount(reader, 8), Number(reader, 9))
            : new(false, null, 0, 0, false);
        if (journey.InterviewId is not int interview) return journey;
        var tasks = ReadTraining(connection, transaction, user, interview);
        var next = tasks.FirstOrDefault(task => task.Status != "completed");
        return journey with { TotalTasks = tasks.Count, CompletedTasks = tasks.Count(task => task.Status == "completed"),
            NextTaskId = next?.Id, NextTaskTitle = next?.Title };
    }

    private static void NotifyJourneyProgress(SqlConnection connection, SqlTransaction transaction, int user, CandidateJourney previous)
    {
        var current = ReadJourney(connection, transaction, user);
        if (!current.AdvancedFrom(previous)) return;
        var message = current.Step == CandidateJourneyStep.Training && current.NextTaskTitle is { } task
            ? $"Your next training task is {task}."
            : current.NextMessage;
        var url = current.NextPage;
        using var notify = Command(connection, transaction, """
            INSERT dbo.Notifications (UserId,Title,Message,TargetUrl)
            VALUES (@user,N'Next step in your journey',@message,@url);
            """, ("@user", user), ("@message", message), ("@url", url));
        notify.ExecuteNonQuery();
    }

    public List<SeekerSkill> Scores(int user) => Read("""
        SELECT b.Criterion,AVG(b.Score),c.Description
        FROM dbo.InterviewScoreBreakdown b JOIN dbo.InterviewSessions i ON i.InterviewId=b.InterviewId
        LEFT JOIN dbo.ScoringCriteria c ON c.Name=b.Criterion
        WHERE i.CandidateUserId=@user AND i.Status='completed'
        GROUP BY b.Criterion,c.Description ORDER BY b.Criterion
        """, r => new SeekerSkill(r.GetString(0), r.GetDecimal(1), Text(r, 2)), ("@user", user));

    private static PracticeRow Interview(SqlDataReader r) => new(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3),
        Amount(r, 4), r.GetDateTime(5), Date(r, 6), Date(r, 7), Date(r, 8), Number(r, 9), Number(r, 10), r.GetBoolean(11));

    private List<T> Read<T>(string sql, Func<SqlDataReader,T> map, params (string, object?)[] parameters)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, sql, parameters);
        using var reader = command.ExecuteReader();
        var items = new List<T>();
        while (reader.Read()) items.Add(map(reader));
        return items;
    }

    private int Write(string sql, params (string, object?)[] parameters)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, sql, parameters);
        return command.ExecuteNonQuery();
    }

    private int Scalar(string sql, params (string, object?)[] parameters)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, sql, parameters);
        return command.ExecuteScalar() is int value ? value : 0;
    }

    private static SqlCommand Command(SqlConnection connection, SqlTransaction? transaction, string sql, params (string, object?)[] parameters)
    {
        var command = Database.Command(connection, sql, parameters);
        command.Transaction = transaction;
        return command;
    }

    private static string? Text(SqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
    private static int? Number(SqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetInt32(i);
    private static DateTime? Date(SqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetDateTime(i);
    private static decimal? Amount(SqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetDecimal(i);
}
