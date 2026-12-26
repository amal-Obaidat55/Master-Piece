using Microsoft.AspNetCore.Mvc;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

public partial class AdminController
{
    private IActionResult EmailSettingsPage(SiteEmail email, int? recipient, string? subject = null, string? body = null,
        IReadOnlySet<int>? selected = null, bool sendToAll = false, int historyPage = 1, string? historyOutcome = null)
    {
        ViewData["EmailSettings"] = email.Settings();
        var general = store.Settings("general");
        var platform = store.Settings("platform");
        ViewData["GeneralSupportEmail"] = general.Get("supportEmail");
        ViewData["GeneralSettings"] = general;
        ViewData["GeneralOptions"] = store.Options();
        ViewData["CvPolicy"] = new CvAnalysisPolicy(general, store.Settings("cv"));
        ViewData["PracticeDefaults"] = new PracticeDefaults(general, platform, store.Settings("schedule"));
        ViewData["BankCategories"] = store.Options().Where(PracticeDefaults.IsBankCategory).ToArray();
        ViewData["EmailRecipients"] = accounts.List().Where(account => account.Active).ToArray();
        ViewData["SelectedEmailRecipients"] = selected ?? (recipient.HasValue ? new HashSet<int> { recipient.Value } : new HashSet<int>());
        ViewData["EmailEveryone"] = sendToAll;
        ViewData["EmailSubject"] = subject;
        ViewData["EmailBody"] = body;
        historyPage = Math.Max(1, historyPage);
        historyOutcome = historyOutcome is "accepted" or "failed" or "unconfirmed" or "sending" ? historyOutcome : null;
        ViewData["EmailHistory"] = store.EmailHistory(historyPage, historyOutcome);
        ViewData["EmailHistoryPage"] = historyPage;
        ViewData["EmailHistoryOutcome"] = historyOutcome;
        return PageView("admin-settings", platform);
    }

    [HttpPost]
    public IActionResult SaveEmailDelivery(EmailDeliveryForm form, [FromServices] SiteEmail email)
    {
        if (!ModelState.IsValid || !email.Save(form, UserId))
            return EmailRedirect("Check the SMTP host and port, sender address, credentials, and site URL.");
        audit.TryAppend(UserId,"admin","email.settings","email_delivery","site","Email delivery settings saved.");
        return EmailRedirect("Email settings saved. Send a test email to verify delivery.");
    }

    [HttpPost]
    public IActionResult SetEmailDelivery(bool? enabled, [FromServices] SiteEmail email)
    {
        if (!ModelState.IsValid || !enabled.HasValue) return BadRequest();
        if (!email.SetEnabled(enabled.Value, UserId))
            return EmailRedirect("Save valid SMTP settings before enabling email.");
        audit.TryAppend(UserId,"admin","email.status","email_delivery","site",enabled.Value?"Email delivery enabled.":"Email delivery disabled.");
        return EmailRedirect(enabled.Value ? "Email delivery enabled." : "Email delivery disabled.");
    }

    [HttpPost]
    public async Task<IActionResult> TestEmailDelivery([FromServices] SiteEmail email)
    {
        var adminAccount = accounts.Find(UserId);
        if (adminAccount is null) return NotFound();
        if (!email.Settings().Configured) return EmailRedirect("Save valid SMTP settings before sending a test.");
        var sent = await email.SendTest(adminAccount.Email, HttpContext.RequestAborted);
        audit.TryAppend(UserId,"admin","email.test","email_delivery","site","Test email requested.",
            outcome:sent==EmailSendResult.Sent?"success":"failed");
        return EmailRedirect(sent switch
        {
            EmailSendResult.Sent => "Test email accepted by the SMTP server. Check your inbox.",
            EmailSendResult.AuthenticationFailed => "The SMTP server rejected the username or app password. For Gmail, use the full address and a Google App Password.",
            EmailSendResult.TimedOut => "The SMTP server did not respond in time. Check the SMTP port and network.",
            EmailSendResult.ConnectionFailed => "Could not establish a secure connection to the SMTP server. Check the host, port, and network.",
            EmailSendResult.Rejected => "The SMTP server did not accept the message. Check the sender and recipient addresses.",
            _ => "Save valid SMTP settings before sending a test."
        });
    }

