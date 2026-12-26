using Microsoft.Data.SqlClient;

namespace SpeakUp.Models;

public partial class ExpertStore(Database database)
{
    private const string ExpertSelect = """
        SELECT p.UserId, CONCAT(u.FirstName,' ',u.LastName),p.Headline,p.Organization,p.Location,p.YearsExperience,
            p.Bio,p.HourlyRate,p.Currency,COALESCE(p.SessionMinutes,45),
            (SELECT STRING_AGG(CONVERT(nvarchar(max),s.Specialty),', ') WITHIN GROUP (ORDER BY s.Specialty)
             FROM dbo.ExpertSpecialties s WHERE s.ExpertUserId=p.UserId),
            stats.Rating,stats.Reviews
        FROM dbo.ExpertProfiles p JOIN dbo.Users u ON u.UserId=p.UserId
        OUTER APPLY (
            SELECT AVG(CONVERT(float,r.Rating)) AS Rating,COUNT(*) AS Reviews
            FROM dbo.ExpertReviews r WHERE r.ExpertUserId=p.UserId
        ) stats
        WHERE u.IsActive=1 AND u.Role='expert'
            AND NOT EXISTS (SELECT 1 FROM dbo.ContentBlocks b WHERE b.AudienceRole='admin'
                AND b.ContentKey=CONCAT('account-review:',u.UserId) AND b.IsPublished=0)
        """;

    public List<ExpertCard> Directory() => Read(ExpertSelect + """

        AND p.IsListed=1 ORDER BY stats.Rating DESC, u.FirstName,u.LastName,p.UserId
        """, MapExpert);

    public ExpertCard? Find(int id,bool owner = false)
    {
        using var connection=database.Open();
        return Find(connection,null,id,owner);
    }

    private static ExpertCard? Find(SqlConnection connection,SqlTransaction? transaction,int id,bool owner = false) =>
        Read(connection,transaction,ExpertSelect + " AND p.UserId=@id AND (p.IsListed=1 OR @owner=1)",
            MapExpert,("@id",id),("@owner",owner)).SingleOrDefault();

    public ExpertAvailabilityView Availability(int expert)
    {
        using var connection=database.Open();
        return Availability(connection,null,expert);
    }

    private static ExpertAvailabilityView Availability(SqlConnection connection,SqlTransaction? transaction,int expert)
    {
        var profile=Read(connection,transaction,"""
            SELECT AvailabilityTimeZone,COALESCE(SessionMinutes,45) FROM dbo.ExpertProfiles WHERE UserId=@expert
            """,r=>(Zone:Text(r,0),Duration:r.GetInt32(1)),("@expert",expert)).Single();
        var hours=Read(connection,transaction,"""
            SELECT DayOfWeek,StartTime,EndTime,TimeZone FROM dbo.ExpertAvailability
            WHERE ExpertUserId=@expert AND IsActive=1 ORDER BY DayOfWeek,StartTime
            """,r=>new ExpertWeeklyHours(r.GetByte(0),TimeOnly.FromTimeSpan(r.GetTimeSpan(1)),TimeOnly.FromTimeSpan(r.GetTimeSpan(2)),
                r.GetString(3)),("@expert",expert));
        var blocks=Read(connection,transaction,"""
            SELECT BlockedDate,Note FROM dbo.ExpertBlockedDates WHERE ExpertUserId=@expert ORDER BY BlockedDate
            """,r=>new ExpertBlockedDate(DateOnly.FromDateTime(r.GetDateTime(0)),Text(r,1)),("@expert",expert));
        var duration=profile.Duration is 30 or 45 or 60 ? profile.Duration : 45;
        return new ExpertAvailabilityView(profile.Zone ?? hours.FirstOrDefault()?.TimeZone ?? "Asia/Amman",duration,hours,blocks);
    }

    public void SaveAvailability(int expert,ExpertAvailabilityView model)
    {
        using var connection=database.Open();
        using var transaction=connection.BeginTransaction();
        LockExpert(connection,transaction,expert);
        Write(connection,transaction,"""
            UPDATE dbo.ExpertProfiles SET AvailabilityTimeZone=@zone,SessionMinutes=@duration WHERE UserId=@expert;
            DELETE dbo.ExpertAvailability WHERE ExpertUserId=@expert;
            DELETE dbo.ExpertBlockedDates WHERE ExpertUserId=@expert;
            """,("@expert",expert),("@zone",model.TimeZone),("@duration",model.Duration));
        foreach (var day in model.Hours)
            Write(connection,transaction,"""
                INSERT dbo.ExpertAvailability (ExpertUserId,DayOfWeek,StartTime,EndTime,TimeZone)
                VALUES (@expert,@day,@start,@end,@zone)
                """,("@expert",expert),("@day",day.Day),("@start",day.Starts.ToTimeSpan()),("@end",day.Ends.ToTimeSpan()),("@zone",day.TimeZone));
        foreach (var block in model.Blocks)
            Write(connection,transaction,"""
                INSERT dbo.ExpertBlockedDates (ExpertUserId,BlockedDate,Note) VALUES (@expert,@date,@note)
                """,("@expert",expert),("@date",block.Date.ToDateTime(TimeOnly.MinValue)),("@note",block.Note));
        transaction.Commit();
    }

