using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.SqlClient;
using SpeakUp.Localization;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

public class AccountController(Accounts accounts, AdminStore admin, SiteEmail emailDelivery, ILogger<AccountController> logger) : Controller
{
    [HttpGet]
    public IActionResult Login() => View("~/Views/JobSeeker/auth.cshtml");

    [HttpPost]
    [EnableRateLimiting("authentication")]
    public async Task<IActionResult> Login(string? email, string? password, string? remember,string? returnUrl)
    {
        return Outcome(await CheckLogin(email, password, remember, returnUrl));
    }

    /// <summary>The login page animates the outcome itself, so it gets data instead of a redirect.
    /// Messages set for the destination page stay unread until the browser opens it.</summary>
    private IActionResult Outcome(IActionResult result)
    {
        if (!AnimatedLogin) return result;
        return result switch
        {
            RedirectToActionResult { ActionName: nameof(Login) } when TempData["AuthError"] is string error => Json(new { error, waiting = WaitingScene() }),
            // Nobody signed in, so the page opens without the walk through the door.
            RedirectToActionResult { ActionName: nameof(Login) } when TempData.Peek("AuthNotice") is string =>
                Json(new { redirect = Url.Action(nameof(Login), new { mode = "login" }), plain = true, waiting = WaitingScene() }),
            ViewResult { ViewName: CodePage } page => Json(new { redirect = CodePageUrl(page) }),
            RedirectToActionResult next => Json(new { redirect = Url.Action(next.ActionName, next.ControllerName, next.RouteValues), role = signedInRole, welcome = firstWelcome }),
            LocalRedirectResult next => Json(new { redirect = Url.Content(next.Url), role = signedInRole, welcome = firstWelcome }),
            _ => Json(new { reload = true })
        };
    }

    /// <summary>Lets the login page show the place that belongs to the account, whatever was chosen there.</summary>
    private string? signedInRole;

    /// <summary>The first login after an admin's approval: the guard at the door greets once.</summary>
    private bool firstWelcome;

    /// <summary>Set when a company or expert still waits for an admin: the login page stops at the closed door and says so.</summary>
    private string? waitingRole;

    private object? WaitingScene() => waitingRole is null ? null : new
    {
        role = waitingRole,
        title = Text("Waiting for admin approval", "بانتظار موافقة الإدارة"),
        message = waitingRole == "employer"
            ? Text("We are waiting for the admin to approve your company account so you can continue.", "ننتظر موافقة الإدارة على حساب شركتك حتى تتمكن من المتابعة.")
            : Text("We are waiting for the admin to approve your expert account so you can continue.", "ننتظر موافقة الإدارة على حسابك كخبير حتى تتمكن من المتابعة."),
        close = Text("Back to login", "العودة لتسجيل الدخول")
    };

    private bool AnimatedLogin => Request.Headers["X-Speakup-Login"] == "1";

    private async Task<IActionResult> CheckLogin(string? email, string? password, string? remember, string? returnUrl)
    {
        email = email?.Trim();
        if (!ValidEmail(email) || string.IsNullOrEmpty(password) || password.Length > 128)
            return Error("login", "Enter a valid email and password.",returnUrl);
        try
        {
            var account = accounts.Find(email!);
            if (account is null || !account.Active || !accounts.MatchesPassword(account, password))
                return Error("login", "The email or password is incorrect.",returnUrl);
            // Checked after the password, so only the account holder learns the review state. No code is sent yet.
            if (account.AwaitingApproval)
            {
                waitingRole = account.Role;
                return Error("login", Text("Your account is waiting for admin approval. You can log in once it is approved.",
                    "حسابك بانتظار موافقة الإدارة. يمكنك تسجيل الدخول بعد الموافقة عليه."), returnUrl);
            }
            // The confirmation step is a page of its own: let the form post normally to reach it.
            if (account.NeedsEmailConfirmation) return AnimatedLogin ? new EmptyResult() : await SendConfirmation(account, returnUrl);
            return await SignIn(account, remember == "on",returnUrl);
        }
        catch (SqlException error)
        {
            logger.LogError(error, "SQL Server login failed.");
            return Error("login", "The database is unavailable. Please try again.",returnUrl);
        }
    }

    [HttpPost]
    [EnableRateLimiting("registration")]
    public async Task<IActionResult> Signup(string? name, string? email, string? password, string? terms, string? role, int? goal,
        SignupDetails details, string? returnUrl) =>
        Outcome(await CreateAccount(name, email, password, terms, role, goal, details, returnUrl));

