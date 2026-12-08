using System.ComponentModel.DataAnnotations;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text.Json;
using MailKit.Security;
using Microsoft.AspNetCore.DataProtection;
using MimeKit;
using SmtpTransport = MailKit.Net.Smtp.SmtpClient;

namespace SpeakUp.Models;

public sealed class EmailDeliveryForm
{
    [StringLength(253)] public string? Host { get; set; }
    [Range(1, 65535)] public int Port { get; set; } = 587;
    [StringLength(254)] public string? Username { get; set; }
    [StringLength(512)] public string? Password { get; set; }
    [EmailAddress, StringLength(254)] public string? FromEmail { get; set; }
    [StringLength(80)] public string? FromName { get; set; }
    [StringLength(300)] public string? SiteUrl { get; set; }
}

public sealed record EmailVerification(int UserId, string Email, DateTime SentAt);
public sealed record PasswordResetVerification(int UserId, string Email, DateTime SentAt);
public enum EmailSendResult { Sent, SettingsUnavailable, AuthenticationFailed, TimedOut, ConnectionFailed, Rejected, Interrupted }
public sealed record EmailRecipientDelivery(EmailSendResult Result, bool Unconfirmed = false);
public sealed record EmailDeliverySettings(bool Enabled, bool Configured, string Host, int Port, string Username,
    bool HasPassword, string FromEmail, string FromName, string SiteUrl)
{
    public bool Ready => Enabled && Configured;
}

public sealed class SiteEmail(AdminStore store, IDataProtectionProvider protection, ILogger<SiteEmail> logger)
{
    private const string Scope = "email-delivery";
    private readonly IDataProtector credentials = protection.CreateProtector("SpeakUp.EmailDelivery.Password.v1");
    private readonly ITimeLimitedDataProtector links = protection.CreateProtector("SpeakUp.VerifyEmail.v1").ToTimeLimitedDataProtector();
    private readonly ITimeLimitedDataProtector resetLinks = protection.CreateProtector("SpeakUp.ResetPassword.v1").ToTimeLimitedDataProtector();

    public EmailDeliverySettings Settings()
    {
        var (form, enabled, password) = ReadSettings();
        return new(enabled, IsConfigured(form, password), form.Host ?? "", form.Port, form.Username ?? "",
            password is not null, form.FromEmail ?? "", form.FromName ?? "SpeakUp", form.SiteUrl ?? "");
    }

    public bool Save(EmailDeliveryForm form, int user)
    {
        form.Host = form.Host?.Trim();
        form.Username = form.Username?.Trim();
        form.FromEmail = form.FromEmail?.Trim();
        form.FromName = form.FromName?.Trim();
        form.SiteUrl = form.SiteUrl?.Trim().TrimEnd('/');
        var saved = store.Settings(Scope);
        var storedPassword = saved.Get("password");
        var current = ReadPassword(storedPassword);
        var password = string.IsNullOrEmpty(form.Password) ? current : form.Password;
        if (!IsConfigured(form, password)) return false;
        store.SetSettings(Scope, new()
        {
            ["enabled"] = saved.On("enabled") ? "on" : "off",
            ["host"] = form.Host ?? "", ["port"] = form.Port.ToString(), ["username"] = form.Username ?? "",
            ["password"] = password is null ? "" : string.IsNullOrEmpty(form.Password) ? storedPassword : credentials.Protect(password),
            ["from-email"] = form.FromEmail ?? "", ["from-name"] = form.FromName ?? "",
            ["site-url"] = form.SiteUrl ?? ""
        }, user);
        return true;
    }

    public bool SetEnabled(bool enabled, int user) =>
        (!enabled || Settings().Configured) && store.SetEmailDeliveryEnabled(enabled, user);

    public string VerificationToken(Account account, DateTime sentAt) =>
        links.Protect(JsonSerializer.Serialize(new EmailVerification(account.Id, account.Email, sentAt)), TimeSpan.FromHours(24));

