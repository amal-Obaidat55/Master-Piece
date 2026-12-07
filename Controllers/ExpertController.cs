using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SpeakUp.Models;
using System.Text.Json;

namespace SpeakUp.Controllers;

[Route("Expert")]
public class ExpertController(Profiles profiles, AdminStore admin, ExpertStore experts, JobSeekerStore seeker) : SiteController
{
    [HttpGet("")]
    public IActionResult Index() => RedirectToAction(nameof(Page), new { page = "expert-dashboard" });

    [HttpGet("{page:regex(^[[a-z0-9-]]+$)}.html")]
    public IActionResult Page(string page,int? expert,int? session,string? q)
    {
        if (page=="find-experts")
        {
            var search=q?.Trim();
            var directory=experts.Directory();
            if (!string.IsNullOrWhiteSpace(search))
                directory=directory.Where(item=>$"{item.Name} {item.Heading} {item.SpecialtyText}".Contains(search,StringComparison.OrdinalIgnoreCase)).ToList();
            ViewData["ExpertSearch"]=search;
            return PageView(page,directory);
        }
        if (page is "expert-profile" or "book-a-session")
        {
            if (page == "book-a-session" && User.IsInRole("job_seeker") && !seeker.Journey(UserId).Unlocked)
            {
                TempData["PageMessage"] = "Finish your preparation journey before booking with an expert.";
                return LocalRedirect("/Job%20seeker/" + seeker.Journey(UserId).NextPage);
            }
            var id=expert ?? (User.IsInRole("expert") ? UserId : experts.Directory().FirstOrDefault()?.Id);
            if (id is null) return RedirectToAction(nameof(Page),new { page="find-experts" });
            var card=experts.Find(id.Value,page=="expert-profile" && User.IsInRole("expert") && UserId==id);
            if (card is null) return NotFound();
            IReadOnlyList<ExpertTimeSlot> slots=card.Price is null || admin.Settings("schedule").On("pause-bookings")
                || !admin.Settings("platform").On("seeker-bookings",true)
                ? [] : experts.Slots(id.Value,page=="expert-profile" ? 7 : BookingDays(admin));
            return page=="book-a-session"
                ? PageView(page,new ExpertCalendar(card,slots))
                : PageView(page,new ExpertPublicProfile(card,experts.Reviews(id.Value),slots.FirstOrDefault(),slots.Count));
        }
        if (!User.IsInRole("expert")) return UserId==0 ? Challenge() : Forbid();
        var profile=experts.Find(UserId,owner:true);
        if (profile is null) return NotFound();
        switch (page)
        {
            case "expert-dashboard":
            case "expert-reviews":
                ViewData["Welcome"]=admin.Welcome("expert");
                var bookings=experts.Sessions(UserId,asExpert:true);
                var now=DateTime.UtcNow;
                var booked=bookings.Count(item=>item.StartsUtc>=now && item.StartsUtc<now.AddDays(7)
                    && item.Status is "booked" or "confirmed");
                return PageView(page,new ExpertWorkspace(profile,experts.Availability(UserId),bookings,experts.Reviews(UserId),
                    booked,experts.Slots(UserId,7).Count));
            case "expert-account": return PageView(page,profiles.Expert(UserId));
            case "expert-availability": return PageView(page,experts.Availability(UserId));
            case "expert-sessions":
                ViewData["ExpertTimeZone"]=experts.Availability(UserId).TimeZone;
                return PageView(page,experts.Sessions(UserId,asExpert:true));
            case "expert-session-details":
                if (session is null) return RedirectToAction(nameof(Page),new { page="expert-sessions" });
                ViewData["ExpertTimeZone"]=experts.Availability(UserId).TimeZone;
                var booking=experts.Sessions(UserId,asExpert:true,id:session).SingleOrDefault();
                return booking is null ? NotFound() : PageView(page,booking);
            default: return NotFound();
        }
    }

