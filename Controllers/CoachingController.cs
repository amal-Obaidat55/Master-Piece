using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

[Authorize(Roles = "job_seeker")]
public class CoachingController(ExpertStore experts,AdminStore admin,JobSeekerStore seeker) : SiteController
{
    private static readonly string[] Focuses = ["Portfolio feedback","Interview preparation","Career direction","Something else"];

    [HttpGet]
    public IActionResult Details(int expert,DateTimeOffset? starts)
    {
        if (!seeker.Journey(UserId).Unlocked) return TrainingRequired();
        var draft=Draft(expert,starts);
        return draft is null ? Calendar(expert,"Choose an available time.") : Render("session-details",draft);
    }

    [HttpPost]
    public IActionResult Review(int expert,DateTimeOffset? starts,string? focus,string? notes,string? step)
    {
        if (!seeker.Journey(UserId).Unlocked) return TrainingRequired();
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

    [HttpGet]
    public IActionResult ConfirmPage(int expert,DateTimeOffset? starts) => RedirectToAction(nameof(Details),new { expert,starts });

    [HttpPost]
    public IActionResult Confirm(int expert,DateTimeOffset? starts,string? focus,string? notes,decimal expectedPrice,int expectedMinutes,string? expectedCurrency)
    {
        if (!seeker.Journey(UserId).Unlocked) return TrainingRequired();
        if (!ModelState.IsValid || starts is null || string.IsNullOrWhiteSpace(expectedCurrency) || !Valid(focus,notes)) return Calendar(expert,"Check the time and session details.");
        var booking=experts.Book(UserId,expert,starts.Value.UtcDateTime,focus!,notes?.Trim(),expectedPrice,expectedMinutes,ExpertController.BookingDays(admin),expectedCurrency);
        if (booking is null) return seeker.Journey(UserId).Unlocked
            ? Calendar(expert,"The slot, duration or price changed, or it overlaps another booking.") : TrainingRequired();
        TempData["PageMessage"]="Booking request sent to the expert.";
        new PaperScene("booking","Booking request sent to the expert.",experts.Find(expert)?.Name,focus,At:DateTime.SpecifyKind(starts.Value.UtcDateTime,DateTimeKind.Utc)).Show(TempData);
        return RedirectToAction(nameof(Sessions));
    }

    [HttpGet]
    public IActionResult Sessions()
    {
        ViewData["CancellationHours"] = CancellationHours();
        return Render("my-sessions",experts.Sessions(UserId,asExpert:false));
    }

    [HttpPost]
    public IActionResult Cancel(int session)
    {
        var hours = CancellationHours();
        TempData["PageMessage"] = session > 0 && experts.CancelForCandidate(UserId, session, hours)
            ? "Coaching session cancelled." : $"You can cancel an upcoming session at least {hours} hours before it starts.";
        return RedirectToAction(nameof(Sessions));
    }

    private int CancellationHours() => CvAnalysisPolicy.ReadLimit(admin.Settings("schedule"), "cancel-window", 24, 1, 168);

    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Join(int session)
    {
        if (session <= 0) return NotFound();
        var booking = experts.Sessions(UserId, asExpert: false, id: session).SingleOrDefault();
        if (booking is null) return NotFound();
        if (booking.MeetingLinkAt(DateTime.UtcNow) is string link) return Redirect(link);

        TempData["PageMessage"] = "You can join a confirmed session during its scheduled time.";
        return RedirectToAction(nameof(Sessions));
    }

    [HttpGet]
    public IActionResult Notes(int? session)
    {
        if (session is null) return RedirectToAction(nameof(Sessions));
        var booking=experts.Sessions(UserId,asExpert:false,id:session).SingleOrDefault();
        return booking is null ? NotFound() : Render("expert-notes",booking);
    }

    private ExpertBookingDraft? Draft(int expert,DateTimeOffset? start)
    {
        if (start is null || experts.Find(expert) is not { } card
            || experts.Slots(expert,ExpertController.BookingDays(admin)).FirstOrDefault(slot=>slot.StartsUtc==start.Value.UtcDateTime) is not { } selected
            || (selected.Price ?? card.Price) is null)
            return null;
        return new ExpertBookingDraft(card with { Price=selected.Price ?? card.Price,
            Currency=selected.Currency ?? card.Currency,Duration=(int)(selected.EndsUtc-selected.StartsUtc).TotalMinutes },
            start.Value.UtcDateTime,Title:selected.Title,Description:selected.Description);
    }

    private IActionResult Calendar(int expert,string message)
    {
        TempData["PageMessage"]=message;
        return expert > 0 ? RedirectToAction(nameof(ExpertController.BookASession), "Expert", new { expert })
            : RedirectToAction(nameof(ExpertController.FindExperts), "Expert");
    }

    private IActionResult Render(string page,object model) => View($"~/Views/JobSeeker/{page}.cshtml",model);
    private IActionResult TrainingRequired()
    {
        TempData["PageMessage"] = "Finish your preparation journey before booking with an expert.";
        return LocalRedirect(seeker.Journey(UserId).NextPage);
    }
    private static bool Valid(string? focus,string? notes)=>Focuses.Contains(focus) && (notes is null || notes.Length<=4000);
}
