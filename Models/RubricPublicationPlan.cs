namespace SpeakUp.Models;

public sealed record RubricPublicationPlan(AdminCriterion[] Items, int[] RetainedExistingIds)
{
    public static RubricPublicationPlan Create(IEnumerable<AdminCriterion> source)
    {
        var items = source.ToArray();
        if (items.Length == 0 || items.Where(item => item.Active).Sum(item => item.Weight) != 100 ||
            items.Any(item => item.Id == 0 || item.Weight is < 0 or > 100) ||
            items.Select(item => item.Id).Distinct().Count() != items.Length ||
            items.Select(item => item.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != items.Length)
            throw new InvalidOperationException("The active rubric must have distinct criteria and total 100%.");
        return new(items, items.Where(item => item.Id > 0).Select(item => item.Id).ToArray());
    }

    public int[] RemovedExistingIds(IEnumerable<int> liveIds)
    {
        var live = liveIds.ToHashSet();
        if (RetainedExistingIds.Any(id => !live.Contains(id)))
            throw new InvalidOperationException("The rubric changed. Refresh and review it again.");
        return live.Except(RetainedExistingIds).ToArray();
    }
}