    [HttpPost]
    [RequestSizeLimit(65_536)]
    public async Task<IActionResult> SendUserEmail([FromForm] int[] recipient, [FromForm] bool sendToAll,
        [FromForm] string? subject, [FromForm] string? body, [FromServices] SiteEmail email)
    {
        subject = subject?.Trim();
        body = body?.Trim();
        var selected = recipient.ToHashSet();
        if (!ModelState.IsValid || subject is not { Length: > 0 and <= 160 } ||
            body is not { Length: > 0 and <= 8000 } || subject.Any(char.IsControl))
            return ComposeError("Enter a subject and message, and check the recipient selection.", selected, sendToAll);

        var targets = accounts.List().Where(account => account.Active && (sendToAll || selected.Contains(account.Id))).ToArray();
        if (targets.Length == 0 || (!sendToAll && targets.Length != selected.Count))
            return ComposeError("Choose active users. The recipient list may have changed.", selected, sendToAll);

        if (!email.Settings().Ready) return ComposeError("Enable and save the email settings first.", selected, sendToAll);
        var deliveries = store.StartEmailBatch(UserId, subject, body, targets);
        var results = await email.SendMany(targets.Select(account => account.Email).ToArray(), subject, body, HttpContext.RequestAborted,
            (index, result) => store.RecordEmailDelivery(deliveries[index], result));
        var accepted = results.Count(result => result.Result == EmailSendResult.Sent);
        audit.TryAppend(UserId,"admin","email.send","email",sendToAll?"all":"selected",$"Accepted {accepted} of {targets.Length} emails.",
            outcome:accepted==targets.Length?"success":"failed");
        if (accepted == targets.Length)
            return EmailHistoryRedirect($"The SMTP server accepted {accepted} of {targets.Length} emails.");

        var unconfirmed = results.Count(result => result.Unconfirmed);
        var failures = targets.Length - accepted - unconfirmed;
        var message = $"The SMTP server accepted {accepted} of {targets.Length} emails. {failures} failed or were not sent.";
        if (unconfirmed > 0) message += $" Delivery is unconfirmed for {unconfirmed}. Check with those recipients before resending.";
        return EmailHistoryRedirect(message);

        IActionResult ComposeError(string message, IReadOnlySet<int> checkedRecipients, bool everyone = false)
        {
            ViewData["Notifications"] = store.Notifications(UserId, 10);
            ViewData["EmailError"] = message;
            return EmailSettingsPage(email, null, subject, body, checkedRecipients, everyone);
        }
    }

    [HttpPost]
    public async Task<IActionResult> RetryUserEmail(int delivery, [FromServices] SiteEmail email)
    {
        if (!email.Settings().Ready) return EmailHistoryRedirect("Enable email delivery before retrying.");
        if (delivery <= 0 || store.StartEmailRetry(delivery) is not { } message)
            return EmailHistoryRedirect("This entry is no longer eligible for retry. Check the recipient and delivery status.");
        var results = await email.SendMany([message.Recipient], message.Subject, message.Body, HttpContext.RequestAborted,
            (_, result) => store.RecordEmailDelivery(delivery, result));
        audit.TryAppend(UserId,"admin","email.retry","email",delivery.ToString(),"Email delivery retried.",
            outcome:results[0].Result==EmailSendResult.Sent?"success":"failed");
        return EmailHistoryRedirect(results[0].Result == EmailSendResult.Sent ? "The SMTP server accepted the retry."
            : "The retry did not have a confirmed delivery. See the latest status below.");
    }

    private IActionResult EmailHistoryRedirect(string message)
    {
        TempData["PageMessage"] = message;
        return RedirectToAction(nameof(Settings), null, null, "admin-email-history");
    }

    private IActionResult EmailRedirect(string message)
    {
        TempData["PageMessage"] = message;
        return RedirectToAction(nameof(Settings), null, null, "admin-email");
    }
}
