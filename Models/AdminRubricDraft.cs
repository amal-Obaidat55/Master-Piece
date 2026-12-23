using System.Text.Json;

namespace SpeakUp.Models;

public partial class AdminStore
{
    public List<AdminCriterion> DraftCriteria()
    {
        var saved = Content("config:rubric-items").FirstOrDefault(item => item.Key == "config:rubric-items");
        return saved is null ? Criteria() : JsonSerializer.Deserialize<List<AdminCriterion>>(saved.Body) ?? Criteria();
    }

    public bool SaveDraftCriterion(AdminCriterion item, int user)
    {
        var draft = DraftCriteria();
        if (draft.Any(existing => existing.Id != item.Id && existing.Name.Equals(item.Name, StringComparison.OrdinalIgnoreCase)) ||
            Criteria().Any(existing => existing.Id != item.Id && existing.Name.Equals(item.Name, StringComparison.OrdinalIgnoreCase))) return false;
        if (item.Id == 0)
        {
            var next = Math.Min(0, draft.Min(existing => (int?)existing.Id) ?? 0) - 1;
            draft.Add(item with { Id = next });
        }
        else
        {
            var index = draft.FindIndex(existing => existing.Id == item.Id);
            if (index < 0) return false;
            draft[index] = item;
        }
        SetContent("admin", "config:rubric-items", "Rubric draft items", JsonSerializer.Serialize(draft), true, user);
        return true;
    }

    public bool DeleteDraftCriterion(int id, int user)
    {
        var draft = DraftCriteria();
        if (draft.RemoveAll(item => item.Id == id) != 1) return false;
        SetContent("admin", "config:rubric-items", "Rubric draft items", JsonSerializer.Serialize(draft), true, user);
        return true;
    }
}