    [Authorize(Roles = "expert")]
    [HttpPost("save-profile")]
    public IActionResult SaveProfile(ExpertProfile profile)
    {
        if (!ModelState.IsValid || profile.Duration is not (30 or 45 or 60)
            || (profile.Specialties ?? "").Split(',').Any(value => value.Trim().Length > 120))
        {
            TempData["PageMessage"] = "Check your profile details and specialties.";
            return PageView("expert-account", profile);
        }
        profiles.SaveExpert(UserId, profile);
        TempData["PageMessage"] = "Expert profile saved.";
        return RedirectToAction(nameof(Page), new { page = "expert-account" });
    }

    [Authorize(Roles = "expert")]
    [HttpPost("save-availability")]
    public IActionResult SaveAvailability(string? timezone,int duration,string? blocked)
    {
        var previous=experts.Availability(UserId);
        if (!ModelState.IsValid || timezone is null || !ExpertDisplay.Zones.ContainsKey(timezone) && timezone!=previous.TimeZone
            || duration is not (30 or 45 or 60) || blocked?.Length>24000)
            return Back("expert-availability","Choose a valid time zone and duration.");

        List<ExpertBlockedDate> blocks;
        try { blocks=JsonSerializer.Deserialize<List<ExpertBlockedDate>>(blocked ?? "[]",JsonSerializerOptions.Web) ?? []; }
        catch (JsonException) { return Back("expert-availability","Check the blocked dates."); }
        if (blocks.Count>100 || blocks.Any(item=>item is null || item.Date.Year<1900 || item.Note?.Length>300)
            || blocks.Select(item=>item.Date).Distinct().Count()!=blocks.Count)
            return Back("expert-availability","Enter up to 100 unique blocked dates.");

        var days=new[] {"Monday","Tuesday","Wednesday","Thursday","Friday","Saturday","Sunday"};
        var hours=new List<ExpertWeeklyHours>();
        for (var i=0;i<days.Length;i++)
        {
            var day=days[i];
            if (!Request.Form.ContainsKey("day-"+day)) continue;
            var key=day.ToLowerInvariant();
            if (!TimeOnly.TryParse(Request.Form[key+"-from"],out var start) ||
                !TimeOnly.TryParse(Request.Form[key+"-to"],out var end) || end<=start || (end-start).TotalMinutes<duration)
                return Back("expert-availability",$"Enter enough available time on {day} for a session.");
            hours.Add(new ExpertWeeklyHours(i+1,start,end,timezone));
        }
        experts.SaveAvailability(UserId,new ExpertAvailabilityView(timezone,duration,hours,blocks));
        return Back("expert-availability","Availability saved.");
    }

    [Authorize(Roles = "expert")]
    [HttpPost("respond-to-session")]
    public IActionResult Respond(int booking,string action,string? notes,string? meetingUrl,bool details)
    {
        meetingUrl=string.IsNullOrWhiteSpace(meetingUrl) ? null : meetingUrl.Trim();
        var isMeetingValid=meetingUrl is null || meetingUrl.Length<=1000
            && Uri.TryCreate(meetingUrl,UriKind.Absolute,out var uri)
            && uri.Scheme==Uri.UriSchemeHttps && uri.UserInfo.Length==0;
        var valid=booking>0 && (action is "accept" or "decline" or "complete" or "details")
            && (notes is null || notes.Length<=6000) && isMeetingValid;
        var saved=valid && experts.Respond(UserId,booking,action,notes?.Trim(),meetingUrl);
        var message=saved ? "Session updated." : "Check the session status, notes and HTTPS meeting link.";
        return Back(details ? "expert-session-details" : "expert-sessions",message,details ? booking : null);
    }

    private IActionResult Back(string page,string message,int? session=null)
    {
        TempData["PageMessage"]=message;
        return RedirectToAction(nameof(Page),new { page,session });
    }

    internal static int BookingDays(AdminStore admin) =>
        int.TryParse(admin.Settings("schedule").Get("booking-window","30 days ahead").Split(' ')[0],out var days)
        ? Math.Clamp(days,1,90) : 30;
}
