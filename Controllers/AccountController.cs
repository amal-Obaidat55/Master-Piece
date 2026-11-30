using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

[Route("Job seeker")]
public class AccountController(Accounts accounts, AdminStore admin, ILogger<AccountController> logger) : Controller
{
    [HttpGet("auth.html")]
    public IActionResult Index() => View("~/Views/JobSeeker/auth.cshtml");

    [HttpPost("login")]
    public async Task<IActionResult> Login(string? email, string? password, string? remember,string? returnUrl)
    {
        email = email?.Trim();
        if (!ValidEmail(email) || string.IsNullOrEmpty(password) || password.Length > 128)
            return Error("login", "Enter a valid email and password.",returnUrl);
        try
        {
            var account = accounts.Find(email!);
            if (account is null || !account.Active || !accounts.MatchesPassword(account, password))
                return Error("login", "The email or password is incorrect.",returnUrl);
            return await SignIn(account, remember == "on",returnUrl);
        }
        catch (SqlException error)
        {
            logger.LogError(error, "SQL Server login failed.");
            return Error("login", "The database is unavailable. Please try again.",returnUrl);
        }
    }

    [HttpPost("signup")]
    public async Task<IActionResult> Signup(string? name, string? email, string? password, string? terms, string? role, int? goal,string? returnUrl)
    {
        if (role is not ("job_seeker" or "employer" or "expert"))
            return Error("signup","Choose a valid account type.",returnUrl);

        name = name?.Trim();
        email = email?.Trim();
        if (!ValidEmail(email) || name is null || name.Length is < 2 or > 80
            || password is null || password.Length is < 8 or > 128 || terms != "on")
            return SignupError("Check your name, email, password and acceptance of the terms.");
        try
        {
            if (!admin.Settings("general").On("registrationOpen",true))
                return SignupError("Account registration is currently closed.");
            var preparationGoal = role == "job_seeker" && goal is >= 1 and <= 3 ? goal : null;
            var account = accounts.Register(email!,name,password,preparationGoal,role);
            if (account is null) return SignupError("An account already exists for this email.");
            return await SignIn(account,remember:false,SignupReturnUrl(role,returnUrl));
        }
        catch (SqlException error)
        {
            logger.LogError(error, "SQL Server registration failed.");
            return SignupError("The database is unavailable. Please try again.");
        }

        IActionResult SignupError(string message)
        {
            TempData["SignupRole"] = role;
            return Error("signup",message,returnUrl);
        }
    }

    private string? SignupReturnUrl(string role,string? returnUrl)
    {
        if (!Url.IsLocalUrl(returnUrl)) return null;
        var workspace = role switch
        {
            "employer" => "/Employer/",
            "expert" => "/Expert/",
            _ => "/Job seeker/"
        };
        var path = Uri.UnescapeDataString(Url.Content(returnUrl)!);
        return path.StartsWith(workspace,StringComparison.OrdinalIgnoreCase) ? returnUrl : null;
    }

    [HttpPost("/logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync();
        return LocalRedirect("/");
    }

    private IActionResult Error(string mode, string message,string? returnUrl)
    {
        TempData["AuthError"] = message;
        return RedirectToAction(nameof(Index), new { mode, returnUrl=Url.IsLocalUrl(returnUrl) ? returnUrl : null });
    }

    private async Task<IActionResult> SignIn(Account account, bool remember,string? returnUrl)
    {
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, account.Id.ToString()),
            new Claim(ClaimTypes.Name, account.Name),
            new Claim(ClaimTypes.Email, account.Email),
            new Claim(ClaimTypes.Role, account.Role)
        ], CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = remember });
        TempData["PageMessage"] = "Welcome, " + account.FirstName + ".";
        if (Url.IsLocalUrl(returnUrl)) return LocalRedirect(returnUrl!);
        return LocalRedirect(account.Role switch
        {
            "admin" => "/Admin/admin.html",
            "employer" => "/Employer/employer-dashboard.html",
            "expert" => "/Expert/expert-dashboard.html",
            _ => "/Job%20seeker/dashboard.html"
        });
    }

    private static bool ValidEmail(string? email) =>
        email is { Length: > 0 and <= 255 } && new EmailAddressAttribute().IsValid(email);
}