    private async Task<IActionResult> CreateAccount(string? name, string? email, string? password, string? terms, string? role, int? goal,
        SignupDetails details, string? returnUrl)
    {
        if (role is not ("job_seeker" or "employer" or "expert"))
            return Error("signup","Choose a valid account type.",returnUrl);

        name = name?.Trim();
        email = email?.Trim();
        if (!ValidEmail(email) || name is null || name.Length is < 2 or > 80
            || password is null || password.Length is < 8 or > 128 || terms != "on")
            return SignupError("Check your name, email, password and acceptance of the terms.");
        if (details.Check(role) is string problem) return SignupError(problem);
        try
        {
            var registration = admin.Settings("general");
            if (!registration.On("registrationOpen",true) || registration.On("maintenanceMode"))
                return SignupError("Account registration is currently closed.");
            var delivery = emailDelivery.Settings();
            if (!delivery.Ready)
                return SignupError(Text("Account email is temporarily unavailable. Try again later.", "بريد تأكيد الحساب غير متاح حالياً. حاول لاحقاً."));
            var preparationGoal = role == "job_seeker" && goal is >= 1 and <= 3 ? goal : null;
            var account = accounts.Register(email!, name, password, preparationGoal, role, requireEmailConfirmation: true, details: details);
            if (account is null) return SignupError("An account already exists for this email.");
            if (account.AwaitingApproval)
            {
                waitingRole = role;
                return Notice(Text("Your account was created and is waiting for admin approval. We will email you when it is approved.",
                    "تم إنشاء حسابك وهو بانتظار موافقة الإدارة. سنرسل لك بريداً عند الموافقة."));
            }
            if (account.NeedsEmailConfirmation) return await SendConfirmation(account, SignupReturnUrl(role, returnUrl));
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

    [HttpGet]
    public IActionResult ConfirmEmail(string? token)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        return emailDelivery.ReadVerification(token) is null
            ? InvalidConfirmation()
            : View("~/Views/JobSeeker/confirm-email.cshtml", token);
    }

    [HttpPost]
    public IActionResult ApplyEmailConfirmation([FromForm] string? token)
    {
        Response.Headers.CacheControl = "no-store";
        var verification = emailDelivery.ReadVerification(token);
        if (verification is null || !accounts.ConfirmEmail(verification)) return InvalidConfirmation();
        return Notice(Text("Your email is confirmed. You can now log in.", "تم تأكيد بريدك الإلكتروني. يمكنك تسجيل الدخول الآن."));
    }

    [HttpPost]
    [EnableRateLimiting("registration")]
    public IActionResult ApplyEmailConfirmationCode(string? email, string? code, string? returnUrl)
    {
        Response.Headers.CacheControl = "no-store";
        email = email?.Trim();
        code = code?.Trim();
        if (ValidEmail(email) && code is { Length: 6 } && code.All(char.IsAsciiDigit)
            && accounts.Find(email!) is { } account && accounts.ConfirmEmail(account.Id, account.Email, code))
            return Notice(Text("Your email is confirmed. You can now log in.", "تم تأكيد بريدك الإلكتروني. يمكنك تسجيل الدخول الآن."), returnUrl);
        ViewData["ReturnUrl"] = Url.IsLocalUrl(returnUrl) ? returnUrl : "";
        ViewData["ConfirmationError"] = Text("That code is invalid or expired. Log in again to request a new code.", "الرمز غير صحيح أو انتهت صلاحيته. سجّل الدخول مجدداً لطلب رمز جديد.");
        return View(CodePage, email ?? "");
    }

    private const string CodePage = "~/Views/JobSeeker/confirm-email-code.cshtml";

    private string? CodePageUrl(ViewResult page)
    {
        TempData["CodeEmail"] = page.Model as string;
        TempData["CodeNotice"] = ViewData["ConfirmationNotice"] as string;
        return Url.Action(nameof(ConfirmEmailCode), new { returnUrl = ViewData["ReturnUrl"] as string is { Length: > 0 } next ? next : null });
    }

    /// <summary>The code page an animated sign-up walks into. The email stays in the protected TempData cookie, not the address.</summary>
    [HttpGet]
    public IActionResult ConfirmEmailCode(string? returnUrl)
    {
        Response.Headers.CacheControl = "no-store";
        if (TempData.Peek("CodeEmail") is not string email) return RedirectToAction(nameof(Login));
        ViewData["ReturnUrl"] = Url.IsLocalUrl(returnUrl) ? returnUrl : "";
        ViewData["ConfirmationNotice"] = TempData.Peek("CodeNotice") as string;
        return View(CodePage, email);
    }

    private IActionResult InvalidConfirmation() => Notice(Text(
        "This confirmation link is expired or already used. Log in to request a new link if your account is still pending.",
        "انتهت صلاحية رابط التأكيد أو استُخدم سابقاً. سجّل الدخول لطلب رابط جديد إذا كان حسابك بانتظار التأكيد."));

    private async Task<IActionResult> SendConfirmation(Account account, string? returnUrl)
    {
        ViewData["ReturnUrl"] = Url.IsLocalUrl(returnUrl) ? returnUrl : "";
        var delivery = emailDelivery.Settings();
        if (!delivery.Ready) return Notice(Text("Email delivery is unavailable. Try logging in again later to resend the code.",
            "إرسال البريد غير متاح حالياً. حاول تسجيل الدخول لاحقاً لإعادة إرسال الرمز."));
        var challenge = accounts.ReserveConfirmationEmail(account);
        if (challenge is null)
        {
            ViewData["ConfirmationNotice"] = Text("Check your inbox. You can request another code after one minute.", "تحقّق من بريدك. يمكنك طلب رمز جديد بعد دقيقة.");
            return View(CodePage, account.Email);
        }
        var subject = Text("Your SpeakUp confirmation code", "رمز تأكيد حسابك على SpeakUp");
        var message = Text($"Hi {account.FirstName},\n\nYour SpeakUp confirmation code is {challenge.Code}. It expires in 24 hours. If you did not create an account, ignore this message.",
            $"مرحباً {account.FirstName}،\n\nرمز تأكيد حسابك على SpeakUp هو {challenge.Code}. تنتهي صلاحيته خلال ٢٤ ساعة. تجاهل الرسالة إذا لم تُنشئ الحساب.");
        var html = EmailCodeCard(HtmlEncoder.Default.Encode(account.FirstName), challenge.Code);
        var sent = await emailDelivery.SendHtml(account.Email, subject, message, html, HttpContext.RequestAborted);
        ViewData["ConfirmationNotice"] = sent
            ? Text("We sent a 6-digit code to your email. Enter it below to activate your account.", "أرسلنا رمزاً من ٦ أرقام إلى بريدك. أدخله أدناه لتفعيل حسابك.")
            : Text("We couldn’t send the code. Log in again in a minute to retry.", "تعذّر إرسال الرمز. سجّل الدخول مجدداً بعد دقيقة لإعادة المحاولة.");
        return View(CodePage, account.Email);
    }

    private string EmailCodeCard(string name, string code)
    {
        var heading = Text("Confirm your email", "أكّد بريدك الإلكتروني");
        var intro = Text("Enter this code in SpeakUp to activate your account.", "أدخل هذا الرمز في SpeakUp لتفعيل حسابك.");
        var expiry = Text("This code expires in 24 hours. If you did not create an account, ignore this email.", "تنتهي صلاحية الرمز خلال ٢٤ ساعة. تجاهل الرسالة إذا لم تُنشئ الحساب.");
        var hello = Text("Hi", "مرحباً");
        return $"""<!doctype html><html lang="{(UiLanguage.IsArabic(UiLanguage.Current(HttpContext)) ? "ar" : "en")}" dir="{(UiLanguage.IsArabic(UiLanguage.Current(HttpContext)) ? "rtl" : "ltr")}"><body style="margin:0;background:#f3f5fb;font-family:Arial,sans-serif;color:#18213b"><table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="padding:36px 12px;background:#f3f5fb"><tr><td align="center"><table role="presentation" width="560" cellspacing="0" cellpadding="0" style="max-width:560px;width:100%;background:#fff;border-radius:22px;overflow:hidden"><tr><td style="padding:24px 32px;background:#182b70;color:#fff"><span style="display:inline-block;padding:8px 10px;border-radius:10px;background:#ffd93d;color:#18213b;font-weight:bold">✓</span><span style="padding:0 10px;font-size:20px;font-weight:bold">SpeakUp</span></td></tr><tr><td style="padding:34px 32px"><p style="margin:0 0 10px;color:#52617d">{hello} {name},</p><h1 style="margin:0 0 12px;font-size:27px;color:#182b70">{heading}</h1><p style="margin:0;color:#52617d;line-height:1.7">{intro}</p><div dir="ltr" style="margin:26px 0;padding:20px;border-radius:14px;background:#f5f7fc;color:#182b70;text-align:center;font-size:36px;font-weight:bold;letter-spacing:10px">{code}</div><p style="margin:0;color:#7b8498;font-size:13px;line-height:1.7">{expiry}</p></td></tr><tr><td style="padding:18px 32px;background:#f9faff;color:#8891a5;font-size:12px">SpeakUp · Practice until it feels easy.</td></tr></table></td></tr></table></body></html>""";
    }

    [HttpPost]
    [EnableRateLimiting("registration")]
    public async Task<IActionResult> ForgotPassword(string? email)
    {
        email = email?.Trim();
        if (ValidEmail(email) && emailDelivery.Settings().Ready)
        {
            var account = accounts.Find(email!);
            var sentAt = account is { Active: true } ? accounts.ReservePasswordReset(account) : null;
            if (account is { Active: true } && sentAt is DateTime time)
            {
                var link = emailDelivery.Settings().SiteUrl + Url.Action(nameof(ResetPassword), values: new { token = emailDelivery.PasswordResetToken(account, time) });
                var subject = Text("Reset your SpeakUp password", "إعادة تعيين كلمة مرور SpeakUp");
                var body = Text($"Hi {account.FirstName},\n\nChoose a new password: {link}\n\nThis link expires in one hour. If you did not request a reset, ignore this message.",
                    $"مرحباً {account.FirstName}،\n\nاختر كلمة مرور جديدة: {link}\n\nينتهي الرابط خلال ساعة. تجاهل الرسالة إذا لم تطلب إعادة التعيين.");
                var html = EmailCard(HtmlEncoder.Default.Encode(account.FirstName), Text("Reset your password", "إعادة تعيين كلمة المرور"),
                    Text("Use the secure link below to choose a new password for your account.", "استخدم الرابط الآمن لاختيار كلمة مرور جديدة لحسابك."),
                    Text("Choose a new password", "اختيار كلمة مرور جديدة"), link,
                    Text("This link expires in one hour. If you did not request this change, ignore this email.", "ينتهي الرابط خلال ساعة. تجاهل الرسالة إذا لم تطلب هذا التغيير."));
                await emailDelivery.SendHtml(account.Email, subject, body, html, HttpContext.RequestAborted);
            }
        }
        TempData["AuthNotice"] = Text("If an active account matches that email, a password reset link will arrive shortly.",
            "إذا كان هناك حساب نشط بهذا البريد، سيصلك رابط إعادة تعيين كلمة المرور قريباً.");
        return RedirectToAction(nameof(Login), new { mode = "login" });
    }

    [HttpGet]
    [EnableRateLimiting("authentication")]
    public IActionResult ResetPassword(string? token)
    {
        var verification = emailDelivery.ReadPasswordReset(token);
        return ResetPage(verification is not null && accounts.CanResetPassword(verification)
            ? new PasswordResetPage(token, Valid: true) : new PasswordResetPage());
    }

    [HttpPost]
    [EnableRateLimiting("authentication")]
    public IActionResult ApplyPasswordReset(string? token, string? password, string? confirmPassword)
    {
        var verification = emailDelivery.ReadPasswordReset(token);
        if (verification is null || !accounts.CanResetPassword(verification)) return ResetPage(new());
        if (password is null || password.Length is < 8 or > 128 || password != confirmPassword)
        {
            return ResetPage(new(token, Valid: true, Error: Text("Use 8–128 characters and make sure both passwords match.", "استخدم كلمة مرور من ٨ إلى ١٢٨ حرفاً وتأكد من تطابق الحقلين.")));
        }
        if (!accounts.ResetPassword(verification, password)) return ResetPage(new());
        return RedirectToAction(nameof(PasswordResetComplete));
    }

    [HttpGet]
    public IActionResult PasswordResetComplete() => ResetPage(new(Completed: true));

    private IActionResult ResetPage(PasswordResetPage model)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        return View("~/Views/JobSeeker/reset-password.cshtml", model);
    }

