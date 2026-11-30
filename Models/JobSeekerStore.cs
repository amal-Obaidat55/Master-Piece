using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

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

    public PracticeRoom? Room(int user, int id)
    {
        var interview = Read(InterviewQuery + " AND i.InterviewId=@id", Interview, ("@user", user), ("@id", id)).SingleOrDefault();
        if (interview is null) return null;
        var saved = Read("""
            SELECT PracticeLanguage,PracticeLevel,PracticeDifficulty,PracticeFocus,PracticeDescription,PracticeResumeId,
                ReminderMinutes, (SELECT COUNT(*) FROM dbo.InterviewAnswers a WHERE a.InterviewId=i.InterviewId), PracticePosition
            FROM dbo.InterviewSessions i WHERE InterviewId=@id AND CandidateUserId=@user
            """, r => (Settings: new PracticeSetup
        {
            JobTitle = interview.Title, TypeId = interview.Type, DurationMin = interview.Duration ?? 15,
            LanguageId = Text(r, 0), LevelId = Text(r, 1), DifficultyId = Text(r, 2), Focus = Text(r, 3),
            JobDescription = Text(r, 4), CvId = Number(r, 5), ReminderMin = r.GetInt32(6),
            QuestionCount = r.GetInt32(7) is > 0 and var count ? count : 8
        }, Position: r.GetInt32(8)), ("@user", user), ("@id", id)).SingleOrDefault();
        if (saved.Settings is null) return null;
        var questions = Read("""
            SELECT a.AnswerId,a.QuestionId,a.QuestionText,a.PracticeHint,COALESCE(a.PracticeLimit,120)
            FROM dbo.InterviewAnswers a JOIN dbo.InterviewSessions i ON i.InterviewId=a.InterviewId
            WHERE a.InterviewId=@id AND i.CandidateUserId=@user ORDER BY a.AnswerId
            """, r => new PracticeQuestion(r.GetInt32(0), Number(r, 1), r.GetString(2), Text(r, 3), r.GetInt32(4)),
            ("@user", user), ("@id", id));
        return new PracticeRoom(interview, saved.Settings, questions, saved.Position);
    }

    public int? Start(int user, PracticeSetup setup, IEnumerable<PracticeQuestion> questions, int daily)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        using var insert = Command(connection, transaction, """
            DECLARE @owner INT=(SELECT UserId FROM dbo.Users WITH (UPDLOCK) WHERE UserId=@user AND IsActive=1 AND Role='job_seeker');
            INSERT dbo.InterviewSessions (CandidateUserId,Title,InterviewType,Status,ScheduledAt,DurationMinutes,StartedAt,
                PracticeLanguage,PracticeLevel,PracticeDifficulty,PracticeFocus,PracticeDescription,PracticeResumeId,ReminderMinutes)
            OUTPUT inserted.InterviewId
            SELECT @owner,@title,@type,CASE WHEN @when IS NULL THEN 'in_progress' ELSE 'scheduled' END,@when,@duration,
                CASE WHEN @when IS NULL THEN SYSUTCDATETIME() END,@language,@level,@difficulty,@focus,@description,@resume,@reminder
            WHERE @owner IS NOT NULL AND (@resume IS NULL OR EXISTS (SELECT 1 FROM dbo.Resumes WHERE UserId=@owner AND ResumeId=@resume))
              AND (SELECT COUNT(*) FROM dbo.InterviewSessions WHERE CandidateUserId=@owner AND Status<>'cancelled'
                  AND CONVERT(date,COALESCE(ScheduledAt,StartedAt,CreatedAt))=CONVERT(date,COALESCE(@when,SYSUTCDATETIME()))) < @daily
            """, ("@user", user), ("@title", setup.JobTitle.Trim()), ("@type", setup.TypeId), ("@when", setup.ScheduledUtc?.UtcDateTime),
            ("@duration", setup.DurationMin), ("@language", setup.LanguageId), ("@level", setup.LevelId), ("@difficulty", setup.DifficultyId),
            ("@focus", setup.Focus), ("@description", setup.JobDescription), ("@resume", setup.CvId),
            ("@reminder", setup.ReminderMin), ("@daily", daily));
        if (insert.ExecuteScalar() is not int id) return null;
        InsertQuestions(connection, transaction, id, questions);
        transaction.Commit();
        return id;
    }

    public void EnsureQuestions(int user, int id, IReadOnlyList<PracticeQuestion> questions)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        using var lockRoom = Command(connection, transaction, """
            SELECT i.InterviewId FROM dbo.InterviewSessions i WITH (UPDLOCK) WHERE i.InterviewId=@id
              AND i.CandidateUserId=@user AND i.Status IN ('scheduled','in_progress')
              AND NOT EXISTS (SELECT 1 FROM dbo.InterviewAnswers WHERE InterviewId=i.InterviewId)
            """, ("@id", id), ("@user", user));
        if (lockRoom.ExecuteScalar() is int) InsertQuestions(connection, transaction, id, questions);
        transaction.Commit();
    }

    private static void InsertQuestions(SqlConnection connection, SqlTransaction transaction, int id,
        IEnumerable<PracticeQuestion> questions)
    {
        foreach (var question in questions)
        {
            using var add = Command(connection, transaction, """
                INSERT dbo.InterviewAnswers (InterviewId,QuestionId,QuestionText,PracticeHint,PracticeLimit)
                VALUES (@id,(SELECT QuestionId FROM dbo.InterviewQuestions WHERE QuestionId=@bank),@text,@hint,@limit)
                """, ("@id", id), ("@bank", question.BankId), ("@text", question.Text), ("@hint", question.Hint), ("@limit", question.Limit));
            add.ExecuteNonQuery();
        }
    }

    public bool Finish(int user, PracticeRoom room, IReadOnlyList<PracticeAnswer> answers, int seconds, bool draft, int position)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        var id = room.Interview.Id;
        using var claim = Command(connection, transaction, """
            UPDATE dbo.InterviewSessions SET Status=CASE WHEN @draft=1 THEN 'in_progress' ELSE 'completed' END,
                CompletedAt=CASE WHEN @draft=0 THEN SYSUTCDATETIME() END,
                StartedAt=COALESCE(StartedAt,DATEADD(second,-@seconds,SYSUTCDATETIME())),
                PracticeSeconds=@seconds,PracticePosition=@position
            WHERE CandidateUserId=@user AND InterviewId=@id AND Status IN ('scheduled','in_progress')
                AND (ScheduledAt IS NULL OR ScheduledAt<=SYSUTCDATETIME())
            """, ("@user", user), ("@id", id), ("@seconds", seconds), ("@draft", draft), ("@position", position));
        if (claim.ExecuteNonQuery() != 1) return false;

        for (var index = 0; index < room.Questions.Count; index++)
        {
            var answer = answers[index];
            var text = answer.Text?.Trim();
            var words = string.IsNullOrEmpty(text) ? 0 : Regex.Matches(text, @"[\p{L}\p{N}]+").Count;
            int? score = words > 0 ? Math.Min(100, words * 2) : null;
            if (!score.HasValue && answer.Audio is null) continue;
            var feedback = words > 0 ? $"{words} words. " + (words < 35
                ? "Add a specific example and explain what changed."
                : "Review whether the example directly answers the question and ends with a clear result.")
                : "Recording saved for your review.";
            using var save = Command(connection, transaction, """
                UPDATE dbo.InterviewAnswers SET AnswerText=@text,Recording=CONVERT(varbinary(max),@audio),RecordingType=@type,
                    AnsweredAt=SYSUTCDATETIME(),Score=@score,Feedback=@feedback,
                    StarSituation=@situation,StarTask=@task,StarAction=@action,StarResult=@result
                WHERE InterviewId=@id AND AnswerId=@answer
                """, ("@id", id), ("@answer", room.Questions[index].Id), ("@text", text), ("@audio", answer.Audio),
                ("@type", answer.AudioType), ("@score", score), ("@feedback", feedback),
                ("@situation", Star(text, "situation|الموقف")), ("@task", Star(text, "task|المهمة")),
                ("@action", Star(text, "action|الإجراء")), ("@result", Star(text, "result|النتيجة")));
            save.ExecuteNonQuery();
        }
        if (draft)
        {
            transaction.Commit();
            return true;
        }

        using var totals = Command(connection, transaction, """
            SELECT COUNT(AnsweredAt),CAST(ROUND(AVG(Score),2) AS decimal(5,2)) FROM dbo.InterviewAnswers WHERE InterviewId=@id
            """, ("@id", id));
        int answered;
        decimal? average;
        using (var reader = totals.ExecuteReader())
        {
            reader.Read();
            answered = reader.GetInt32(0);
            average = Amount(reader, 1);
        }
        if (average.HasValue)
        {
            using var breakdown = Command(connection, transaction, """
                INSERT dbo.InterviewScoreBreakdown (InterviewId,Criterion,Score,Feedback)
                VALUES (@id,'Written answer detail',@score,'Length-based practice indicator for typed answers.')
                """, ("@id", id), ("@score", average));
            breakdown.ExecuteNonQuery();
        }
        var next = answered < room.Questions.Count ? "Practise answering the questions you skipped."
            : "Pick one answer to repeat with a specific example and a clear result.";
        using var report = Command(connection, transaction, """
            UPDATE dbo.InterviewSessions SET OverallScore=@score WHERE InterviewId=@id;
            UPDATE dbo.InterviewAnswers SET Feedback='Question skipped.' WHERE InterviewId=@id AND AnsweredAt IS NULL;
            INSERT dbo.InterviewReports (InterviewId,Summary,StrengthsJson,ImprovementsJson,RecommendationsJson)
            VALUES (@id,@summary,@strength,@improve,@nextJson);
            INSERT dbo.TrainingPlanItems (UserId,SourceInterviewId,Title,Description,Category,DueDate)
            VALUES (@user,@id,'Review your practice answers',@next,'Interview practice',DATEADD(day,1,CONVERT(date,SYSUTCDATETIME())));
            INSERT dbo.Notifications (UserId,Title,Message,TargetUrl)
            SELECT @user,'Practice report ready',@title,CONCAT('/Job%20seeker/report.html?interview=',@id)
            WHERE NOT EXISTS (SELECT 1 FROM dbo.UserSettings WHERE UserId=@user AND PracticeReports=0);
            """, ("@user", user), ("@id", id), ("@score", average), ("@title", room.Interview.Title),
            ("@summary", $"Answered {answered} of {room.Questions.Count} questions. Typed answer scores reflect word count; recordings are available for self-review."),
            ("@strength", JsonSerializer.Serialize(new[] { $"You completed the session and saved {answered} answer(s)." })),
            ("@improve", JsonSerializer.Serialize(new[] { next })),
            ("@nextJson", JsonSerializer.Serialize(new[] { next, "Use situation, task, action and result to organise a behavioral answer." })),
            ("@next", next));
        report.ExecuteNonQuery();
        transaction.Commit();
        return true;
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
                (CONCAT('/Job%20seeker/report.html?interview=',@id), CONCAT('/Job%20seeker/interview-room.html?interview=',@id));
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

    public List<TrainingItem> Training(int user) => Read("""
        SELECT PlanItemId,SourceInterviewId,Title,Description,Category,DueDate,Status FROM dbo.TrainingPlanItems
        WHERE UserId=@user ORDER BY CASE WHEN DueDate IS NULL THEN 1 ELSE 0 END,DueDate,PlanItemId
        """, r => new TrainingItem(r.GetInt32(0), Number(r, 1), r.GetString(2), Text(r, 3), Text(r, 4), Date(r, 5), r.GetString(6)),
        ("@user", user));

    public bool SetTraining(int user, int id, string status) => Write("""
        UPDATE dbo.TrainingPlanItems SET Status=@status WHERE UserId=@user AND PlanItemId=@id
        """, ("@user", user), ("@id", id), ("@status", status)) == 1;

    public List<AdminReportScore> Scores(int user) => Read("""
        SELECT b.Criterion,AVG(b.Score) FROM dbo.InterviewScoreBreakdown b JOIN dbo.InterviewSessions i ON i.InterviewId=b.InterviewId
        WHERE i.CandidateUserId=@user AND i.Status='completed' GROUP BY b.Criterion ORDER BY b.Criterion
        """, r => new AdminReportScore(r.GetString(0), r.GetDecimal(1), null), ("@user", user));

    private static string? Star(string? text, string label)
    {
        if (text is null) return null;
        var section = Regex.Match(text, $@"^\s*(?:{label})\s*:\s*([^\r\n]+)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        return section.Success ? section.Groups[1].Value.Trim() : null;
    }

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

    private static SqlCommand Command(SqlConnection connection, SqlTransaction transaction, string sql, params (string, object?)[] parameters)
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
