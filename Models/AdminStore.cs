using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace SpeakUp.Models;

public partial class AdminStore(Database database) : IWorkspaceAccessStore
{
    private List<T> Read<T>(string sql, Func<SqlDataReader, T> map, params (string, object?)[] args)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, sql, args);
        using var reader = command.ExecuteReader();
        var result = new List<T>();
        while (reader.Read()) result.Add(map(reader));
        return result;
    }

    private int Write(string sql, params (string, object?)[] args)
    {
        using var connection = database.Open();
        using var command = Database.Command(connection, sql, args);
        return command.ExecuteNonQuery();
    }

    private static string? Text(SqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
    private static int? Number(SqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetInt32(i);
    private static decimal? Amount(SqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetDecimal(i);
    private static DateTime? Date(SqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetDateTime(i);

    public AdminOverview Overview(IReadOnlyList<AccountRow> users)
    {
        var totals = Read("""
            SELECT (SELECT COUNT(*) FROM dbo.Users),
                (SELECT COUNT(*) FROM dbo.Users WHERE CreatedAt >= DATEADD(day,-7,SYSUTCDATETIME())),
                COUNT(*), COUNT(CASE WHEN Status='completed' THEN 1 END),
                COALESCE(CAST(ROUND(AVG(CASE WHEN Status='completed' THEN OverallScore END),0) AS INT),0),
                (SELECT COUNT(*) FROM dbo.CVAnalyses WHERE Status='completed')
            FROM dbo.InterviewSessions
            """, r => (r.GetInt32(0),r.GetInt32(1),r.GetInt32(2),r.GetInt32(3),r.GetInt32(4),r.GetInt32(5))).Single();
        var byDay = Read("""
            SELECT CAST(CreatedAt AS date), COUNT(*) FROM dbo.InterviewSessions
            WHERE CreatedAt >= DATEADD(day,-6,CONVERT(date,SYSUTCDATETIME()))
            GROUP BY CAST(CreatedAt AS date)
            """, r => (r.GetDateTime(0),r.GetInt32(1))).ToDictionary(x => x.Item1, x => x.Item2);
        var days = Enumerable.Range(-6, 7).Select(i => DateTime.UtcNow.Date.AddDays(i)).ToArray();
        return new AdminOverview(totals.Item1, totals.Item2, totals.Item3, totals.Item4, totals.Item5, totals.Item6,
            string.Join(", ", days.Select(day => $"{AdminText.Date(day,"MMM d")}:{byDay.GetValueOrDefault(day)}")),
            Math.Max(4, byDay.Values.DefaultIfEmpty().Max()), users.Take(5).ToArray(), Interviews(5));
    }

    public List<AdminInterview> Interviews(int count = int.MaxValue) => Read("""
        SELECT TOP (@count) i.InterviewId,i.Title,CONCAT(u.FirstName,' ',u.LastName),i.InterviewType,i.Status,
            i.OverallScore,i.CreatedAt,CAST(CASE WHEN r.ReportId IS NULL THEN 0 ELSE 1 END AS bit),
            CAST(CASE WHEN i.Status='completed' AND r.AiModel IS NULL AND EXISTS
                (SELECT 1 FROM dbo.InterviewAnswers a WHERE a.InterviewId=i.InterviewId AND a.Score IS NOT NULL)
                THEN 1 ELSE 0 END AS bit)
        FROM dbo.InterviewSessions i JOIN dbo.Users u ON u.UserId=i.CandidateUserId
        LEFT JOIN dbo.InterviewReports r ON r.InterviewId=i.InterviewId
        ORDER BY i.CreatedAt DESC,i.InterviewId DESC
        """, r => new AdminInterview(r.GetInt32(0),r.GetString(1),r.GetString(2).Trim(),r.GetString(3),r.GetString(4),
            Amount(r,5),r.GetDateTime(6),r.GetBoolean(7),r.GetBoolean(8)), ("@count",count));

    public bool SaveInterview(int id, string status) => Write("""
        UPDATE dbo.InterviewSessions SET Status=@status,
            CompletedAt=CASE WHEN @status='completed' THEN COALESCE(CompletedAt,SYSUTCDATETIME()) ELSE CompletedAt END,
            StartedAt=CASE WHEN @status='in_progress' THEN COALESCE(StartedAt,SYSUTCDATETIME()) ELSE StartedAt END
        WHERE InterviewId=@id
        """, ("@id",id),("@status",status)) == 1;

    public bool DeleteInterview(int id) => Write("""
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;
        UPDATE dbo.TrainingPlanItems SET SourceInterviewId=NULL WHERE SourceInterviewId=@id;
        DELETE dbo.InterviewSessions WHERE InterviewId=@id;
        COMMIT;
        """,("@id",id)) > 0;

    public AdminReport? Report(int id, int? owner) {
        var report = Read("""
            SELECT i.InterviewId,i.Title,CONCAT(u.FirstName,' ',u.LastName),i.InterviewType,i.Status,i.OverallScore,
                i.CreatedAt,r.Summary,r.StrengthsJson,r.ImprovementsJson,r.RecommendationsJson,r.AiModel,i.PracticeLanguage,r.PracticeCommunicationJson
            FROM dbo.InterviewReports r JOIN dbo.InterviewSessions i ON i.InterviewId=r.InterviewId
            JOIN dbo.Users u ON u.UserId=i.CandidateUserId
            WHERE i.InterviewId=@id AND (@owner IS NULL OR i.CandidateUserId=@owner)
            """, r => (new AdminInterview(r.GetInt32(0),r.GetString(1),r.GetString(2).Trim(),r.GetString(3),
                r.GetString(4),Amount(r,5),r.GetDateTime(6),true),Text(r,7),Text(r,8),Text(r,9),Text(r,10),Text(r,11),Text(r,12),
                InterviewCommunicationReview.Read(Text(r,13))),
            ("@id",id),("@owner",owner)).SingleOrDefault();
        if (report.Item1 is null) return null;
        var scores = Read("""
            SELECT Criterion,Score,Feedback FROM dbo.InterviewScoreBreakdown WHERE InterviewId=@id ORDER BY ScoreBreakdownId
            """, r => new AdminReportScore(r.GetString(0),r.GetDecimal(1),Text(r,2)), ("@id",id));
        var answers = Read("""
            SELECT QuestionText,AnswerText,Score,Feedback,CASE WHEN Recording IS NOT NULL THEN AnswerId END,
                StarSituation,StarTask,StarAction,StarResult,Transcript,AiEvidence
            FROM dbo.InterviewAnswers WHERE InterviewId=@id ORDER BY AnswerId
            """,r => new AdminReportAnswer(r.GetString(0),Text(r,1),Amount(r,2),Text(r,3),Number(r,4),
                Text(r,5),Text(r,6),Text(r,7),Text(r,8),Text(r,9),Text(r,10)).WithStarEvidence(report.Item1.Type),("@id",id));
        return new AdminReport(report.Item1,report.Item2,report.Item3,report.Item4,report.Item5,scores,answers,report.Item6,report.Item7,report.Item8);
    }

    public bool RegenerateReport(int id) => Write("""
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;
        IF EXISTS (SELECT 1 FROM dbo.InterviewSessions WITH (UPDLOCK,HOLDLOCK) WHERE InterviewId=@id AND Status='completed')
            AND NOT EXISTS (SELECT 1 FROM dbo.InterviewReports WHERE InterviewId=@id AND AiModel IS NOT NULL)
        BEGIN
            DECLARE @count INT, @average DECIMAL(5,2);
            SELECT @count=COUNT(*), @average=AVG(Score) FROM dbo.InterviewAnswers WHERE InterviewId=@id;
            IF @count>0 AND @average IS NOT NULL
            BEGIN
                DECLARE @summary NVARCHAR(500) = CONCAT('Reviewed ',@count,' saved answer(s).',
                    CASE WHEN @average IS NULL THEN ' No scored answers are available.'
                         ELSE CONCAT(' Overall score: ',@average,' / 100.') END);
                UPDATE dbo.InterviewSessions SET OverallScore=COALESCE(@average,OverallScore) WHERE InterviewId=@id;
                UPDATE dbo.InterviewReports SET Summary=@summary, GeneratedAt=SYSUTCDATETIME() WHERE InterviewId=@id;
                IF @@ROWCOUNT=0 INSERT dbo.InterviewReports (InterviewId,Summary) VALUES (@id,@summary);
            END
        END;
        COMMIT;
        """, ("@id",id)) > 0;

    public List<AdminOption> Options() => Read("""
        SELECT OptionId,OptionType,OptionValue,DisplayLabel,Description,SortOrder,IsActive,Direction
        FROM dbo.InterviewOptions ORDER BY SortOrder,OptionId
        """, r => new AdminOption(r.GetInt32(0),r.GetString(1),r.GetString(2),r.GetString(3),Text(r,4),
            r.GetInt32(5),r.GetBoolean(6),Text(r,7)));

    public bool SaveOption(int id, string type, string value, string name, string? description, int order, bool active, string? direction)
        => active && ((type == "interview_type" && !PracticeDefaults.SupportsInterviewType(value)) ||
            (type == "language" && value is not ("en" or "ar"))) ? false : Write(id == 0 ? """
            INSERT dbo.InterviewOptions (OptionType,OptionValue,DisplayLabel,Description,SortOrder,IsActive,Direction)
            VALUES (@type,@value,@name,@description,@order,@active,@direction)
            """ : """
            UPDATE dbo.InterviewOptions SET DisplayLabel=@name,Description=@description,SortOrder=@order,IsActive=@active,
                Direction=@direction, OptionValue=CASE WHEN OptionType='language' THEN @value ELSE OptionValue END
            WHERE OptionId=@id AND OptionType=@type
            """,("@id",id),("@type",type),("@value",value),("@name",name),("@description",description),
            ("@order",order),("@active",active),("@direction",direction)) == 1;

    public bool DeleteOption(int id) => Write("""
        DELETE dbo.InterviewOptions WHERE OptionId=@id AND OptionType IN ('interview_type','level','difficulty','language')
        """,("@id",id)) == 1;

    public List<AdminQuestion> Questions() => Read("""
        SELECT QuestionId,QuestionText,Category,InterviewType,Difficulty,IsActive,CandidateHint,Seniority,LanguageCode,
            TimeLimitSeconds,Tags,ReviewerNotes FROM dbo.InterviewQuestions ORDER BY QuestionId DESC
        """, r => new AdminQuestion(r.GetInt32(0),r.GetString(1),Text(r,2),Text(r,3),Text(r,4),r.GetBoolean(5),
            Text(r,6),Text(r,7),Text(r,8),Number(r,9),Text(r,10),Text(r,11)));

    public bool SaveQuestion(AdminQuestion question, int user) => Write(question.Id == 0 ? """
        INSERT dbo.InterviewQuestions (QuestionText,InterviewType,Difficulty,IsActive,CreatedByUserId,
            CandidateHint,Seniority,LanguageCode,TimeLimitSeconds,Tags,ReviewerNotes)
        VALUES (@text,@type,@difficulty,@active,@user,@hint,@seniority,@language,@limit,@tags,@notes)
        """ : """
        UPDATE dbo.InterviewQuestions SET QuestionText=@text,InterviewType=@type,Difficulty=@difficulty,IsActive=@active,
            CandidateHint=@hint,Seniority=@seniority,LanguageCode=@language,TimeLimitSeconds=@limit,Tags=@tags,ReviewerNotes=@notes
        WHERE QuestionId=@id
        """,("@id",question.Id),("@text",question.Text),("@type",question.Type),("@difficulty",question.Difficulty),
        ("@active",question.Active),("@user",user),("@hint",question.Hint),("@seniority",question.Seniority),
        ("@language",question.Language),("@limit",question.Limit),("@tags",question.Tags),("@notes",question.Notes)) == 1;

    public bool DeleteQuestion(int id) => Write("""
        IF NOT EXISTS (SELECT 1 FROM dbo.InterviewAnswers WHERE QuestionId=@id)
            DELETE dbo.InterviewQuestions WHERE QuestionId=@id;
        ELSE UPDATE dbo.InterviewQuestions SET IsActive=0 WHERE QuestionId=@id;
        """,("@id",id)) == 1;

    public List<AdminCriterion> Criteria() => Read("""
        SELECT CriteriaId,Name,Description,Weight,IsActive FROM dbo.ScoringCriteria ORDER BY CriteriaId
        """, r => new AdminCriterion(r.GetInt32(0),r.GetString(1),Text(r,2),r.GetDecimal(3),r.GetBoolean(4)));

    public void PublishRubric(IEnumerable<AdminCriterion> items, int user, bool applied)
    {
        var plan = RubricPublicationPlan.Create(items);
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        var liveIds = new List<int>();
        using (var select = Database.Command(connection, "SELECT CriteriaId FROM dbo.ScoringCriteria WITH (UPDLOCK,HOLDLOCK)"))
        {
            select.Transaction = transaction;
            using var reader = select.ExecuteReader();
            while (reader.Read()) liveIds.Add(reader.GetInt32(0));
        }
        // Deactivate removed live criteria before inserting draft-only rows. Newly inserted identity IDs
        // must never be included in the removal operation.
        foreach (var id in plan.RemovedExistingIds(liveIds))
        {
            using var remove = Database.Command(connection,
                "UPDATE dbo.ScoringCriteria SET IsActive=0 WHERE CriteriaId=@id AND IsActive=1", ("@id", id));
            remove.Transaction = transaction;
            remove.ExecuteNonQuery();
        }
        foreach (var item in plan.Items)
        {
            using var command = Database.Command(connection, item.Id > 0 ? """
                UPDATE dbo.ScoringCriteria SET Name=@name,Description=@description,Weight=@weight,IsActive=@active WHERE CriteriaId=@id
                """ : """
                INSERT dbo.ScoringCriteria (Name,Description,Weight,IsActive) VALUES (@name,@description,@weight,@active)
                """,("@id",item.Id),("@name",item.Name),("@description",item.Description),
                ("@weight",item.Weight),("@active",item.Active));
            command.Transaction = transaction;
            if (command.ExecuteNonQuery() != 1) throw new InvalidOperationException("The rubric was changed. Refresh and review it again.");
        }
        using (var verify = Database.Command(connection, "SELECT COALESCE(SUM(Weight),0) FROM dbo.ScoringCriteria WHERE IsActive=1"))
        {
            verify.Transaction = transaction;
            if (verify.ExecuteScalar() is not decimal total || total != 100)
                throw new InvalidOperationException("The live rubric did not total 100%; no changes were published.");
        }
        using var config = Database.Command(connection, UpsertContentSql, ("@role","admin"),("@key","config:rubric"),
            ("@title","rubric"),("@body",JsonSerializer.Serialize(new Dictionary<string,string> { ["applied"] = applied ? "on" : "" })),
            ("@published",true),("@user",user));
        config.Transaction=transaction;
        config.ExecuteNonQuery();
        using (var clearDraft = Database.Command(connection, """
            DELETE dbo.ContentBlocks WHERE AudienceRole='admin' AND ContentKey IN ('config:rubric-items','config:rubric-draft')
            """))
        { clearDraft.Transaction = transaction; clearDraft.ExecuteNonQuery(); }
        transaction.Commit();
    }

    public List<AdminContent> Content(string prefix) => Read("""
        SELECT ContentBlockId,ContentKey,Title,Body,IsPublished,SortOrder,LinkUrl,DisplayType
        FROM dbo.ContentBlocks WHERE LEFT(ContentKey,LEN(@prefix))=@prefix ORDER BY SortOrder,ContentBlockId
        """, r => new AdminContent(r.GetInt32(0),r.GetString(1),r.GetString(2),r.GetString(3),r.GetBoolean(4),
            r.GetInt32(5),Text(r,6),Text(r,7)),("@prefix",prefix));

    public AdminSettings Settings(string scope)
    {
        var row = Content("config:" + scope).FirstOrDefault(x => x.Key == "config:" + scope);
        return row is null ? new AdminSettings() :
            new AdminSettings(JsonSerializer.Deserialize<Dictionary<string,string>>(row.Body) ?? []);
    }

    private const string UpsertContentSql = """
        UPDATE dbo.ContentBlocks WITH (UPDLOCK,SERIALIZABLE)
        SET Title=@title,Body=@body,IsPublished=@published,UpdatedByUserId=@user,UpdatedAt=SYSUTCDATETIME()
        WHERE AudienceRole=@role AND ContentKey=@key;
        IF @@ROWCOUNT=0
            INSERT dbo.ContentBlocks (AudienceRole,ContentKey,Title,Body,IsPublished,UpdatedByUserId)
            VALUES (@role,@key,@title,@body,@published,@user);
        """;

    public void SetContent(string role, string key, string title, string body, bool published, int user) =>
        Write("SET XACT_ABORT ON; BEGIN TRANSACTION; " + UpsertContentSql + " COMMIT;",
            ("@role",role),("@key",key),("@title",title),("@body",body),("@published",published),("@user",user));

    public void SetSettings(string scope, Dictionary<string,string> values, int user) =>
        SetContent("admin","config:" + scope,scope,JsonSerializer.Serialize(values),true,user);

    public bool SetEmailDeliveryEnabled(bool enabled, int user) => Write("""
        UPDATE dbo.ContentBlocks SET Body=JSON_MODIFY(Body,'$.enabled',@enabled),
            UpdatedByUserId=@user,UpdatedAt=SYSUTCDATETIME()
        WHERE AudienceRole='admin' AND ContentKey='config:email-delivery';
        """, ("@enabled", enabled ? "on" : "off"), ("@user", user)) == 1;

    public bool SaveContent(AdminContent item, string prefix, int user) => Write(item.Id == 0 ? """
        INSERT dbo.ContentBlocks (AudienceRole,ContentKey,Title,Body,IsPublished,SortOrder,LinkUrl,DisplayType,UpdatedByUserId)
        VALUES ('admin',@key,@title,@body,@published,@order,@link,@display,@user)
        """ : """
        UPDATE dbo.ContentBlocks SET Title=@title,Body=@body,IsPublished=@published,SortOrder=@order,
            LinkUrl=@link,DisplayType=@display,UpdatedByUserId=@user,UpdatedAt=SYSUTCDATETIME()
        WHERE ContentBlockId=@id AND LEFT(ContentKey,LEN(@prefix))=@prefix
        """,("@id",item.Id),("@key",item.Key),("@prefix",prefix),("@title",item.Title),("@body",item.Body),
        ("@published",item.Published),("@order",item.Order),("@link",item.Link),("@display",item.DisplayType),("@user",user)) == 1;

    public bool DeleteContent(int id,string prefix) => Write("""
        DELETE dbo.ContentBlocks WHERE ContentBlockId=@id AND LEFT(ContentKey,LEN(@prefix))=@prefix
        """,("@id",id),("@prefix",prefix)) == 1;
}
