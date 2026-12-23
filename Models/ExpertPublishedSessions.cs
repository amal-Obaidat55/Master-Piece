using System.ComponentModel.DataAnnotations;

namespace SpeakUp.Models;

public sealed class ExpertSessionInput
{
    public int Id { get; set; }
    [Required, StringLength(120)] public string Title { get; set; } = "";
    [StringLength(2000)] public string? Description { get; set; }
    [Required] public DateTime? Starts { get; set; }
    [Range(30, 60)] public int Duration { get; set; } = 45;
    [Required, Range(typeof(decimal), "0", "999999.99")] public decimal? Price { get; set; }
    [Required, RegularExpression("^[A-Z]{3}$")] public string Currency { get; set; } = "USD";
    public bool IsPublished { get; set; } = true;
}

public sealed record ExpertPublishedSession(int Id,string Title,string? Description,DateTime StartsUtc,DateTime EndsUtc,
    decimal Price,string Currency,bool Published,bool HasBooking)
{
    public int Duration => (int)(EndsUtc-StartsUtc).TotalMinutes;
}

public sealed record ExpertSessionManagement(ExpertSessionInput Input,IReadOnlyList<ExpertPublishedSession> Sessions,
    string TimeZone,int BookingDays);

public partial class ExpertStore
{
    public List<ExpertPublishedSession> PublishedSessions(int expert) => Read("""
        SELECT s.SessionId,s.Title,s.Description,s.StartsAt,s.EndsAt,s.Price,s.Currency,s.IsPublished,
            CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.ExpertBookings b
                WHERE b.ExpertUserId=s.ExpertUserId AND b.Status<>'cancelled'
                AND b.StartsAt<s.EndsAt AND b.EndsAt>s.StartsAt) THEN 1 ELSE 0 END)
        FROM dbo.ExpertPublishedSessions s WHERE s.ExpertUserId=@expert
        ORDER BY s.StartsAt DESC,s.SessionId DESC
        """,r=>new ExpertPublishedSession(r.GetInt32(0),r.GetString(1),Text(r,2),Utc(r.GetDateTime(3)),Utc(r.GetDateTime(4)),
            r.GetDecimal(5),r.GetString(6),r.GetBoolean(7),r.GetBoolean(8)),("@expert",expert));

    public bool SavePublishedSession(int expert,ExpertSessionInput input,DateTime startsUtc)
    {
        using var connection=database.Open();
        using var transaction=connection.BeginTransaction();
        LockExpert(connection,transaction,expert);
        using var command=Database.Command(connection,"""
            IF EXISTS(SELECT 1 FROM dbo.ExpertBookings b WHERE b.ExpertUserId=@expert AND b.Status<>'cancelled'
                AND ((b.StartsAt<@ends AND b.EndsAt>@starts) OR EXISTS (
                    SELECT 1 FROM dbo.ExpertPublishedSessions s WHERE s.SessionId=@id AND s.ExpertUserId=@expert
                    AND b.StartsAt<s.EndsAt AND b.EndsAt>s.StartsAt)))
                SELECT 0;
            ELSE IF EXISTS(SELECT 1 FROM dbo.ExpertPublishedSessions WHERE ExpertUserId=@expert AND SessionId<>@id
                AND IsPublished=1 AND @published=1 AND StartsAt<@ends AND EndsAt>@starts)
                SELECT 0;
            ELSE IF @id=0
            BEGIN
                INSERT dbo.ExpertPublishedSessions (ExpertUserId,Title,Description,StartsAt,EndsAt,Price,Currency,IsPublished)
                VALUES (@expert,@title,@description,@starts,@ends,@price,@currency,@published);
                SELECT 1;
            END
            ELSE
            BEGIN
                UPDATE dbo.ExpertPublishedSessions SET Title=@title,Description=@description,StartsAt=@starts,
                    EndsAt=@ends,Price=@price,Currency=@currency,IsPublished=@published
                WHERE SessionId=@id AND ExpertUserId=@expert AND StartsAt>SYSUTCDATETIME();
                SELECT @@ROWCOUNT;
            END
            """,("@expert",expert),("@id",input.Id),("@title",input.Title.Trim()),("@description",input.Description?.Trim()),
            ("@starts",startsUtc),("@ends",startsUtc.AddMinutes(input.Duration)),("@price",input.Price),
            ("@currency",input.Currency),("@published",input.IsPublished));
        command.Transaction=transaction;
        var saved=command.ExecuteScalar() is int count && count==1;
        transaction.Commit();
        return saved;
    }

    public bool DeletePublishedSession(int expert,int session)
    {
        using var connection=database.Open();
        using var transaction=connection.BeginTransaction();
        LockExpert(connection,transaction,expert);
        using var command=Database.Command(connection,"""
            DELETE s FROM dbo.ExpertPublishedSessions s WHERE s.SessionId=@id AND s.ExpertUserId=@expert
                AND NOT EXISTS(SELECT 1 FROM dbo.ExpertBookings b WHERE b.ExpertUserId=@expert
                    AND b.Status<>'cancelled' AND b.StartsAt<s.EndsAt AND b.EndsAt>s.StartsAt);
            """,("@expert",expert),("@id",session));
        command.Transaction=transaction;
        var removed=command.ExecuteNonQuery()==1;
        transaction.Commit();
        return removed;
    }
}
