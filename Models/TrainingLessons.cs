namespace SpeakUp.Models;

public static class TrainingLessons
{
    // Connected lessons share a single card and assessment. Keep the original rows and evidence intact.
    // Never combine separate interview plans or languages, even if their lessons have the same URL.
    public static List<TrainingItem> Group(IEnumerable<TrainingItem> tasks)
    {
        var result = new List<TrainingItem>();
        foreach (var plan in tasks.GroupBy(item => (item.InterviewId, item.Language, InterviewSkill: LearningResources.IsInterviewTraining(item))))
        {
            var remaining = plan.OrderBy(item => item.Id).ToList();
            while (remaining.Count > 0)
            {
                var members = new List<TrainingItem> { remaining[0] };
                remaining.RemoveAt(0);
                var urls = Sources(members[0]);
                bool changed;
                do
                {
                    changed = false;
                    for (var index = remaining.Count - 1; index >= 0; index--)
                    {
                        var candidate = Sources(remaining[index]);
                        if (!urls.Overlaps(candidate)) continue;
                        members.Add(remaining[index]);
                        urls.UnionWith(candidate);
                        remaining.RemoveAt(index);
                        changed = true;
                    }
                } while (changed);
                members = members.OrderBy(item => item.Id).ToList();
                var first = members[0];
                if (members.Count == 1) { result.Add(first); continue; }
                var topics = members.SelectMany(LearningResources.ForTaskTopics).DistinctBy(topic => topic.Url).ToArray();
                result.Add(first with
                {
                    Title = string.Join(" / ", topics.Select(topic => topic.Title.Split('·')[0].Trim())),
                    Description = string.Join("\n\n", members.Select(item => $"{item.Title}\n{item.Description}")),
                    Status = members.All(item => item.Status == "completed") ? "completed" :
                        members.Any(item => item.Status != "not_started") ? "in_progress" : "not_started",
                    Due = members.Min(item => item.Due),
                    RelatedTasks = members
                });
            }
        }
        return result.OrderBy(item => item.Due is null).ThenBy(item => item.Due).ThenBy(item => item.Id).ToList();
    }

    private static HashSet<string> Sources(TrainingItem item) => LearningResources.ForTaskTopics(item)
        .Where(topic => topic.Available).Select(topic => CanonicalUrl(topic.Url)).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static string CanonicalUrl(string url)
    {
        var uri = new Uri(url);
        return (uri.Host + uri.AbsolutePath.TrimEnd('/')).ToLowerInvariant();
    }
}
