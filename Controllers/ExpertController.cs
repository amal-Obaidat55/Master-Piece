using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SpeakUp.Models;
using System.Text.Json;

namespace SpeakUp.Controllers;

public partial class ExpertController(Profiles profiles, AdminStore admin, ExpertStore experts, JobSeekerStore seeker) : WorkspaceSubscriptionControllerBase
{
    [HttpGet]
    public IActionResult Index() => RedirectToAction(nameof(Dashboard));

    [HttpGet]
    public IActionResult FindExperts(string? q)
    {
        var search=q?.Trim();
        var directory=experts.Directory();
        if (!string.IsNullOrWhiteSpace(search))
            directory=directory.Where(item=>$"{item.Name} {item.Heading} {item.SpecialtyText}".Contains(search,StringComparison.OrdinalIgnoreCase)).ToList();
        ViewData["ExpertSearch"]=search;
        return PageView("find-experts", directory);
    }

    [HttpGet]
    public IActionResult Profile(int? expert) => PublicProfile("expert-profile", expert);

    [HttpGet]
    public IActionResult BookASession(int? expert) => PublicProfile("book-a-session", expert);

    private IActionResult PublicProfile(string page, int? expert)
    {
        if (page == "book-a-session" && User.IsInRole("job_seeker") && !seeker.Journey(UserId).Unlocked)
        {
            TempData["PageMessage"] = "Finish your preparation journey before booking with an expert.";
            return LocalRedirect(seeker.Journey(UserId).NextPage);
        }
        var id=expert ?? (User.IsInRole("expert") ? UserId : experts.Directory().FirstOrDefault()?.Id);
        if (id is null) return RedirectToAction(nameof(FindExperts));
        var card=experts.Find(id.Value,page=="expert-profile" && User.IsInRole("expert") && UserId==id);
        if (card is null) return NotFound();
        IReadOnlyList<ExpertTimeSlot> slots=admin.Settings("schedule").On("pause-bookings")
            || !admin.Settings("platform").On("seeker-bookings",true)
            ? [] : experts.Slots(id.Value,BookingDays(admin))
                .Where(slot=>slot.Price is not null || card.Price is not null).ToArray();
        return page=="book-a-session"
            ? PageView(page,new ExpertCalendar(card,slots))
            : PageView(page,new ExpertPublicProfile(card,experts.Reviews(id.Value),slots.FirstOrDefault(),
                slots.Count(slot=>slot.StartsUtc<=DateTime.UtcNow.AddDays(7)),slots.Where(slot=>slot.Price is not null).ToArray()));
    }

    [HttpGet, Authorize(Roles = "expert")]
    public IActionResult Dashboard() => Workspace("expert-dashboard");

    [HttpGet, Authorize(Roles = "expert")]
    public IActionResult Reviews() => Workspace("expert-reviews");

    private IActionResult Workspace(string page)
    {
        var profile = experts.Find(UserId, owner: true);
        if (profile is null) return NotFound();
        ViewData["Welcome"] = admin.Welcome("expert");
        var bookings = experts.Sessions(UserId, asExpert: true);
        var now = DateTime.UtcNow;
        var booked = bookings.Count(item => item.StartsUtc >= now && item.StartsUtc < now.AddDays(7)
            && item.Status is "booked" or "confirmed");
        return PageView(page, new ExpertWorkspace(profile, experts.Availability(UserId), bookings, experts.Reviews(UserId),
            booked, experts.Slots(UserId, 7).Count));
    }

    [HttpGet, Authorize(Roles = "expert")]
    public IActionResult Account() => experts.Find(UserId, owner: true) is null
        ? NotFound() : PageView("expert-account", profiles.Expert(UserId));

    [HttpGet, Authorize(Roles = "expert")]
    public IActionResult Availability() => experts.Find(UserId, owner: true) is null
        ? NotFound() : PageView("expert-availability", experts.Availability(UserId));

    [HttpGet, Authorize(Roles = "expert")]
    public IActionResult Sessions()
    {
        if (experts.Find(UserId, owner: true) is null) return NotFound();
        ViewData["ExpertTimeZone"] = experts.Availability(UserId).TimeZone;
        return PageView("expert-sessions", experts.Sessions(UserId, asExpert: true));
    }

    [HttpGet, Authorize(Roles = "expert")]
    public IActionResult SessionDetails(int? session)
    {
        if (experts.Find(UserId, owner: true) is null) return NotFound();
        if (session is null) return RedirectToAction(nameof(Sessions));
        ViewData["ExpertTimeZone"] = experts.Availability(UserId).TimeZone;
        var booking = experts.Sessions(UserId, asExpert: true, id: session).SingleOrDefault();
        return booking is null ? NotFound() : PageView("expert-session-details", booking);
    }

    [Authorize(Roles = "expert")]
    [HttpPost]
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
        return RedirectToAction(nameof(Account));
    }

    [Authorize(Roles = "expert")]
    [HttpPost]
    public IActionResult SaveAvailability(string? timezone,int duration,string? blocked)
    {
        var previous=experts.Availability(UserId);
        if (!ModelState.IsValid || timezone is null || !ExpertDisplay.Zones.ContainsKey(timezone) && timezone!=previous.TimeZone
            || duration is not (30 or 45 or 60) || blocked?.Length>24000)
            return Back(nameof(Availability),"Choose a valid time zone and duration.");

        List<ExpertBlockedDate> blocks;
        try { blocks=JsonSerializer.Deserialize<List<ExpertBlockedDate>>(blocked ?? "[]",JsonSerializerOptions.Web) ?? []; }
        catch (JsonException) { return Back(nameof(Availability),"Check the blocked dates."); }
        if (blocks.Count>100 || blocks.Any(item=>item is null || item.Date.Year<1900 || item.Note?.Length>300)
            || blocks.Select(item=>item.Date).Distinct().Count()!=blocks.Count)
            return Back(nameof(Availability),"Enter up to 100 unique blocked dates.");

        var days=new[] {"Monday","Tuesday","Wednesday","Thursday","Friday","Saturday","Sunday"};
        var hours=new List<ExpertWeeklyHours>();
        for (var i=0;i<days.Length;i++)
        {
            var day=days[i];
            if (!Request.Form.ContainsKey("day-"+day)) continue;
            var key=day.ToLowerInvariant();
            if (!TimeOnly.TryParse(Request.Form[key+"-from"],out var start) ||
                !TimeOnly.TryParse(Request.Form[key+"-to"],out var end) || end<=start || (end-start).TotalMinutes<duration)
                return Back(nameof(Availability),$"Enter enough available time on {day} for a session.");
            hours.Add(new ExpertWeeklyHours(i+1,start,end,timezone));
        }
        experts.SaveAvailability(UserId,new ExpertAvailabilityView(timezone,duration,hours,blocks));
        return Back(nameof(Availability),"Availability saved.");
    }

    [Authorize(Roles = "expert")]
    [HttpPost]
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
        return Back(details ? nameof(SessionDetails) : nameof(Sessions),message,details ? booking : null);
    }

    private IActionResult Back(string page,string message,int? session=null)
    {
        TempData["PageMessage"]=message;
        return RedirectToAction(page, new { session });
    }

    internal static int BookingDays(AdminStore admin) =>
        int.TryParse(admin.Settings("schedule").Get("booking-window","30 days ahead").Split(' ')[0],out var days)
        ? Math.Clamp(days,1,90) : 30;
}
