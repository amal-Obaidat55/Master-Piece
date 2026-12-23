using Microsoft.AspNetCore.Mvc;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

public class HomeController(AdminStore admin) : Controller
{
    [HttpGet]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Index()
    {
        ViewData["Faq"]=admin.Content("faq:").Where(item=>item.Published).ToArray();
        var general = admin.Settings("general");
        ViewData["SiteName"] = general.Get("siteName", "SpeakUp");
        ViewData["SupportEmail"] = admin.Settings("platform").Get("support-email", general.Get("supportEmail"));
        return View();
    }
}
