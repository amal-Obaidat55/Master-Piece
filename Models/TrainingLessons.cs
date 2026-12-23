namespace SpeakUp.Models;

public static class TrainingLessons
{
    // A shared reference is not a shared learning objective. Each saved task owns
    // its lesson, assessment, cache identity and completion status.
    public static List<TrainingItem> Separate(IEnumerable<TrainingItem> tasks) => tasks
        .SelectMany(item => item.RelatedTasks is { Count: > 0 } ? Separate(item.RelatedTasks) : new List<TrainingItem> { item })
        .OrderBy(item => item.Due is null).ThenBy(item => item.Due).ThenBy(item => item.Id).ToList();

    public static string CanonicalUrl(string url)
    {
        var uri = new Uri(url);
        return (uri.Host + uri.AbsolutePath.TrimEnd('/')).ToLowerInvariant();
    }
}
