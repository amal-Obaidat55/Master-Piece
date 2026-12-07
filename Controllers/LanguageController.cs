using Microsoft.AspNetCore.Mvc;
using SpeakUp.Localization;

namespace SpeakUp.Controllers;

public sealed class LanguageController : Controller
{
    [HttpGet("language")]
    public IActionResult Change(string language, string? returnUrl)
    {
        if (language is not ("ar" or "en")) return BadRequest();

        Response.Cookies.Append(UiLanguage.Cookie, language, new CookieOptions
        {
            Expires = DateTimeOffset.UtcNow.AddYears(1),
            HttpOnly = true,
            IsEssential = true,
            Path = "/",
            SameSite = SameSiteMode.Lax,
            Secure = Request.IsHttps
        });
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : Url.Content("~/"));
    }
}
