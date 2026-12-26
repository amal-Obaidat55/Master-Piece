using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using SpeakUp.Ai;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

public partial class AdminController
{
    [HttpGet]
    public IActionResult Jobs()
    {
        Response.Headers.CacheControl = "private, no-store";
        return PageView("admin-jobs", store.JobsAndApplications());
    }

    [HttpGet]
    public IActionResult Approvals()
    {
        Response.Headers.CacheControl = "private, no-store";
        return PageView("admin-approvals", store.AccountReviews());
    }

    [HttpPost]
    public async Task<IActionResult> ReviewAccount(int id, string? decision, [FromServices] SiteEmail email)
    {
        if (decision is not ("approve" or "withdraw" or "suspend" or "activate")) return BadRequest();
        if (store.AccountReviews().FirstOrDefault(account => account.Id == id) is not { } review)
            return Back(nameof(Approvals), "User unavailable.");
        if (decision is "approve" or "withdraw")
        {
            store.SetAccountApproval(id, decision == "approve", UserId);
            audit.TryAppend(UserId, "admin", "account." + decision, "user", id.ToString(),
                decision == "approve" ? "Account marked as approved." : "Account approval withdrawn.");
            if (decision == "withdraw") return Back(nameof(Approvals), "Approval withdrawn.");
            if (!review.Blocked) return Back(nameof(Approvals), "Account approved.");
            var mail = email.Settings();
            var sent = mail.Ready && await email.Send(review.Email, "Your SpeakUp account is approved | تمت الموافقة على حسابك",
                $"Hi {review.Name},\n\nYour account is approved. Log in to continue: {mail.SiteUrl}/Account/Login\n\n" +
                $"مرحباً {review.Name}،\n\nتمت الموافقة على حسابك. سجّل الدخول للمتابعة: {mail.SiteUrl}/Account/Login",
                HttpContext.RequestAborted);
            return Back(nameof(Approvals), sent ? "Account approved. An email was sent."
                : "Account approved, but the email could not be sent.");
        }
        var active = decision == "activate";
        return Back(nameof(Approvals), AuditSuccess(accounts.SetActive(id, active), "user.status", "user", id.ToString(),
            active ? "Account activated." : "Account suspended.") ? "Account status updated." : "User unavailable.");
    }

    [HttpGet]
    public async Task<IActionResult> SystemStatus([FromServices] SiteEmail email, [FromServices] OllamaClient ollama,
        [FromServices] OpenAiClient openAi, [FromServices] LocalTranscription transcription,
        [FromServices] IConfiguration configuration, [FromServices] IHttpClientFactory clients)
    {
        Response.Headers.CacheControl = "private, no-store";
        var mail = email.Settings();
        var python = configuration["EdgeTts:Python"] ?? Path.Combine(environment.ContentRootPath, ".venv",
            OperatingSystem.IsWindows() ? Path.Combine("Scripts", "python.exe") : Path.Combine("bin", "python"));
        var voiceFound = System.IO.File.Exists(python);
        return PageView("admin-status", new[]
        {
            new SystemCheck("Database", true, "Connected."),
            audit.Ready()
                ? new SystemCheck("Audit log storage", true, "Installed.")
                : new SystemCheck("Audit log storage", false, "Apply Sql/AdminAuditSetup.sql."),
            await OllamaCheck(ollama.Model, clients),
            new SystemCheck("Email delivery", mail.Ready,
                mail.Ready ? "Enabled and configured." : mail.Configured ? "Configured but turned off." : "Not configured."),
            new SystemCheck("Spoken questions (Edge-TTS)", voiceFound,
                voiceFound ? "Python environment found. Speech itself is not tested here." : "Python environment not found."),
            new SystemCheck("Voice transcription (Whisper)", transcription.Enabled,
                transcription.Enabled ? "Configured. Transcription itself is not tested here." : "No server or local model found."),
            new SystemCheck("OpenAI (optional)", openAi.Enabled, openAi.Enabled ? "API key set." : "No API key set.")
        });
    }

    private async Task<SystemCheck> OllamaCheck(string model, IHttpClientFactory clients)
    {
        const string name = "Ollama";
        try
        {
            using var client = clients.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(3);
            using var reply = JsonDocument.Parse(await client.GetStringAsync("http://127.0.0.1:11434/api/tags", HttpContext.RequestAborted));
            var installed = reply.RootElement.GetProperty("models").EnumerateArray()
                .Select(item => item.GetProperty("name").GetString()).ToArray();
            return installed.Contains(model, StringComparer.OrdinalIgnoreCase)
                ? new SystemCheck(name, true, $"Running. Model {model} is installed.")
                : new SystemCheck(name, false, $"Running, but model {model} is not installed.");
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            return new SystemCheck(name, false, "Not reachable on this server.");
        }
    }
}
