using System.Globalization;

namespace SpeakUp.Models;

public static class ExpertDisplay
{
    public static string Initials(string name) =>
        string.Concat(name.Split(' ',StringSplitOptions.RemoveEmptyEntries).Take(2).Select(part => part[0]));

    public static string Money(decimal? amount,string currency) => amount is null ? "Price unavailable" :
        currency == "USD" ? amount.Value.ToString("$#,0.##",CultureInfo.InvariantCulture) : $"{currency} {amount:0.##}";

    public static string Rating(double? rating) => rating?.ToString("0.0",CultureInfo.InvariantCulture) ?? "—";

    public static readonly IReadOnlyDictionary<string,string> Zones = new Dictionary<string,string>
    {
        ["Asia/Amman"] = "Amman Time (Asia/Amman)",
        ["America/New_York"] = "Eastern Time (ET)",
        ["America/Los_Angeles"] = "Pacific Time (PT)",
        ["Europe/Paris"] = "Central European Time (CET)",
        ["UTC"] = "UTC"
    };

    public static TimeZoneInfo Zone(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.Utc; }
        catch (InvalidTimeZoneException) { return TimeZoneInfo.Utc; }
    }
}

public record ExpertCard(int Id,string Name,string? Title,string? Company,string? Location,int? Experience,
    string? Bio,decimal? Price,string Currency,int Duration,string? SpecialtyText,double? Rating,int ReviewCount)
{
    public string Initials => ExpertDisplay.Initials(Name);
    public string PriceText => ExpertDisplay.Money(Price,Currency);
    public string[] Specialties => SpecialtyText?.Split(", ",StringSplitOptions.RemoveEmptyEntries) ?? [];
    public string Heading => string.Join(" · ",new[] { Title,Company }.Where(value=>!string.IsNullOrWhiteSpace(value)));
}

public record ExpertWeeklyHours(int Day,TimeOnly Starts,TimeOnly Ends,string TimeZone);
public record ExpertBlockedDate(DateOnly Date,string? Note);
public record ExpertAvailabilityView(string TimeZone,int Duration,IReadOnlyList<ExpertWeeklyHours> Hours,IReadOnlyList<ExpertBlockedDate> Blocks);
public record ExpertTimeSlot(DateTime StartsUtc,DateTime EndsUtc,string Title = "Portfolio review",decimal? Price = null,
    string? Currency = null,string? Description = null);
public record ExpertCalendar(ExpertCard Expert,IReadOnlyList<ExpertTimeSlot> Slots);
public record ExpertPublicProfile(ExpertCard Expert,IReadOnlyList<ExpertReview> Reviews,ExpertTimeSlot? NextSlot,int AvailableThisWeek,
    IReadOnlyList<ExpertTimeSlot>? PublishedSessions = null);
public record ExpertReview(int Rating,string? Text,string Reviewer,string Session,DateTime CreatedAt);

public record ExpertBooking(int Id,int CandidateId,int ExpertId,string Title,string Candidate,string ExpertName,
    DateTime StartsUtc,DateTime EndsUtc,string Status,decimal? Price,string Currency,string? Focus,
    string? CandidateNotes,string? ExpertNotes,string? MeetingUrl)
{
    public int Minutes => Math.Max(1,(int)(EndsUtc-StartsUtc).TotalMinutes);
    public DateTime LocalStart(string zone = "Asia/Amman") => TimeZoneInfo.ConvertTimeFromUtc(StartsUtc,ExpertDisplay.Zone(zone));
    public string Label => Status switch
    {
        "booked" => "Awaiting acceptance",
        "no_show" => "No show",
        _ => AdminText.Label(Status)
    };
    public string Filter => Status switch
    {
        "booked" => "requested",
        "confirmed" when EndsUtc >= DateTime.UtcNow => "upcoming",
        "completed" => "completed",
        _ => "past"
    };
    public string? SafeMeetingUrl => Uri.TryCreate(MeetingUrl,UriKind.Absolute,out var uri)
        && uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo) ? uri.AbsoluteUri : null;

    public string? MeetingLinkAt(DateTime utcNow) =>
        Status == "confirmed" && StartsUtc <= utcNow && utcNow < EndsUtc ? SafeMeetingUrl : null;
}

public record ExpertWorkspace(ExpertCard Expert,ExpertAvailabilityView Availability,IReadOnlyList<ExpertBooking> Sessions,
    IReadOnlyList<ExpertReview> Reviews,int BookedThisWeek,int FreeThisWeek);

public record ExpertBookingDraft(ExpertCard Expert,DateTime StartsUtc,string? Focus = null,string? Notes = null,
    string Title = "Portfolio review",string? Description = null)
{
    public string StartsValue => StartsUtc.ToString("O",CultureInfo.InvariantCulture);
    public DateTime LocalStart => TimeZoneInfo.ConvertTimeFromUtc(StartsUtc,ExpertDisplay.Zone("Asia/Amman"));
}
