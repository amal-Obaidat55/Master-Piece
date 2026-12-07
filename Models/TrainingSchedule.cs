namespace SpeakUp.Models;

public record TrainingVideo(string Title, string Url, string? Guide = null);

public static class TrainingSchedule
{
    public static DateTime Today => CalendarDate(DateTimeOffset.UtcNow);
    public static DateTime CalendarDate(DateTimeOffset instant) => TimeZoneInfo.ConvertTimeBySystemTimeZoneId(instant, "Asia/Amman").Date;

    public static DateTime DueDate(DateTime? interview, int index, int count, int fallback)
    {
        var today = Today;
        if (interview is null) return today.AddDays(Math.Clamp(fallback, 0, 14));
        var days = Math.Max(0, (interview.Value.Date - today).Days - 1);
        return today.AddDays(count <= 1 ? 0 : index * days / (count - 1));
    }

    private static readonly Dictionary<string, TrainingVideo> Videos = new(StringComparer.OrdinalIgnoreCase)
    {
        ["star"] = new("Answering with STAR · Microsoft", "https://www.youtube.com/watch?v=6dG7PKiygCU",
            "https://careers.microsoft.com/v2/global/en/hiring-tips/interview-tips"),
        ["technical"] = new("Technical interviews · Microsoft", "https://www.youtube.com/watch?v=8Myx-vy0csM",
            "https://careers.microsoft.com/v2/global/en/hiring-tips/technical-interviewing.html"),
        ["delivery"] = new("Virtual interview tips · CareerOneStop", "https://www.youtube.com/watch?v=JmtnrQPl-N0",
            "https://cloudfront.careeronestop.org/JobSearch/Interview/virtual-interviews.aspx"),
        ["language-en"] = new("Keeping a conversation going · British Council",
            "https://learnenglish.britishcouncil.org/free-resources/speaking/b1/keeping-conversation-going"),
        ["language-en-advanced"] = new("Giving advice · British Council",
            "https://learnenglish.britishcouncil.org/free-resources/speaking/b2/giving-advice"),
        ["delivery-en"] = new("Sentence stress practice · VOA Learning English",
            "https://learningenglish.voanews.com/a/lets-learn-english-lesson-38-pronciation-practice/3616502.html")
    };

    private static readonly Dictionary<string, TrainingVideo> ArabicVideos = new(StringComparer.OrdinalIgnoreCase)
    {
        ["star"] = new("الاستعداد للمقابلة والإجابة بطريقة STAR", "https://www.youtube.com/watch?v=fVAtH8XVC2I",
            "https://careercenter.alquds.edu/ar/pathway/11"),
        ["technical"] = new("التوظيف والمقابلات في المجال التقني · أكاديمية طويق", "https://www.youtube.com/watch?v=ZfwH7qUrgF4",
            "https://devpath.taalemy.com/courses/interview"),
        ["delivery"] = new("التحضير لمقابلة عمل وتقديم الإجابات", "https://www.youtube.com/watch?v=LqoIZE4x76E",
            "https://careercenter.alquds.edu/ar/pathway/11"),
        ["language-en"] = new("الاستعداد لمقابلة العمل والتحدث بثقة", "https://www.youtube.com/watch?v=2mep3aGkPEc",
            "https://careercenter.alquds.edu/ar/pathway/11")
    };

    public static string VideoTopic(TrainingExercise exercise, string? interviewType) =>
        VideoTopic(exercise.VideoTopic, exercise.Category, interviewType);

    internal static string VideoTopic(string? savedTopic, string? category, string? interviewType) =>
        NormalizeTopic(savedTopic) is { } topic && Videos.ContainsKey(topic) ? topic
        : category == "Language practice" ? "language-en"
        : category == "Speaking practice" ? "delivery-en"
        : interviewType == "technical" || category == "Technical" ? "technical" : "star";

    public static TrainingVideo? Video(string? topic, string? language)
    {
        var key = ResourceKey(topic, language);
        if (key is null) return null;
        return SpeakUp.Localization.UiLanguage.IsArabic(language)
            ? ArabicVideos.GetValueOrDefault(key) : Videos.GetValueOrDefault(key);
    }

    internal static string? ResourceKey(string? topic, string? language)
    {
        var key = NormalizeTopic(topic);
        return !SpeakUp.Localization.UiLanguage.IsArabic(language) ? key : key switch
        {
            "language-en-advanced" => "language-en",
            "delivery-en" => "delivery",
            _ => key
        };
    }

    private static string? NormalizeTopic(string? topic) => topic?.Trim().ToLowerInvariant() switch
    {
        "language-ar" => "language-en",
        "delivery-ar" => "delivery-en",
        var key => key
    };
}