    private static string EmailCard(string name, string heading, string copy, string button, string link, string footnote)
    {
        var safeLink = HtmlEncoder.Default.Encode(link);
        return $"""<!doctype html><html><body style="margin:0;background:#f3f5fb;font-family:Arial,sans-serif;color:#18213b"><table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="padding:36px 12px;background:#f3f5fb"><tr><td align="center"><table role="presentation" width="560" cellspacing="0" cellpadding="0" style="max-width:560px;width:100%;background:#fff;border-radius:22px;overflow:hidden"><tr><td style="padding:24px 32px;background:#182b70;color:#fff"><span style="display:inline-block;padding:8px 10px;border-radius:10px;background:#ffd93d;color:#18213b;font-weight:bold">✓</span><span style="padding-left:10px;font-size:20px;font-weight:bold">SpeakUp</span></td></tr><tr><td style="padding:34px 32px 16px"><p style="margin:0 0 10px;color:#52617d">{name}</p><h1 style="margin:0 0 14px;font-size:27px;color:#182b70">{heading}</h1><p style="margin:0;color:#52617d;line-height:1.7">{copy}</p><p style="margin:28px 0"><a href="{safeLink}" style="display:inline-block;padding:14px 22px;border-radius:12px;background:#ffd93d;color:#18213b;font-weight:bold;text-decoration:none">{button}</a></p><p style="margin:0 0 24px;color:#7b8498;font-size:13px;line-height:1.7">{footnote}</p><div style="padding:14px;border-radius:10px;background:#f5f7fc;word-break:break-all;font-size:12px"><a href="{safeLink}" style="color:#344d9c">{safeLink}</a></div></td></tr><tr><td style="padding:18px 32px;background:#f9faff;color:#8891a5;font-size:12px">SpeakUp · Practice until it feels easy.</td></tr></table></td></tr></table></body></html>""";
    }

