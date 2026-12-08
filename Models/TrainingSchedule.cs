namespace SpeakUp.Models;

public record TrainingVideo(string Title, string Url, string? Guide = null, string? Language = null, string? Reason = null);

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

    public static string VideoTopic(TrainingExercise exercise, string? interviewType) =>
        LearningResources.IsKnown(exercise.VideoTopic) ? exercise.VideoTopic! :
        LearningResources.Match($"{exercise.Title} {exercise.Description}")?.Id ?? "unmapped";

    internal static string VideoTopic(string? savedTopic, string? category, string? interviewType) =>
        savedTopic is "language-ar" or "delivery-ar" or "delivery-en" ? "delivery" :
        savedTopic is "language-en-advanced" ? "language-en" : savedTopic ?? "unmapped";

    public static TrainingVideo? Video(string? topic, string? language) =>
        LearningResources.ById(topic) is { Available: true } source ? LearningResources.Resource(source, language) : null;
}
