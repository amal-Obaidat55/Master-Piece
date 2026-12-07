using System.Net;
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
        foreach (var (notificationId, userId) in claimed)
        {
            var notice = LoadNotice(connection, notificationId, userId);
            if (notice is null) { Mark(connection, notificationId, sent: true); continue; }
            var settings = email.Settings();
            string? link = null;
            if (!string.IsNullOrWhiteSpace(notice.Value.Url) && notice.Value.Url.StartsWith("/", StringComparison.Ordinal)
                && !notice.Value.Url.StartsWith("//", StringComparison.Ordinal))
                link = settings.SiteUrl + notice.Value.Url;
            var subject = $"SpeakUp: {notice.Value.Title}";
            var plain = $"{notice.Value.Title}\n\n{notice.Value.Message}" + (link is null ? "" : $"\n\n{link}");
            var html = $"""<!doctype html><html><body style="margin:0;background:#f3f5fb;font-family:Arial,sans-serif;color:#18213b"><table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="padding:36px 12px;background:#f3f5fb"><tr><td align="center"><table role="presentation" width="560" cellspacing="0" cellpadding="0" style="max-width:560px;width:100%;background:#fff;border-radius:22px;overflow:hidden"><tr><td style="padding:24px 32px;background:#182b70;color:#fff"><span style="display:inline-block;padding:8px 10px;border-radius:10px;background:#ffd93d;color:#18213b;font-weight:bold">✦</span><span style="padding-left:10px;font-size:20px;font-weight:bold">SpeakUp</span></td></tr><tr><td style="padding:34px 32px"><p style="margin:0 0 12px;color:#52617d">You have a new notification</p><h1 style="margin:0 0 14px;font-size:25px;color:#182b70">{WebUtility.HtmlEncode(notice.Value.Title)}</h1><p style="margin:0;color:#52617d;line-height:1.7;white-space:pre-line">{WebUtility.HtmlEncode(notice.Value.Message)}</p>{(link is null ? "" : $"<p style=\"margin:26px 0 0\"><a href=\"{WebUtility.HtmlEncode(link)}\" style=\"display:inline-block;padding:13px 20px;border-radius:12px;background:#ffd93d;color:#18213b;font-weight:bold;text-decoration:none\">Open SpeakUp</a></p>")}</td></tr><tr><td style="padding:18px 32px;background:#f9faff;color:#8891a5;font-size:12px">SpeakUp · Practice until it feels easy.</td></tr></table></td></tr></table></body></html>""";
            var sent = settings.Ready && await email.SendHtml(notice.Value.Email, subject, plain, html, token);
            Mark(connection, notificationId, sent);
        }
    }

    private static (string Email, string Title, string Message, string? Url)? LoadNotice(Microsoft.Data.SqlClient.SqlConnection connection, int notification, int user)
    {
        using var command = Database.Command(connection, """
            SELECT u.Email,n.Title,n.Message,n.TargetUrl FROM dbo.Notifications n
            JOIN dbo.Users u ON u.UserId=n.UserId
            WHERE n.NotificationId=@notification AND n.UserId=@user AND u.IsActive=1
              AND (u.EmailConfirmationRequired=0 OR u.EmailConfirmedAt IS NOT NULL)
            """, ("@notification", notification), ("@user", user));
        using var reader = command.ExecuteReader();
        return reader.Read() ? (reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3)) : null;
    }

    private static void Mark(Microsoft.Data.SqlClient.SqlConnection connection, int id, bool sent)
    {
        using var command = Database.Command(connection, """
            UPDATE dbo.NotificationEmailQueue SET
                DeliveryState=CASE WHEN @sent=1 OR Attempts>=4 THEN N'done' ELSE N'pending' END,
                Attempts=Attempts+CASE WHEN @sent=1 THEN 0 ELSE 1 END,
                NextAttemptAt=DATEADD(minute,CASE Attempts WHEN 0 THEN 1 WHEN 1 THEN 5 WHEN 2 THEN 30 ELSE 120 END,SYSUTCDATETIME()),
                UpdatedAt=SYSUTCDATETIME()
            WHERE NotificationId=@id AND DeliveryState=N'sending'
            """, ("@sent", sent), ("@id", id));
        command.ExecuteNonQuery();
    }
}
