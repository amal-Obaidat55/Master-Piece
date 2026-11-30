using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewEngines;

namespace SpeakUp.Controllers;

public abstract class SiteController : Controller
{
    protected int UserId => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;

    protected IActionResult PageView(string page, object? model = null)
    {
        var views = HttpContext.RequestServices.GetRequiredService<ICompositeViewEngine>();
        return views.FindView(ControllerContext, page, isMainPage: true).Success
            ? View(page, model)
            : NotFound();
    }
}
