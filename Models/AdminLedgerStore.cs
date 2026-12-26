using System.Data;
using Microsoft.Data.SqlClient;

namespace SpeakUp.Models;

public sealed record AdminPaymentRow(Guid Id,int UserId,string Mode,string Product,string Status,decimal Amount,string Currency,
    DateTime CreatedAt,DateTime UpdatedAt,string? MessageId,string? InstructionId,string? ConfirmationId,string Role="job_seeker")
{
    public bool Verified => Mode=="sandbox" && Status=="sandbox_confirmed" &&
        !string.IsNullOrWhiteSpace(MessageId) && !string.IsNullOrWhiteSpace(InstructionId) && !string.IsNullOrWhiteSpace(ConfirmationId);
}
public sealed record AdminCurrencyTotal(string Currency,int Count,decimal Amount);
public sealed record AdminRoleCurrencyTotal(string Role,string Currency,int Count,decimal Amount);
public sealed record AdminRolePlan(int UserId,string Role,DateTime? PaidThrough,int Jobs,int Analyses,int Sessions,int Bookings,DateTime? TrialStarted=null)
{
    public bool IsPro(DateTime now) => PaidThrough>now;
    public DateTime? TrialEnds => TrialStarted?.AddDays(SeekerSubscriptionPolicy.TrialDays);
    public string CurrentPlan(DateTime now) => IsPro(now)?"Pro":Role=="job_seeker"&&TrialEnds>now?"Trial":"Free";
    public DateTime? CurrentUntil(DateTime now) => IsPro(now)?PaidThrough:Role=="job_seeker"&&TrialEnds>now?TrialEnds:null;
}
public sealed record AdminPaymentPage(bool Ready,string Status,string From,string To,int Page,int Pages,int Total,
    int Pending,int Failed,int LocalDemo,IReadOnlyList<AdminCurrencyTotal> Confirmed,IReadOnlyList<AdminPaymentRow> Items,
    string Role="all",IReadOnlyList<AdminRolePlan>? Plans=null,IReadOnlyList<AdminRoleCurrencyTotal>? ConfirmedByRole=null,
    int PlanPage=1,int PlanPages=1,int PlanTotal=0);
public sealed record AdminAuditRow(long Id,DateTime OccurredAt,int? ActorUserId,string ActorRole,string Action,string TargetType,
    string TargetId,string Outcome,string Summary);
public sealed record AdminAuditPage(bool Ready,string Action,string Outcome,string Query,string From,string To,int Page,int Pages,
    int Total,int Successful,int Failed,IReadOnlyList<AdminAuditRow> Items);

