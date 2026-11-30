using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

public partial class JobSeekerController
{
    [Authorize(Roles = "job_seeker")]
    [HttpPost("save-profile")]
    public async Task<IActionResult> SaveProfile(SeekerProfile profile)
    {
        if (!ModelState.IsValid || profile.Name.Trim().Length < 2)
            return Go("profile", "Check your name, email and profile details.");
        if (!seeker.SaveProfile(UserId, profile)) return Go("profile", "This email is already in use.");
        if (User.Identity is ClaimsIdentity identity)
        {
            var auth = await HttpContext.AuthenticateAsync();
            var updated = new ClaimsIdentity(identity.Claims.Where(claim => claim.Type is not (ClaimTypes.Name or ClaimTypes.Email)),
                CookieAuthenticationDefaults.AuthenticationScheme);
            updated.AddClaim(new Claim(ClaimTypes.Name, profile.Name.Trim()));
            updated.AddClaim(new Claim(ClaimTypes.Email, profile.Email.Trim()));
            await HttpContext.SignInAsync(new ClaimsPrincipal(updated), auth.Properties);
        }
        return Go("profile", "Changes saved.");
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost("save-preferences")]
    public IActionResult SavePreferences(string theme, string? languageId, bool emailReminders, bool reportEmails, bool productEmails)
    {
        if (theme is not ("light" or "dark") ||
            (!string.IsNullOrEmpty(languageId) && !admin.Options().Any(x => x.Type == "language" && x.Active && x.Value == languageId)))
            return Go("profile", "Check your theme and interview language.");
        seeker.Preferences(UserId, theme, languageId ?? "", emailReminders, reportEmails, productEmails);
        return Go("profile", "Preferences saved.");
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost("change-password")]
    public IActionResult ChangePassword(string? currentPassword, string? newPassword, string? confirm)
    {
        var account = accounts.Find(UserId);
        if (account is null || currentPassword is null || currentPassword.Length > 128 ||
            newPassword is not { Length: >= 8 and <= 128 } || newPassword != confirm ||
            !accounts.MatchesPassword(account, currentPassword))
            return Go("profile", "Check your current password and the new password confirmation.");
        return Go("profile", accounts.ChangePassword(account, newPassword)
            ? "Password changed." : "The password changed already. Try again.");
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost("delete-account")]
    public async Task<IActionResult> DeleteAccount(string? password)
    {
        var account = accounts.Find(UserId);
        if (account is null || password is not { Length: > 0 and <= 128 } || !accounts.MatchesPassword(account, password))
            return Go("profile", "Enter your current password to delete the account.");
        if (!seeker.DeleteAccount(UserId, account.PasswordHash)) return Go("profile", "The account could not be deleted.");
        await HttpContext.SignOutAsync();
        return LocalRedirect("/");
    }

    [Authorize(Roles = "job_seeker")]
    [HttpGet("export-profile")]
    public IActionResult ExportProfile()
    {
        var interviews = seeker.Interviews(UserId);
        var export = new
        {
            Profile = seeker.Profile(UserId), Interviews = interviews,
            Reports = interviews.Where(item => item.HasReport).Select(item => admin.Report(item.Id, UserId)).ToArray(),
            CvAnalyses = seeker.Analyses(UserId), JobDescriptions = seeker.Descriptions(UserId),
            Applications = jobs.CandidateApplications(UserId), Training = seeker.Training(UserId)
        };
        Response.Headers.CacheControl = "private, no-store";
        return File(JsonSerializer.SerializeToUtf8Bytes(export, new JsonSerializerOptions { WriteIndented = true }),
            "application/json", "speakup-data.json");
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost("save-avatar")]
    [RequestSizeLimit(2_200_000)]
    public async Task<IActionResult> SaveAvatar(IFormFile? photo)
    {
        if (photo is null || photo.Length is <= 0 or > 2_000_000) return Go("profile", "Choose an image up to 2 MB.");
        var file = await ReadUpload(photo, photo.ContentType);
        bool valid = file.Type switch
        {
            "image/png" => file.Content.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
            "image/jpeg" => file.Content.AsSpan().StartsWith(new byte[] { 255, 216, 255 }),
            "image/webp" => file.Content.Length >= 12 && file.Content.AsSpan().StartsWith("RIFF"u8) && file.Content.AsSpan(8).StartsWith("WEBP"u8),
            _ => false
        };
        if (!valid) return Go("profile", "Choose a PNG, JPEG or WebP image.");
        seeker.SaveAvatar(UserId, file);
        return Go("profile", "Profile photo saved.");
    }

    [Authorize(Roles = "job_seeker")]
    [HttpGet("avatar")]
    public IActionResult Avatar()
    {
        var file = seeker.Avatar(UserId);
        if (file is null) return NotFound();
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(file.Content, file.Type);
    }

    private static async Task<SeekerFile> ReadUpload(IFormFile upload, string type)
    {
        using var buffer = new MemoryStream();
        await upload.CopyToAsync(buffer);
        return new SeekerFile(Path.GetFileName(upload.FileName), buffer.ToArray(), type);
    }
}