    private IActionResult Notice(string message, string? returnUrl = null)
    {
        TempData["AuthNotice"] = message;
        return RedirectToAction(nameof(Login), new { mode = "login", returnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null });
    }

    private string Text(string english, string arabic) => UiLanguage.IsArabic(UiLanguage.Current(HttpContext)) ? arabic : english;

    private string? SignupReturnUrl(string role,string? returnUrl)
    {
        if (!Url.IsLocalUrl(returnUrl)) return null;
        var workspace = role switch
        {
            "employer" => "/Employer/",
            "expert" => "/Expert/",
            _ => "/JobSeeker/"
        };
        var path = Uri.UnescapeDataString(Url.Content(returnUrl)!);
        if (role == "job_seeker" && (path.StartsWith("/Coaching/", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/Job seeker/", StringComparison.OrdinalIgnoreCase))) return returnUrl;
        return path.StartsWith(workspace,StringComparison.OrdinalIgnoreCase) ? returnUrl : null;
    }

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync();
        return LocalRedirect("/");
    }

    private IActionResult Error(string mode, string message,string? returnUrl)
    {
        TempData["AuthError"] = message;
        return RedirectToAction(nameof(Login), new { mode, returnUrl=Url.IsLocalUrl(returnUrl) ? returnUrl : null });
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
        signedInRole = account.Role;
        TempData["PageMessage"] = "Welcome, " + account.FirstName + ".";
        if (account.Role == "job_seeker")
        {
            TempData["CoachWelcome"] = true;
            try
            {
                if (accounts.TryPresentSeekerPlans(account.Id))
                    return RedirectToAction("Subscriptions", "JobSeeker", new { welcome = true });
            }
            catch (SqlException error)
            {
                // Plans are optional. A billing/onboarding outage must never block sign-in.
                logger.LogWarning("Unable to present subscription introduction (SQL {Error}).",error.Number);
            }
        }
        if(account.Role is "employer" or "expert")
        {
            try
            {
                firstWelcome = AnimatedLogin && accounts.TryWelcomeApproved(account.Id);
            }
            catch(SqlException error)
            {
                logger.LogWarning("Unable to record the approval welcome (SQL {Error}).",error.Number);
            }
            try
            {
                if(accounts.TryPresentWorkspacePlans(account.Id,account.Role))
                    return RedirectToAction("Subscriptions",account.Role=="employer"?"Employer":"Expert",new{welcome=true});
            }
            catch(SqlException error)
            {
                logger.LogWarning("Unable to present workspace plans (SQL {Error}).",error.Number);
            }
        }
        if (Url.IsLocalUrl(returnUrl)) return LocalRedirect(returnUrl!);
        return LocalRedirect(WorkspaceAccess.HomeForRole(account.Role) ?? "/");
    }

    private static bool ValidEmail(string? email) =>
        email is { Length: > 0 and <= 255 } && new EmailAddressAttribute().IsValid(email);
}