public sealed class AdminLedgerStore(Database database)
{
    public static readonly string[] PaymentStatuses=["all","sandbox_confirmed","created","initiating","awaiting_confirmation","confirming","uncertain","rejected","demo_confirmed","refunded"];
    public bool PaymentsReady()
    {
        using var c=database.Open();using var q=Database.Command(c,"SELECT CASE WHEN OBJECT_ID('dbo.SeekerSubscriptionPayments','U') IS NOT NULL AND COL_LENGTH('dbo.SeekerSubscriptionPayments','Product') IS NOT NULL THEN 1 ELSE 0 END");
        return (int)q.ExecuteScalar()! == 1;
    }
    public AdminPaymentPage Payments(string? status,DateTime? from,DateTime? to,int page,string? role="all",int planPage=1)
    {
        status=status is not null && PaymentStatuses.Contains(status)?status:"all";
        role=role is "job_seeker" or "employer" or "expert"?role:"all";
        var start=from?.Date;
        var end=to?.Date.AddDays(1);
        var fromText=from?.ToString("yyyy-MM-dd")??"";var toText=to?.ToString("yyyy-MM-dd")??"";
        if(!PaymentsReady())return new(false,status,fromText,toText,1,1,0,0,0,0,[],[],role);
        using var c=database.Open();
        using var ready=Database.Command(c,"SELECT CASE WHEN OBJECT_ID('dbo.WorkspaceSubscriptionPayments','U') IS NOT NULL AND OBJECT_ID('dbo.WorkspaceSubscriptions','U') IS NOT NULL AND OBJECT_ID('dbo.WorkspaceSubscriptionUsage','U') IS NOT NULL THEN 1 ELSE 0 END");
        var rolesReady=(int)ready.ExecuteScalar()! == 1;
        var source="(SELECT PaymentId,UserId,CAST('job_seeker' AS varchar(16)) AS Role,Product,Mode,Status,Amount,Currency,CreatedAt,UpdatedAt,MessageId,InstructionId,ConfirmationId FROM dbo.SeekerSubscriptionPayments"+
            (rolesReady?" UNION ALL SELECT PaymentId,UserId,Role,Product,Mode,Status,Amount,Currency,CreatedAt,UpdatedAt,MessageId,InstructionId,ConfirmationId FROM dbo.WorkspaceSubscriptionPayments":"")+") p";
        const string period=" WHERE (@from IS NULL OR p.CreatedAt>=@from) AND (@to IS NULL OR p.CreatedAt<@to) AND (@role='all' OR p.Role=@role)";
        using var summary=Database.Command(c,"""
            SELECT COUNT(CASE WHEN p.Mode='sandbox' AND p.Status IN ('created','initiating','awaiting_confirmation','confirming') THEN 1 END),
                   COUNT(CASE WHEN p.Mode='sandbox' AND p.Status IN ('uncertain','rejected') THEN 1 END),
                   COUNT(CASE WHEN p.Mode='demo' THEN 1 END)
            FROM 
            """+source+period,("@from",start),("@to",end),("@role",role));
        int pending,failed,localDemo;
        using(var r=summary.ExecuteReader()){r.Read();pending=r.GetInt32(0);failed=r.GetInt32(1);localDemo=r.GetInt32(2);}
        const string verified="p.Mode='sandbox' AND p.Status='sandbox_confirmed' AND NULLIF(LTRIM(RTRIM(p.MessageId)),'') IS NOT NULL AND NULLIF(LTRIM(RTRIM(p.InstructionId)),'') IS NOT NULL AND NULLIF(LTRIM(RTRIM(p.ConfirmationId)),'') IS NOT NULL";
        var totals=new List<AdminCurrencyTotal>();
        using(var q=Database.Command(c,$"SELECT p.Currency,COUNT(*),SUM(p.Amount) FROM {source} {period} AND {verified} GROUP BY p.Currency",("@from",start),("@to",end),("@role",role)))
        using(var r=q.ExecuteReader())while(r.Read())totals.Add(new(r.GetString(0).Trim(),r.GetInt32(1),r.GetDecimal(2)));
        var roleTotals=new List<AdminRoleCurrencyTotal>();
        using(var q=Database.Command(c,$"SELECT p.Role,p.Currency,COUNT(*),SUM(p.Amount) FROM {source} {period} AND {verified} GROUP BY p.Role,p.Currency",("@from",start),("@to",end),("@role",role)))
        using(var r=q.ExecuteReader())while(r.Read())roleTotals.Add(new(r.GetString(0),r.GetString(1).Trim(),r.GetInt32(2),r.GetDecimal(3)));
        const int size=20;
        using var count=Database.Command(c,"SELECT COUNT(*) FROM "+source+period+" AND (@status='all' OR p.Status=@status)",("@from",start),("@to",end),("@role",role),("@status",status));
        var total=(int)count.ExecuteScalar()!;var pages=Math.Max(1,(total+size-1)/size);page=Math.Clamp(page,1,pages);
        var items=new List<AdminPaymentRow>();
        using(var q=Database.Command(c,"SELECT p.PaymentId,p.UserId,p.Mode,p.Product,p.Status,p.Amount,p.Currency,p.CreatedAt,p.UpdatedAt,p.MessageId,p.InstructionId,p.ConfirmationId,p.Role FROM "+source+period+" AND (@status='all' OR p.Status=@status) ORDER BY p.CreatedAt DESC,p.PaymentId OFFSET @skip ROWS FETCH NEXT @size ROWS ONLY",
            ("@from",start),("@to",end),("@role",role),("@status",status),("@skip",(page-1)*size),("@size",size)))
        using(var r=q.ExecuteReader())while(r.Read())items.Add(new(r.GetGuid(0),r.GetInt32(1),r.GetString(2),r.GetString(3),r.GetString(4),
            r.GetDecimal(5),r.GetString(6).Trim(),DateTime.SpecifyKind(r.GetDateTime(7),DateTimeKind.Utc),
            DateTime.SpecifyKind(r.GetDateTime(8),DateTimeKind.Utc),r.IsDBNull(9)?null:r.GetString(9),r.IsDBNull(10)?null:r.GetString(10),r.IsDBNull(11)?null:r.GetString(11),r.GetString(12)));
        var plans=new List<AdminRolePlan>();var planTotal=0;var planPages=1;
        if(rolesReady)
        {
            using(var countPlans=Database.Command(c,"SELECT COUNT(*) FROM dbo.Users WHERE Role IN ('job_seeker','employer','expert') AND (@role='all' OR Role=@role)",("@role",role)))planTotal=(int)countPlans.ExecuteScalar()!;
            const int planSize=20;planPages=Math.Max(1,(planTotal+planSize-1)/planSize);planPage=Math.Clamp(planPage,1,planPages);
            using var q=Database.Command(c,"""
                SELECT u.UserId,u.Role,CASE WHEN u.Role='job_seeker' THEN ss.TestPaidThrough ELSE s.TestPaidThrough END,
                    (SELECT COUNT(*) FROM dbo.Jobs j WHERE j.PostedByUserId=u.UserId AND j.PostedAt>=DATEFROMPARTS(YEAR(SYSUTCDATETIME()),MONTH(SYSUTCDATETIME()),1)),
                    (SELECT COUNT(*) FROM dbo.WorkspaceSubscriptionUsage x WHERE x.UserId=u.UserId AND x.Role='employer' AND x.Feature='candidate_analysis' AND x.CompletedAt>=DATEFROMPARTS(YEAR(SYSUTCDATETIME()),MONTH(SYSUTCDATETIME()),1)),
                    (SELECT COUNT(*) FROM dbo.ExpertPublishedSessions e WHERE e.ExpertUserId=u.UserId AND e.IsPublished=1),
                    (SELECT COUNT(*) FROM dbo.ExpertBookings b WHERE b.ExpertUserId=u.UserId),ss.TrialStartedAt
                FROM dbo.Users u LEFT JOIN dbo.WorkspaceSubscriptions s ON s.UserId=u.UserId AND s.Role=u.Role
                LEFT JOIN dbo.SeekerSubscriptions ss ON ss.UserId=u.UserId AND u.Role='job_seeker'
                WHERE u.Role IN ('job_seeker','employer','expert') AND (@role='all' OR u.Role=@role)
                ORDER BY u.UserId DESC OFFSET @skip ROWS FETCH NEXT @size ROWS ONLY
                """,("@role",role),("@skip",(planPage-1)*planSize),("@size",planSize));
            using var r=q.ExecuteReader();while(r.Read())plans.Add(new(r.GetInt32(0),r.GetString(1),r.IsDBNull(2)?null:DateTime.SpecifyKind(r.GetDateTime(2),DateTimeKind.Utc),r.GetInt32(3),r.GetInt32(4),r.GetInt32(5),r.GetInt32(6),r.IsDBNull(7)?null:DateTime.SpecifyKind(r.GetDateTime(7),DateTimeKind.Utc)));
        }
        return new(true,status,fromText,toText,page,pages,total,pending,failed,localDemo,totals,items,role,plans,roleTotals,planPage,planPages,planTotal);
    }
}
