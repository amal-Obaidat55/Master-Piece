using Microsoft.Extensions.Configuration;
using SpeakUp.Models;

// Integration checks use isolated identities and remove their rows in finally. No messages are sent.
var configuration=new ConfigurationBuilder().SetBasePath(Environment.CurrentDirectory)
    .AddJsonFile("appsettings.json").AddJsonFile("appsettings.Local.json",optional:true).AddEnvironmentVariables().Build();
var database=new Database(configuration);
var store=new ExpertStore(database);
var tag="published-session-check-"+Guid.NewGuid().ToString("N");
var users=new List<int>();
var checks=0;
int User(string role)
{
    using var connection=database.Open();
    using var command=Database.Command(connection,"""
        INSERT dbo.Users (Email,PasswordHash,FirstName,LastName,Role)
        OUTPUT INSERTED.UserId VALUES (@email,'unusable-test-hash','Session','Check',@role)
        """,("@email",$"{tag}-{users.Count}@example.invalid"),("@role",role));
    var id=(int)command.ExecuteScalar()!;
    users.Add(id);
    return id;
}
void Execute(string sql,params (string,object?)[] values)
{
    using var connection=database.Open();
    using var command=Database.Command(connection,sql,values);
    command.ExecuteNonQuery();
}
void Check(bool condition,string message)
{
    if (!condition) throw new Exception(message);
    checks++;
    Console.WriteLine("PASS "+message);
}
try
{
    var expert=User("expert");
    var other=User("expert");
    var candidate=User("job_seeker");
    Execute("INSERT dbo.ExpertProfiles (UserId,HourlyRate,Currency,SessionMinutes,AvailabilityTimeZone,IsListed) VALUES (@expert,99,'USD',45,'UTC',0),(@other,99,'USD',45,'UTC',0); INSERT dbo.JobSeekerProfiles(UserId) VALUES (@candidate);",
        ("@expert",expert),("@other",other),("@candidate",candidate));
    var starts=DateTime.UtcNow.Date.AddDays(3).AddHours(10);
    var input=new ExpertSessionInput { Title="تدريب مقابلة HR",Description="Practice communication",Price=12.50m,Currency="JOD",Duration=30 };
    Check(store.SavePublishedSession(expert,input,starts),"Publish a separately priced session");
    var first=store.PublishedSessions(expert).Single();
    Check(first.Title==input.Title && first.Price==12.50m && first.Duration==30,"Preserve Unicode title, price and duration");
    input.Title="CV review";
    Check(store.SavePublishedSession(expert,input,starts.AddHours(2)),"Publish a second session");
    Check(store.PublishedSessions(expert).Count==2,"An expert owns multiple separate sessions");
    Check(!store.SavePublishedSession(expert,input,starts.AddMinutes(15)),"Reject overlapping published sessions");
    var slots=store.Slots(expert,7);
    Check(slots.Count==2 && slots[0].Price==12.50m && slots[0].Currency=="JOD" && slots[0].Title==first.Title,"Expose session details through the booking calendar");
    input.Id=first.Id;
    Check(!store.SavePublishedSession(other,input,starts.AddHours(4)),"Reject editing another expert's session");
    Check(!store.DeletePublishedSession(other,first.Id),"Reject deleting another expert's session");
    input.Id=0;
    input.IsPublished=false;
    Check(store.SavePublishedSession(expert,input,starts.AddHours(4)),"Save an unpublished draft");
    Check(store.Slots(expert,7).Count==2,"Keep drafts out of the booking calendar");
    Execute("INSERT dbo.ExpertBookings (CandidateUserId,ExpertUserId,Title,StartsAt,EndsAt,Price,Currency) VALUES (@candidate,@expert,@title,@starts,@ends,12.50,'JOD')",
        ("@candidate",candidate),("@expert",expert),("@title",first.Title),("@starts",starts),("@ends",starts.AddMinutes(30)));
    input.Id=first.Id;
    input.IsPublished=true;
    Check(!store.SavePublishedSession(expert,input,starts.AddHours(5)),"Protect booked sessions from moving");
    Check(!store.DeletePublishedSession(expert,first.Id),"Protect booked sessions from deletion");
    Check(store.Slots(expert,7).Count==1,"Remove booked times from available sessions");
    Check(store.PublishedSessions(expert).Single(s=>s.Id==first.Id).HasBooking,"Show the booked state in the expert workspace");
    Execute("UPDATE dbo.ExpertBookings SET Status='cancelled' WHERE ExpertUserId=@expert",("@expert",expert));
    Check(store.DeletePublishedSession(expert,first.Id),"Allow removal after a cancelled booking");
    var calendar=store.Availability(expert);
    store.SaveAvailability(expert,calendar with { Blocks=[new ExpertBlockedDate(DateOnly.FromDateTime(starts),"Unavailable")] });
    Check(store.Slots(expert,7).Count==0,"Respect expert blocked dates for published sessions");
    Console.WriteLine($"Passed {checks} integration checks.");
}
finally
{
    foreach (var id in users)
    {
        Execute("DELETE dbo.ExpertBookings WHERE ExpertUserId=@id OR CandidateUserId=@id; DELETE dbo.Users WHERE UserId=@id",("@id",id));
    }
}