    public List<ExpertReview> Reviews(int expert) => Read("""
        SELECT r.Rating,r.ReviewText,CONCAT(u.FirstName,' ',LEFT(u.LastName,1),'.'),b.Title,r.CreatedAt
        FROM dbo.ExpertReviews r JOIN dbo.Users u ON u.UserId=r.CandidateUserId
        JOIN dbo.ExpertBookings b ON b.BookingId=r.BookingId
        WHERE r.ExpertUserId=@expert ORDER BY r.CreatedAt DESC,r.ReviewId DESC
        """,r=>new ExpertReview(r.GetByte(0),Text(r,1),r.GetString(2),r.GetString(3),r.GetDateTime(4)),("@expert",expert));

    public List<ExpertBooking> Sessions(int user,bool asExpert,int? id=null) => Read("""
        SELECT b.BookingId,b.CandidateUserId,b.ExpertUserId,b.Title,CONCAT(c.FirstName,' ',c.LastName),
            CONCAT(u.FirstName,' ',u.LastName),b.StartsAt,b.EndsAt,b.Status,b.Price,COALESCE(b.Currency,p.Currency),
            b.Focus,b.CandidateNotes,b.ExpertNotes,b.MeetingUrl
        FROM dbo.ExpertBookings b JOIN dbo.Users c ON c.UserId=b.CandidateUserId
        JOIN dbo.Users u ON u.UserId=b.ExpertUserId JOIN dbo.ExpertProfiles p ON p.UserId=b.ExpertUserId
        WHERE ((@asExpert=1 AND b.ExpertUserId=@user) OR (@asExpert=0 AND b.CandidateUserId=@user))
            AND (@id IS NULL OR b.BookingId=@id)
        ORDER BY b.StartsAt DESC,b.BookingId DESC
        """,r=>new ExpertBooking(r.GetInt32(0),r.GetInt32(1),r.GetInt32(2),r.GetString(3),r.GetString(4).Trim(),r.GetString(5).Trim(),
            Utc(r.GetDateTime(6)),Utc(r.GetDateTime(7)),r.GetString(8),r.IsDBNull(9)?null:r.GetDecimal(9),r.GetString(10),
            Text(r,11),Text(r,12),Text(r,13),Text(r,14)),("@user",user),("@asExpert",asExpert),("@id",id));

    public IReadOnlyList<ExpertTimeSlot> Slots(int expert,int days)
    {
        using var connection=database.Open();
        var now=DateTime.UtcNow;
        return Slots(connection,null,expert,now,now.AddDays(days));
    }

