namespace SpeakUp.Models;

public sealed record CandidateAction(string Label, string Subject, string Url, DateTime? Day, DateTime? StartsUtc, string Icon, int Priority);

public static class CandidateToday
{
    public static CandidateAction[] Build(DateTime today, DateTime nowUtc, IReadOnlyList<HiringInterview> interviews,
        IReadOnlyList<ApplicationFollowUp> followUps, IReadOnlyList<TrainingItem> training, IReadOnlyList<PracticeRow> practices)
    {
        var actions = new List<CandidateAction>();
        foreach (var interview in interviews.Where(item => item.Starts > nowUtc && item.Status is "pending" or "confirmed"))
        {
            var day = LocalDay(interview.Starts);
            var pending = interview.Status == "pending";
            if (!pending && day > today.AddDays(3)) continue;
            actions.Add(new(pending ? "Respond to an interview invitation" : "Prepare for your interview", interview.Job,
                CandidateApplication.Link(interview.ApplicationId) + $"#hiring-interview-{interview.Id}", day, interview.Starts,
                "i-calendar", pending || day <= today.AddDays(1) ? 0 : 2));
        }

        foreach (var followUp in followUps)
            actions.Add(new("Follow up on an application", followUp.Role, CandidateApplication.Link(followUp.Id) + "#follow-up",
                followUp.Due.Date, null, "i-check-circle", followUp.Due.Date <= today ? 1 : 3));

        foreach (var task in training.Where(item => item.Status != "completed" && (item.Due is null || item.Due <= today.AddDays(7))))
            actions.Add(new("Complete a training task", task.Title, $"/JobSeeker/AiTrainingPlan?interview={task.InterviewId}#training-task-{task.Id}",
                task.Due?.Date, null, "i-bolt", task.Due?.Date <= today ? 1 : 4));

        foreach (var practice in practices.Where(item => item.Status == "scheduled" && item.Scheduled > nowUtc))
        {
            var starts = practice.Scheduled!.Value;
            var day = LocalDay(starts);
            if (day > today.AddDays(3)) continue;
            actions.Add(new("Get ready for practice", practice.Title, $"/JobSeeker/History#interview-{practice.Id}", day, starts,
                "i-mic", day <= today ? 1 : 3));
        }

        return actions.OrderBy(item => item.Priority).ThenBy(item => item.Day ?? DateTime.MaxValue)
            .ThenBy(item => item.StartsUtc ?? DateTime.MaxValue).Take(3).ToArray();
    }

    private static DateTime LocalDay(DateTime utc) => TrainingSchedule.CalendarDate(DateTime.SpecifyKind(utc, DateTimeKind.Utc));
}