    public EmailVerification? ReadVerification(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 2048) return null;
        try { return JsonSerializer.Deserialize<EmailVerification>(links.Unprotect(token)); }
        catch (Exception error) when (error is CryptographicException or FormatException or JsonException) { return null; }
    }

    public string PasswordResetToken(Account account, DateTime sentAt) =>
        resetLinks.Protect(JsonSerializer.Serialize(new PasswordResetVerification(account.Id, account.Email, sentAt)), TimeSpan.FromHours(1));

    public PasswordResetVerification? ReadPasswordReset(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 2048) return null;
        try { return JsonSerializer.Deserialize<PasswordResetVerification>(resetLinks.Unprotect(token)); }
        catch (Exception error) when (error is CryptographicException or FormatException or JsonException) { return null; }
    }

    public async Task<bool> Send(string recipient, string subject, string body, CancellationToken token) =>
        (await SendMany([recipient], subject, body, token))[0].Result == EmailSendResult.Sent;

    public async Task<bool> SendHtml(string recipient, string subject, string text, string html, CancellationToken token) =>
        (await SendCore([recipient], subject, text, token, htmlBody: html))[0].Result == EmailSendResult.Sent;

    public async Task<EmailSendResult> SendHtmlResult(string recipient, string subject, string text, string html, CancellationToken token) =>
        (await SendCore([recipient], subject, text, token, htmlBody: html))[0].Result;

    public async Task<EmailSendResult> SendTest(string recipient, CancellationToken token) =>
        (await SendCore([recipient], "SpeakUp test email", "SpeakUp sent this message using the saved SMTP settings.",
            token, requireEnabled: false))[0].Result;

    public Task<IReadOnlyList<EmailRecipientDelivery>> SendMany(IReadOnlyList<string> recipients, string subject, string body,
        CancellationToken token, Action<int, EmailRecipientDelivery>? onResult = null) =>
        SendCore(recipients, subject, body, token, onResult);

    private async Task<IReadOnlyList<EmailRecipientDelivery>> SendCore(IReadOnlyList<string> recipients, string subject, string body,
        CancellationToken token, Action<int, EmailRecipientDelivery>? onResult = null, string? htmlBody = null, bool requireEnabled = true)
    {
        var results = new List<EmailRecipientDelivery>(recipients.Count);
        if (recipients.Count == 0) return results;
        var (form, enabled, password) = ReadSettings();
        if ((requireEnabled && !enabled) || !IsConfigured(form, password))
            return FillRemaining(EmailSendResult.SettingsUnavailable);
        using var client = new SmtpTransport();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        var transmitting = false;
        try
        {
            var security = form.Port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;
            await client.ConnectAsync(form.Host!, form.Port, security, deadline.Token);
            if (!string.IsNullOrWhiteSpace(form.Username))
                await client.AuthenticateAsync(form.Username, password!, deadline.Token);
            foreach (var recipient in recipients)
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(15));
                var content = new BodyBuilder { TextBody = body, HtmlBody = htmlBody };
                using var message = new MimeMessage { Subject = subject, Body = content.ToMessageBody() };
                message.From.Add(new MailboxAddress(string.IsNullOrWhiteSpace(form.FromName) ? "SpeakUp" : form.FromName, form.FromEmail!));
                if (!MailboxAddress.TryParse(recipient, out var address))
                {
                    Record(new(EmailSendResult.Rejected));
                    continue;
                }
                message.To.Add(address);
                transmitting = true;
                try
                {
                    var result = await client.SendAsync(FormatOptions.Default, new MailKit.Net.Smtp.SmtpSendRequest(message), deadline.Token);
                    Record(new(result.AcceptedRecipients.Count > 0 ? EmailSendResult.Sent : EmailSendResult.Rejected));
                }
                catch (MailKit.Net.Smtp.SmtpCommandException) when (client.IsConnected)
                {
                    Record(new(EmailSendResult.Rejected));
                }
                transmitting = false;
                if (!client.IsConnected) return FillRemaining(EmailSendResult.ConnectionFailed);
            }
            return results;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            logger.LogWarning("SMTP delivery timed out.");
            return FillRemaining(EmailSendResult.TimedOut, transmitting);
        }
        catch (OperationCanceledException) when (onResult is not null)
        {
            return FillRemaining(EmailSendResult.Interrupted, transmitting);
        }
        catch (MailKit.Security.AuthenticationException)
        {
            logger.LogWarning("SMTP authentication failed.");
            return FillRemaining(EmailSendResult.AuthenticationFailed);
        }
        catch (Exception error) when (error is IOException or System.Net.Sockets.SocketException or SslHandshakeException or NotSupportedException)
        {
            logger.LogWarning("SMTP connection failed ({ErrorType}).", error.GetType().Name);
            return FillRemaining(EmailSendResult.ConnectionFailed, transmitting);
        }
        catch (Exception error) when (error is MailKit.Net.Smtp.SmtpCommandException or ParseException or ArgumentException)
        {
            logger.LogWarning("SMTP delivery failed ({ErrorType}).", error.GetType().Name);
            return FillRemaining(EmailSendResult.Rejected);
        }

        IReadOnlyList<EmailRecipientDelivery> FillRemaining(EmailSendResult result, bool unconfirmed = false)
        {
            if (unconfirmed && results.Count < recipients.Count) Record(new(result, Unconfirmed: true));
            while (results.Count < recipients.Count) Record(new(result));
            return results;
        }

        void Record(EmailRecipientDelivery result)
        {
            onResult?.Invoke(results.Count, result);
            results.Add(result);
        }
    }

    private (EmailDeliveryForm Form, bool Enabled, string? Password) ReadSettings()
    {
        var saved = store.Settings(Scope);
        return (new EmailDeliveryForm
        {
            Host = saved.Get("host"),
            Port = int.TryParse(saved.Get("port"), out var port) ? port : 587,
            Username = saved.Get("username"), FromEmail = saved.Get("from-email"),
            FromName = saved.Get("from-name", "SpeakUp"), SiteUrl = saved.Get("site-url")
        }, saved.On("enabled"), ReadPassword(saved.Get("password")));
    }

    private string? ReadPassword(string protectedPassword)
    {
        if (protectedPassword.Length == 0) return null;
        try { return credentials.Unprotect(protectedPassword); }
        catch (Exception error) when (error is CryptographicException or FormatException) { return null; }
    }

    private static bool IsConfigured(EmailDeliveryForm form, string? password) =>
        !string.IsNullOrWhiteSpace(form.Host) && Uri.CheckHostName(form.Host) != UriHostNameType.Unknown &&
        form.Port is >= 1 and <= 65535 &&
        (string.IsNullOrWhiteSpace(form.Username) || !string.IsNullOrEmpty(password)) &&
        MailAddress.TryCreate(form.FromEmail, out var sender) && sender.Address == form.FromEmail &&
        Uri.TryCreate(form.SiteUrl, UriKind.Absolute, out var origin) &&
        (origin.Scheme == Uri.UriSchemeHttps || origin.Scheme == Uri.UriSchemeHttp && origin.IsLoopback) &&
        origin.UserInfo.Length == 0 && origin.AbsolutePath == "/" && origin.Query.Length == 0 && origin.Fragment.Length == 0;
}
