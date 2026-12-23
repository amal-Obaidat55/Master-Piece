namespace SpeakUp.Models;

public sealed class PracticeDefaults(AdminSettings general, AdminSettings platform, AdminSettings schedule)
{
    public const int MaximumQuestions = 40;
    public const int MinimumQuestions = 5;
    public static bool SupportsInterviewType(string? value) => value is "general" or "technical" or "behavioral" or "job_specific";
    public static bool IsPracticeOption(AdminOption option) => option.Active &&
        (option.Type != "interview_type" || SupportsInterviewType(option.Value)) &&
        (option.Type != "language" || option.Value is "en" or "ar");
    public static bool IsBankCategory(AdminOption option) => option.Active && option.Type == "interview_type" && SupportsInterviewType(option.Value);

    public static string BankCategory(AdminSettings platform, IEnumerable<AdminOption> options)
    {
        var selected = platform.Get("fallback-bank", "general") switch
        {
            "General interview" => "general",
            "Technical interview" => "technical",
            "Behavioral interview" => "behavioral",
            var value => value
        };
        return options.Any(option => IsBankCategory(option) && option.Value == selected) ? selected : "";
    }
    public int MinQuestions => CvAnalysisPolicy.ReadLimit(general, "questionsMin", MinimumQuestions, MinimumQuestions, MaximumQuestions);
    public int MaxQuestions => CvAnalysisPolicy.ReadLimit(general, "questionsMax", Math.Max(MinQuestions, 20), MinQuestions, MaximumQuestions);
    public int MinDuration => CvAnalysisPolicy.ReadLimit(general, "durationMin2", 5, 1, 240);
    public int MaxDuration => CvAnalysisPolicy.ReadLimit(general, "durationMax", Math.Max(MinDuration, 60), MinDuration, 240);
    public int QuestionCount => CvAnalysisPolicy.ReadLimit(platform, "question-count",
        CvAnalysisPolicy.ReadLimit(general, "questionCount", Math.Clamp(5, MinQuestions, MaxQuestions), MinQuestions, MaxQuestions),
        MinQuestions, MaxQuestions);
    public int Duration => CvAnalysisPolicy.ReadLimit(schedule, "session-length",
        CvAnalysisPolicy.ReadLimit(general, "durationMin", Math.Clamp(15, MinDuration, MaxDuration), MinDuration, MaxDuration),
        MinDuration, MaxDuration);
    public string Language(string preference) => platform.Get("default-language") switch
    {
        "English" => "en",
        "Arabic" => "ar",
        "Match user's language" => preference,
        _ => general.Get("languageId", preference)
    };
}
