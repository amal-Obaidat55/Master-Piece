using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

[Authorize]
public class NotificationsController(AdminStore store) : SiteController
{
    [HttpPost]
    public IActionResult Read(string? returnUrl)
    {
        store.MarkRead(UserId);
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "/");
    }

    [HttpPost]
    public IActionResult Dismiss(int notification, string? returnUrl)
    {
        store.DismissNotification(UserId, notification);
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "/");
    }
}
