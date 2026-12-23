using System.Net;
namespace SpeakUp.Models;

public sealed class NotificationEmailDelivery(Database database, SiteEmail email)
{
    public async Task<EmailSendResult?> Resend(int notificationId, int userId, CancellationToken token)
    {
        if (!email.Settings().Ready) return EmailSendResult.SettingsUnavailable;
        using var connection = database.Open();
        using var claim = Database.Command(connection, """
            UPDATE dbo.NotificationEmailQueue SET DeliveryState=N'sending',UpdatedAt=SYSUTCDATETIME(),Attempts=0
            WHERE NotificationId=@id AND UserId=@user AND
                (DeliveryState<>N'sending' OR UpdatedAt<DATEADD(minute,-3,SYSUTCDATETIME()))
            """, ("@id", notificationId), ("@user", userId));
        if (claim.ExecuteNonQuery() != 1) return null;
        return await DeliverClaimed(notificationId, userId, token);
    }

    public async Task<EmailSendResult?> DeliverClaimed(int notificationId, int userId, CancellationToken token)
    {
        using var connection = database.Open();
        var notice = LoadNotice(connection, notificationId, userId);
        if (notice is null)
        {
            using var skip = Database.Command(connection, "UPDATE dbo.NotificationEmailQueue SET DeliveryState=N'skipped',LastError=N'InactiveOrUnconfirmed',UpdatedAt=SYSUTCDATETIME() WHERE NotificationId=@id AND DeliveryState=N'sending'", ("@id", notificationId));
            skip.ExecuteNonQuery();
            return null;
        }
        var settings = email.Settings();
        string? link = null;
        if (LegacyRoutes.SavedLink(notice.Value.Url) is { } path && path.StartsWith("/") && !path.StartsWith("//")) link = settings.SiteUrl + path;
        var subject = $"SpeakUp: {notice.Value.Title}";
        var plain = $"{notice.Value.Title}\n\n{notice.Value.Message}" + (link is null ? "" : $"\n\n{link}");
            var html = $"""<!doctype html><html><body style="margin:0;background:#f3f5fb;font-family:Arial,sans-serif;color:#18213b"><table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="padding:36px 12px;background:#f3f5fb"><tr><td align="center"><table role="presentation" width="560" cellspacing="0" cellpadding="0" style="max-width:560px;width:100%;background:#fff;border-radius:22px;overflow:hidden"><tr><td style="padding:24px 32px;background:#182b70;color:#fff"><span style="display:inline-block;padding:8px 10px;border-radius:10px;background:#ffd93d;color:#18213b;font-weight:bold">✦</span><span style="padding-left:10px;font-size:20px;font-weight:bold">SpeakUp</span></td></tr><tr><td style="padding:34px 32px"><p style="margin:0 0 12px;color:#52617d">You have a new notification</p><h1 style="margin:0 0 14px;font-size:25px;color:#182b70">{WebUtility.HtmlEncode(notice.Value.Title)}</h1><p style="margin:0;color:#52617d;line-height:1.7;white-space:pre-line">{WebUtility.HtmlEncode(notice.Value.Message)}</p>{(link is null ? "" : $"<p style=\"margin:26px 0 0\"><a href=\"{WebUtility.HtmlEncode(link)}\" style=\"display:inline-block;padding:13px 20px;border-radius:12px;background:#ffd93d;color:#18213b;font-weight:bold;text-decoration:none\">Open SpeakUp</a></p>")}</td></tr><tr><td style="padding:18px 32px;background:#f9faff;color:#8891a5;font-size:12px">SpeakUp · Practice until it feels easy.</td></tr></table></td></tr></table></body></html>""";
        var outcome = settings.Ready ? await email.SendHtmlResult(notice.Value.Email, subject, plain, html, token) : EmailSendResult.SettingsUnavailable;
        using var mark = Database.Command(connection, """
            UPDATE dbo.NotificationEmailQueue SET
                DeliveryState=CASE WHEN @sent=1 THEN N'done' WHEN Attempts>=4 THEN N'failed' ELSE N'pending' END,
                Attempts=Attempts+CASE WHEN @sent=1 THEN 0 ELSE 1 END,
                AcceptedAt=CASE WHEN @sent=1 THEN SYSUTCDATETIME() ELSE AcceptedAt END,
                LastError=CASE WHEN @sent=1 THEN NULL ELSE @error END,
                NextAttemptAt=DATEADD(minute,CASE Attempts WHEN 0 THEN 1 WHEN 1 THEN 5 WHEN 2 THEN 30 ELSE 120 END,SYSUTCDATETIME()),
                UpdatedAt=SYSUTCDATETIME()
            WHERE NotificationId=@id AND DeliveryState=N'sending'
            """, ("@sent", outcome == EmailSendResult.Sent), ("@error", outcome.ToString()), ("@id", notificationId));
        mark.ExecuteNonQuery();
        return outcome;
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

}
