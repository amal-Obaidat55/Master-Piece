using Microsoft.Extensions.DependencyInjection;

namespace SpeakUp.Models;

public sealed class NotificationEmailWorker(IServiceScopeFactory scopes, ILogger<NotificationEmailWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(20));
        do
        {
            try { await DeliverBatch(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception error) { logger.LogWarning(error, "Notification email delivery pass failed."); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task DeliverBatch(CancellationToken token)
    {
        using var scope = scopes.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<Database>();
        var email = scope.ServiceProvider.GetRequiredService<SiteEmail>();
        // Keep queued notifications pending while delivery is disabled or not configured.
        // Otherwise the retry limit would discard them before SMTP is available again.
        if (!email.Settings().Ready) return;
        using var connection = database.Open();
        using var claim = Database.Command(connection, """
            ;WITH nextEmails AS (
                SELECT TOP (20) q.NotificationId,q.UserId
                FROM dbo.NotificationEmailQueue q WITH (UPDLOCK,READPAST,ROWLOCK)
                WHERE (q.DeliveryState=N'pending' AND q.NextAttemptAt<=SYSUTCDATETIME())
                   OR (q.DeliveryState=N'sending' AND q.UpdatedAt<=DATEADD(minute,-3,SYSUTCDATETIME()))
                ORDER BY q.NextAttemptAt,q.NotificationId
            )
            UPDATE q SET DeliveryState=N'sending',UpdatedAt=SYSUTCDATETIME()
            OUTPUT inserted.NotificationId,inserted.UserId
            FROM dbo.NotificationEmailQueue q JOIN nextEmails n ON n.NotificationId=q.NotificationId
            """);
        var claimed = new List<(int NotificationId, int UserId)>();
        using (var reader = await claim.ExecuteReaderAsync(token))
            while (await reader.ReadAsync(token)) claimed.Add((reader.GetInt32(0), reader.GetInt32(1)));
        var delivery = scope.ServiceProvider.GetRequiredService<NotificationEmailDelivery>();
        foreach (var (notificationId, userId) in claimed)
            await delivery.DeliverClaimed(notificationId, userId, token);
    }
}
