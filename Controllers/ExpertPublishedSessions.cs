using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

public partial class ExpertController
{
    [HttpGet, Authorize(Roles = "expert")]
    public IActionResult ManageSessions(int? edit)
    {
        var profile=experts.Find(UserId,owner:true);
        if (profile is null) return NotFound();
        var zone=experts.Availability(UserId).TimeZone;
        var sessions=experts.PublishedSessions(UserId);
        var input=new ExpertSessionInput { Currency=profile.Currency == "JD" ? "JOD" : profile.Currency,Price=profile.Price,Duration=profile.Duration };
        if (edit.HasValue)
        {
            var session=sessions.SingleOrDefault(item=>item.Id==edit.Value);
            if (session is null) return NotFound();
            if (session.HasBooking || session.StartsUtc<=DateTime.UtcNow)
                return Back(nameof(ManageSessions),"Booked and past sessions cannot be edited.");
            input=new ExpertSessionInput { Id=session.Id,Title=session.Title,Description=session.Description,
                Starts=TimeZoneInfo.ConvertTimeFromUtc(session.StartsUtc,ExpertDisplay.Zone(zone)),Duration=session.Duration,
                Price=session.Price,Currency=session.Currency,IsPublished=session.Published };
        }
        return PageView("manage-sessions",new ExpertSessionManagement(input,sessions,zone,BookingDays(admin)));
    }

    [HttpPost, Authorize(Roles = "expert")]
    public IActionResult SaveSession(ExpertSessionInput input)
    {
        if (experts.Find(UserId,owner:true) is null) return NotFound();
        var zoneName=experts.Availability(UserId).TimeZone;
        var zone=ExpertDisplay.Zone(zoneName);
        var local=input.Starts is DateTime starts ? DateTime.SpecifyKind(starts,DateTimeKind.Unspecified) : (DateTime?)null;
        DateTime? utc=local.HasValue && !zone.IsInvalidTime(local.Value) && !zone.IsAmbiguousTime(local.Value)
            ? TimeZoneInfo.ConvertTimeToUtc(local.Value,zone) : null;
        if (!ModelState.IsValid || input.Id<0 || string.IsNullOrWhiteSpace(input.Title) || input.Duration is not (30 or 45 or 60)
            || input.Price is decimal price && decimal.Round(price,2)!=price
            || utc is null || utc<=DateTime.UtcNow || utc.Value.AddMinutes(input.Duration)>DateTime.UtcNow.AddDays(BookingDays(admin)))
        {
            ViewData["SessionError"]=$"Enter a title, price and valid future time within the next {BookingDays(admin)} days.";
            return PageView("manage-sessions",new ExpertSessionManagement(input,experts.PublishedSessions(UserId),zoneName,BookingDays(admin)));
        }
        if (input.IsPublished && experts.Availability(UserId).Blocks.Any(block=>block.Date==DateOnly.FromDateTime(local!.Value)))
        {
            ViewData["SessionError"]="This date is blocked in your availability. Choose another date or remove the block first.";
            return PageView("manage-sessions",new ExpertSessionManagement(input,experts.PublishedSessions(UserId),zoneName,BookingDays(admin)));
        }
        if (!experts.SavePublishedSession(UserId,input,utc.Value))
        {
            ViewData["SessionError"]="This time overlaps another session, or the session already has a booking. Choose another time.";
            return PageView("manage-sessions",new ExpertSessionManagement(input,experts.PublishedSessions(UserId),zoneName,BookingDays(admin)));
        }
        return Back(nameof(ManageSessions),input.IsPublished ? "Session published. You can add another session below." : "Session saved as a draft.");
    }

    [HttpPost, Authorize(Roles = "expert")]
    public IActionResult DeleteSession(int session) => Back(nameof(ManageSessions),session>0 && experts.DeletePublishedSession(UserId,session)
        ? "Session deleted." : "This session cannot be deleted because it has a booking.");
}