    private static IReadOnlyList<ExpertTimeSlot> Slots(SqlConnection connection,SqlTransaction? transaction,int expert,DateTime from,DateTime until)
    {
        var calendar=Availability(connection,transaction,expert);
        var bookings=Read(connection,transaction,"""
            SELECT StartsAt,EndsAt FROM dbo.ExpertBookings WHERE ExpertUserId=@expert
                AND Status IN ('booked','confirmed','completed','no_show') AND StartsAt<@until AND EndsAt>@from
            """,r=>new ExpertTimeSlot(Utc(r.GetDateTime(0)),Utc(r.GetDateTime(1))),("@expert",expert),("@from",from),("@until",until));
        var blocked=calendar.Blocks.Select(item=>item.Date).ToHashSet();
        var published=Read(connection,transaction,"""
            SELECT StartsAt,EndsAt,Title,Price,Currency,Description FROM dbo.ExpertPublishedSessions
            WHERE ExpertUserId=@expert AND IsPublished=1 AND StartsAt>=@from AND EndsAt<=@until
            """,r=>new ExpertTimeSlot(Utc(r.GetDateTime(0)),Utc(r.GetDateTime(1)),r.GetString(2),r.GetDecimal(3),r.GetString(4),Text(r,5)),
            ("@expert",expert),("@from",from),("@until",until));
        var result=new List<ExpertTimeSlot>();
        foreach (var hours in calendar.Hours)
        {
            var zone=ExpertDisplay.Zone(hours.TimeZone);
            var first=DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(from,zone));
            var last=DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(until,zone));
            for (var date=first;date<=last;date=date.AddDays(1))
            {
                if (((int)date.DayOfWeek+6)%7+1!=hours.Day || blocked.Contains(date)) continue;
                var ends=date.ToDateTime(hours.Ends);
                for (var start=date.ToDateTime(hours.Starts);start.AddMinutes(calendar.Duration)<=ends;start=start.AddMinutes(calendar.Duration))
                {
                    if (zone.IsInvalidTime(start) || zone.IsAmbiguousTime(start)) continue;
                    var utc=TimeZoneInfo.ConvertTimeToUtc(start,zone);
                    var end=utc.AddMinutes(calendar.Duration);
                    if (utc>=from && end<=until && !bookings.Any(b=>b.StartsUtc<end && b.EndsUtc>utc)
                        && !published.Any(s=>s.StartsUtc<end && s.EndsUtc>utc))
                        result.Add(new ExpertTimeSlot(utc,end));
                }
            }
        }
        result.AddRange(published.Where(s=>!bookings.Any(b=>b.StartsUtc<s.EndsUtc && b.EndsUtc>s.StartsUtc)
            && !blocked.Contains(DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(s.StartsUtc,ExpertDisplay.Zone(calendar.TimeZone))))));
        return result.Distinct().OrderBy(x=>x.StartsUtc).ToArray();
    }

    public int? Book(int candidate,int expert,DateTime startsUtc,string focus,string? notes,decimal expectedPrice,int expectedMinutes,int days,
        string? expectedCurrency = null)
    {
        using var connection=database.Open();
        using var transaction=connection.BeginTransaction();
        using (var candidateLock=Database.Command(connection,"""
            SELECT UserId FROM dbo.JobSeekerProfiles WITH (UPDLOCK,HOLDLOCK) WHERE UserId=@candidate
            """,("@candidate",candidate)))
        {
            candidateLock.Transaction=transaction;
            if (candidateLock.ExecuteScalar() is null) return null;
        }
        using (var eligibility = Database.Command(connection,
            "SELECT 1 FROM dbo.CandidateJourney WHERE UserId=@candidate AND Unlocked=1", ("@candidate",candidate)))
        {
            eligibility.Transaction = transaction;
            if (eligibility.ExecuteScalar() is null) return null;
        }
        LockExpert(connection,transaction,expert);
        var existing=Read(connection,transaction,"""
            SELECT BookingId FROM dbo.ExpertBookings WHERE CandidateUserId=@candidate AND ExpertUserId=@expert
                AND StartsAt=@starts AND Status IN ('booked','confirmed')
            """,r=>r.GetInt32(0),("@candidate",candidate),("@expert",expert),("@starts",startsUtc)).FirstOrDefault();
        if(existing>0)
        {
            transaction.Commit();
            return existing;
        }
        var profile=Find(connection,transaction,expert);
        if (profile is null) return null;
        var now=DateTime.UtcNow;
        var slot=Slots(connection,transaction,expert,now,now.AddDays(days)).FirstOrDefault(x=>x.StartsUtc==startsUtc);
        if (slot is null) return null;
        if ((slot.Price ?? profile.Price) is not decimal price || price!=expectedPrice
            || (int)(slot.EndsUtc-slot.StartsUtc).TotalMinutes!=expectedMinutes
            || expectedCurrency is not null && expectedCurrency!=(slot.Currency ?? profile.Currency)) return null;
        using var command=Database.Command(connection,"""
            INSERT dbo.ExpertBookings (CandidateUserId,ExpertUserId,Title,StartsAt,EndsAt,CandidateNotes,Focus,Price,Currency)
            OUTPUT INSERTED.BookingId
            SELECT @candidate,@expert,@title,@starts,@ends,@notes,@focus,@price,@currency
            WHERE NOT EXISTS (
                SELECT 1 FROM dbo.ExpertBookings WHERE CandidateUserId=@candidate AND Status IN ('booked','confirmed')
                    AND StartsAt<@ends AND EndsAt>@starts
            );
            """,("@candidate",candidate),("@expert",expert),("@starts",slot.StartsUtc),("@ends",slot.EndsUtc),
            ("@notes",notes),("@focus",focus),("@price",price),("@currency",slot.Currency ?? profile.Currency),("@title",slot.Title));
        command.Transaction=transaction;
        if (command.ExecuteScalar() is not int id) return null;
        Notify(connection,transaction,expert,"New coaching request","A job seeker requested a coaching session.",
            $"/Expert/SessionDetails?session={id}");
        transaction.Commit();
        return id;
    }

    public bool Respond(int expert,int booking,string action,string? notes,string? meetingUrl)
    {
        using var connection=database.Open();
        using var transaction=connection.BeginTransaction();
        var status=action switch { "accept"=>"confirmed","decline"=>"cancelled","complete"=>"completed",_=>"" };
        using var command=Database.Command(connection,"""
            UPDATE dbo.ExpertBookings SET Status=CASE WHEN @action='details' THEN Status ELSE @status END,
                ExpertNotes=CASE WHEN @action IN ('details','complete') THEN @notes ELSE ExpertNotes END,
                MeetingUrl=CASE WHEN @action IN ('details','complete') THEN @meeting ELSE MeetingUrl END
            OUTPUT inserted.CandidateUserId
            WHERE BookingId=@booking AND ExpertUserId=@expert AND (
                (@action='accept' AND Status='booked' AND StartsAt>SYSUTCDATETIME()) OR
                (@action='decline' AND Status='booked') OR
                (@action='complete' AND Status='confirmed' AND StartsAt<=SYSUTCDATETIME()) OR
                (@action='details' AND Status IN ('confirmed','completed'))
            );
            """,("@action",action),("@status",status),("@notes",notes),("@meeting",meetingUrl),
            ("@booking",booking),("@expert",expert));
        command.Transaction=transaction;
        if (command.ExecuteScalar() is not int candidate) return false;
        if (action!="details")
            Notify(connection,transaction,candidate,"Coaching session updated",
                $"Your coaching session was {status}.","/Coaching/Sessions");
        transaction.Commit();
        return true;
    }

    public bool CancelForCandidate(int candidate, int booking, int noticeHours)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        using var cancel = Database.Command(connection, """
            UPDATE dbo.ExpertBookings SET Status='cancelled'
            OUTPUT inserted.ExpertUserId
            WHERE BookingId=@booking AND CandidateUserId=@candidate AND Status IN ('booked','confirmed')
                AND StartsAt>=DATEADD(hour,@noticeHours,SYSUTCDATETIME())
            """, ("@booking", booking), ("@candidate", candidate), ("@noticeHours", noticeHours));
        cancel.Transaction = transaction;
        if (cancel.ExecuteScalar() is not int expert) return false;
        Notify(connection, transaction, expert, "Coaching session cancelled", "The candidate cancelled a coaching session.",
            $"/Expert/SessionDetails?session={booking}");
        transaction.Commit();
        return true;
    }

    private static void LockExpert(SqlConnection connection,SqlTransaction transaction,int expert)
    {
        using var command=Database.Command(connection,"""
            SELECT UserId FROM dbo.ExpertProfiles WITH (UPDLOCK,HOLDLOCK) WHERE UserId=@expert
            """,("@expert",expert));
        command.Transaction=transaction;
        command.ExecuteScalar();
    }

    private static void Notify(SqlConnection connection,SqlTransaction transaction,int user,string title,string message,string url)
        => Write(connection,transaction,"""
            INSERT dbo.Notifications (UserId,Title,Message,TargetUrl) VALUES (@user,@title,@message,@url)
            """,("@user",user),("@title",title),("@message",message),("@url",url));

    private List<T> Read<T>(string sql,Func<SqlDataReader,T> map,params (string,object?)[] parameters)
    {
        using var connection=database.Open();
        return Read(connection,null,sql,map,parameters);
    }

    private static List<T> Read<T>(SqlConnection connection,SqlTransaction? transaction,string sql,Func<SqlDataReader,T> map,
        params (string,object?)[] parameters)
    {
        using var command=Database.Command(connection,sql,parameters);
        command.Transaction=transaction;
        using var reader=command.ExecuteReader();
        var result=new List<T>();
        while(reader.Read()) result.Add(map(reader));
        return result;
    }

    private static void Write(SqlConnection connection,SqlTransaction transaction,string sql,params (string,object?)[] parameters)
    {
        using var command=Database.Command(connection,sql,parameters);
        command.Transaction=transaction;
        command.ExecuteNonQuery();
    }

    private static ExpertCard MapExpert(SqlDataReader r) => new(r.GetInt32(0),r.GetString(1).Trim(),Text(r,2),Text(r,3),Text(r,4),
        r.IsDBNull(5)?null:r.GetInt32(5),Text(r,6),r.IsDBNull(7)?null:r.GetDecimal(7),r.GetString(8),r.GetInt32(9),
        Text(r,10),r.IsDBNull(11)?null:r.GetDouble(11),r.GetInt32(12));

    private static string? Text(SqlDataReader r,int index) => r.IsDBNull(index)?null:r.GetString(index);
    private static DateTime Utc(DateTime date) => DateTime.SpecifyKind(date,DateTimeKind.Utc);
}
