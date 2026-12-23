using System.Globalization;

namespace SpeakUp.Models;

public static class AdminText
{
    public static string Label(string value) =>
        CultureInfo.InvariantCulture.TextInfo.ToTitleCase(value.Replace('_', ' '));

    public static string Date(DateTime date, string format = "MMM d, yyyy") =>
        date.ToString(format, CultureInfo.InvariantCulture);

    public static string DefaultWelcome(string role) => role switch
    {
        "job_seeker" => "Your practice at a glance.",
        "employer" => "Here’s what’s happening with your hiring this week.",
        "expert" => "Your coaching practice at a glance.",
        _ => ""
    };

    public static string Style(string status) => status.ToLowerInvariant() switch
    {
        "completed" or "confirmed" or "scheduled" or "reviewed" => "pill--ok",
        "cancelled" or "failed" or "flagged" or "no_show" => "pill--bad",
        _ => "pill--warn"
    };
}

public record AdminOverview(int Users, int NewUsers, int Interviews, int Completed, int Score, int Cvs,
    string Points, int Maximum, IReadOnlyList<AccountRow> Newest, IReadOnlyList<AdminInterview> Recent);

public record AdminInterview(int Id, string Title, string Candidate, string Type, string Status,
    decimal? Score, DateTime Created, bool HasReport, bool CanRegenerate = false);

public record AdminOption(int Id, string Type, string Value, string Name, string? Description, int SortOrder,
    bool Active, string? Direction);

public record AdminQuestion(int Id, string Text, string? Category, string? Type, string? Difficulty,
    bool Active, string? Hint, string? Seniority, string? Language, int? Limit, string? Tags, string? Notes);

public record AdminCriterion(int Id, string Name, string? Description, decimal Weight, bool Active);
public record AdminSchedule(int Id, string Kind, string Title, string Participant, string Host,
    DateTime Date, DateTime? Ends, string Status, string? Details);
public record AdminDocument(int Id, string Kind, string Title, string Owner, DateTime Uploaded,
    string Status, string? Text, string? FileUrl)
{
    public string Type => Kind == "cv" ? "CV" : "Job description";
}

public record AdminContent(int Id, string Key, string Title, string Body, bool Published, int Order,
    string? Link, string? DisplayType);

public record AdminNotification(int Id, string Title, string Message, string? Url, bool Read, DateTime Created);

public record AdminReport(AdminInterview Interview, string? Summary, string? Strengths, string? Improvements,
    string? Recommendations, IReadOnlyList<AdminReportScore> Scores, IReadOnlyList<AdminReportAnswer> Answers, string? AiModel,
    string? LanguageId = null, InterviewCommunicationReview? Communication = null)
{
    public static IReadOnlyList<string> Lines(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return System.Text.Json.JsonSerializer.Deserialize<string[]>(json) ?? []; }
        catch (System.Text.Json.JsonException) { return []; }
    }
}
public record AdminReportScore(string Name, decimal Score, string? Feedback);
public record AdminReportAnswer(string Question, string? Answer, decimal? Score, string? Feedback, int? RecordingId,
    string? Situation, string? Task, string? Action, string? Result, string? Transcript, string? Evidence)
{
    public bool HasStarEvidence => Situation is not null || Task is not null || Action is not null || Result is not null;
    public string? ReviewText => string.IsNullOrWhiteSpace(Answer) ? Transcript : Answer;

    public AdminReportAnswer WithStarEvidence(string interviewType, bool includeUnprompted = false)
    {
        if ((!includeUnprompted && !InterviewStar.Applies(interviewType, Question) && !HasStarEvidence) ||
            string.IsNullOrWhiteSpace(ReviewText) || (Situation is not null && Task is not null && Action is not null && Result is not null))
            return this;
        var evidence = InterviewStar.Extract(ReviewText);
        return this with
        {
            Situation = Situation ?? evidence.Situation, Task = Task ?? evidence.Task,
            Action = Action ?? evidence.Action, Result = Result ?? evidence.Result
        };
    }
}

public record AdminHome(AdminOverview Overview, IReadOnlyList<AdminOption> Options, IReadOnlyList<AdminCriterion> Criteria,
    IReadOnlyList<AdminSchedule> Schedules, IReadOnlyList<AdminDocument> Documents, IReadOnlyList<AdminContent> Content,
    AdminSettings Settings, IReadOnlyList<AdminQuickAction> QuickActions, AdminDashboard Dashboard);

public record AdminQuickAction(string Title, string Url, string Summary, string Action);

public record AdminDashboard(string Range,string Type,string Status,string Search,int Count,int Completed,int Open,int Closed,
    int Page,int Pages,IReadOnlyList<AdminInterview> Interviews,IReadOnlyList<AdminDashboardCount> Statuses,
    IReadOnlyList<AdminDashboardCount> Types,IReadOnlyList<AdminInterview> Recent,
    IReadOnlyList<AdminDashboardTrendPoint> Trend);

public record AdminDashboardCount(string Label,int Count,string Tone);
public record AdminDashboardTrendPoint(DateTime Start,DateTime End,int Created,int Completed);

public sealed class AdminSettings(Dictionary<string, string> values)
{
    public AdminSettings() : this(new Dictionary<string, string>()) { }
    public string Get(string key, string fallback = "") => values.GetValueOrDefault(key, fallback);
    public bool TryGet(string key, out string? value) => values.TryGetValue(key, out value);
    public bool On(string key, bool fallback = false) => Get(key, fallback ? "on" : "") == "on";
}

public record AdminQuestions(IReadOnlyList<AdminQuestion> Bank, IReadOnlyList<AdminOption> Options,
    AdminSettings Settings, IReadOnlyList<AdminQuestion> Preview);

public record AdminConfiguration<T>(IReadOnlyList<T> Items, AdminSettings Settings);
