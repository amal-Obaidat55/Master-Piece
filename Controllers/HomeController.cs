using Microsoft.AspNetCore.Mvc;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

public class HomeController(AdminStore admin) : Controller
{
    [HttpGet("/")]
    [HttpGet("/index.html")]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Index()
    {
        ViewData["Faq"]=admin.Content("faq:").Where(item=>item.Published).ToArray();
        var general = admin.Settings("general");
        ViewData["SiteName"] = general.Get("siteName", "SpeakUp");
        ViewData["SupportEmail"] = admin.Settings("platform").Get("support-email", general.Get("supportEmail"));
        return View();
    }

    [HttpGet("/{page:regex(^[[a-z0-9-]]+$)}.html")]
    public IActionResult CandidateLink(string page)
    {
        if (page is "find-experts" or "expert-profile" or "book-a-session")
            return LocalRedirect($"/Expert/{page}.html{Request.QueryString}");
        return LocalRedirect($"/Job%20seeker/{page}.html{Request.QueryString}");
    }
}
