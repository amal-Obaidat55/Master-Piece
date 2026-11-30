using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

[Route("Job seeker")]
[Authorize(Roles = "job_seeker")]
public class CoachingController(ExpertStore experts,AdminStore admin) : SiteController
{
    private static readonly string[] Focuses = ["Portfolio feedback","Interview preparation","Career direction","Something else"];

    [HttpGet("session-details.html")]
    public IActionResult Details(int expert,DateTimeOffset? starts)
    {
        var draft=Draft(expert,starts);
        return draft is null ? Calendar(expert,"Choose an available time.") : Render("session-details",draft);
    }

    [HttpPost("review-coaching")]
    public IActionResult Review(int expert,DateTimeOffset? starts,string? focus,string? notes,string? step)
    {
        var draft=Draft(expert,starts);
        if (draft is null) return Calendar(expert,"That time is no longer available. Choose another time.");
        if (step=="details") return Render("session-details",draft with { Focus=focus,Notes=notes });
        if (!Valid(focus,notes))
        {
            TempData["PageMessage"]="Choose a focus and keep your notes under 4,000 characters.";
            return Render("session-details",draft with { Focus=focus,Notes=notes });
        }
        return Render("booking-confirmation",draft with { Focus=focus,Notes=notes?.Trim() });
    }

    [HttpGet("booking-confirmation.html")]
    public IActionResult ConfirmPage(int expert,DateTimeOffset? starts) => RedirectToAction(nameof(Details),new { expert,starts });

    [HttpPost("confirm-coaching")]
    public IActionResult Confirm(int expert,DateTimeOffset? starts,string? focus,string? notes,decimal expectedPrice,int expectedMinutes)
    {
        if (!ModelState.IsValid || starts is null || !Valid(focus,notes)) return Calendar(expert,"Check the time and session details.");
        var booking=experts.Book(UserId,expert,starts.Value.UtcDateTime,focus!,notes?.Trim(),expectedPrice,expectedMinutes,ExpertController.BookingDays(admin));
        if (booking is null) return Calendar(expert,"The slot, duration or price changed, or it overlaps another booking.");
        TempData["PageMessage"]="Booking request sent to the expert.";
        return RedirectToAction(nameof(Sessions));
    }

    [HttpGet("my-sessions.html")]
    public IActionResult Sessions() => Render("my-sessions",experts.Sessions(UserId,asExpert:false));

    [HttpGet("expert-notes.html")]
    public IActionResult Notes(int? session)
    {
        if (session is null) return RedirectToAction(nameof(Sessions));
        var booking=experts.Sessions(UserId,asExpert:false,id:session).SingleOrDefault();
        return booking is null ? NotFound() : Render("expert-notes",booking);
    }

    private ExpertBookingDraft? Draft(int expert,DateTimeOffset? start)
    {
        if (start is null || experts.Find(expert) is not { Price: not null } card
            || !experts.Slots(expert,ExpertController.BookingDays(admin)).Any(slot=>slot.StartsUtc==start.Value.UtcDateTime))
            return null;
        return new ExpertBookingDraft(card,start.Value.UtcDateTime);
    }

    private IActionResult Calendar(int expert,string message)
    {
        TempData["PageMessage"]=message;
        return LocalRedirect(expert>0 ? $"/Expert/book-a-session.html?expert={expert}" : "/Expert/find-experts.html");
    }

    private IActionResult Render(string page,object model) => View($"~/Views/JobSeeker/{page}.cshtml",model);
    private static bool Valid(string? focus,string? notes)=>Focuses.Contains(focus) && (notes is null || notes.Length<=4000);
}
