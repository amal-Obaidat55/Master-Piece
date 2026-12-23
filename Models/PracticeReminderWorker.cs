namespace SpeakUp.Models;

public sealed class PracticeReminderWorker(IServiceScopeFactory scopes, ILogger<PracticeReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var seeker = scope.ServiceProvider.GetRequiredService<JobSeekerStore>();
                var practiceEnabled = scope.ServiceProvider.GetRequiredService<AdminStore>()
                    .Settings("schedule").On("reminder", true);
                foreach (var user in seeker.DueReminderUsers(practiceEnabled))
                {
                    if (stoppingToken.IsCancellationRequested) return;
                    seeker.Reminders(user, practiceEnabled);
                }
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(error, "Practice reminder cycle failed; the next cycle will retry.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
