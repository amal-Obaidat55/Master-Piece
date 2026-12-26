using Microsoft.Data.SqlClient;
using System.Data;

namespace SpeakUp.Models;

public sealed class SeekerSubscriptionStore(Database database,AdminAuditStore audit)
{
    public bool Ready()
    {
        using var c = database.Open();
        using var q = Database.Command(c, "SELECT CASE WHEN OBJECT_ID('dbo.SeekerSubscriptions','U') IS NOT NULL AND OBJECT_ID('dbo.SeekerSubscriptionPayments','U') IS NOT NULL AND OBJECT_ID('dbo.SeekerSubscriptionUsage','U') IS NOT NULL AND COL_LENGTH('dbo.SeekerSubscriptions','InterviewCredits') IS NOT NULL AND COL_LENGTH('dbo.SeekerSubscriptionPayments','Product') IS NOT NULL THEN 1 ELSE 0 END");
        return (int)q.ExecuteScalar()! == 1;
    }
    public SeekerMembership Membership(int user)
    {
        using var c = database.Open();
        using var q = Database.Command(c, "SELECT TrialStartedAt,TestPaidThrough,InterviewCredits FROM dbo.SeekerSubscriptions WHERE UserId=@u", ("@u", user));
        using var r = q.ExecuteReader();
        return r.Read() ? new(Date(r, 0), Date(r, 1),r.GetInt32(2)) : new(null, null);
    }
    public bool HasActivePaid(int user)
    {
        using var c=database.Open();using var q=Database.Command(c,"SELECT CASE WHEN EXISTS(SELECT 1 FROM dbo.SeekerSubscriptions WHERE UserId=@u AND TestPaidThrough>SYSUTCDATETIME()) THEN 1 ELSE 0 END",("@u",user));
        return (int)q.ExecuteScalar()! == 1;
    }
    private static bool ActivePaid(SqlConnection c,SqlTransaction tx,int user)
    {
        using var q=Cmd(c,tx,"SELECT CASE WHEN EXISTS(SELECT 1 FROM dbo.SeekerSubscriptions WITH (UPDLOCK,HOLDLOCK) WHERE UserId=@u AND TestPaidThrough>SYSUTCDATETIME()) THEN 1 ELSE 0 END",("@u",user));
        return (int)q.ExecuteScalar()! == 1;
    }
    private static DateTime? Date(SqlDataReader r,int i) => r.IsDBNull(i) ? null : DateTime.SpecifyKind(r.GetDateTime(i), DateTimeKind.Utc);
    private static string? String(SqlDataReader r,int i) => r.IsDBNull(i) ? null : r.GetString(i);
    private static SeekerPayment Read(SqlDataReader r) => new(r.GetGuid(0),r.GetString(1),r.GetString(2),r.GetDecimal(3),r.GetString(4).Trim(),String(r,5),String(r,6),String(r,7),Date(r,8)!.Value,r.GetString(9));
    private const string Columns = "PaymentId,Mode,Status,Amount,Currency,MessageId,InstructionId,ConfirmationId,CreatedAt,Product";
    private static SqlCommand Cmd(SqlConnection c, SqlTransaction tx, string sql, params (string,object?)[] p) { var q=Database.Command(c,sql,p);q.Transaction=tx;return q; }
    private static bool LockUser(SqlConnection c,SqlTransaction tx,int user)
    {
        using var q=Cmd(c,tx,"SELECT UserId FROM dbo.Users WITH (UPDLOCK,HOLDLOCK) WHERE UserId=@u",("@u",user));
        return q.ExecuteScalar() is int;
    }
    public IReadOnlyList<SeekerPayment> Payments(int user,bool all=false)
    {
        using var c=database.Open();using var q=Database.Command(c,$"SELECT {(all?"":"TOP(20)")} {Columns} FROM dbo.SeekerSubscriptionPayments WHERE UserId=@u ORDER BY CreatedAt DESC",("@u",user));
        using var r=q.ExecuteReader();var result=new List<SeekerPayment>();while(r.Read()) result.Add(Read(r));return result;
    }
    public SeekerPayment? Payment(int user,Guid id)
    {
        using var c=database.Open();using var q=Database.Command(c,$"SELECT {Columns} FROM dbo.SeekerSubscriptionPayments WHERE UserId=@u AND PaymentId=@id",("@u",user),("@id",id));
        using var r=q.ExecuteReader();return r.Read()?Read(r):null;
    }
    public bool StartDemoTrial(int user,string? card,string? expiry,string? verification)
    {
        if(!SeekerSubscriptionPolicy.ValidDemoCard(card,expiry,verification))return false;
        using var c=database.Open();using var tx=c.BeginTransaction();
        if(!LockUser(c,tx,user))return false;
        using var q=Cmd(c,tx,"""
            IF NOT EXISTS(SELECT 1 FROM dbo.SeekerSubscriptions WHERE UserId=@u)
                INSERT dbo.SeekerSubscriptions(UserId,TrialStartedAt) VALUES(@u,SYSUTCDATETIME());
            ELSE UPDATE dbo.SeekerSubscriptions SET TrialStartedAt=SYSUTCDATETIME()
                WHERE UserId=@u AND TrialStartedAt IS NULL AND (TestPaidThrough IS NULL OR TestPaidThrough<=SYSUTCDATETIME());
            """,("@u",user));
        var changed=q.ExecuteNonQuery()>0;tx.Commit();
        if(changed)audit.TryAppend(user,"job_seeker","subscription.trial","membership",user.ToString(),"Seven-day local trial started.","trial:"+user);
        return changed;
    }
    // A repeated checkout reuses an existing unresolved attempt. No blind retry of an uncertain transfer.
    public Guid CreateOrReuse(int user,string mode,string product=SeekerSubscriptionPolicy.MonthlyProduct)
    {
        if(mode is not ("demo" or "sandbox"))throw new ArgumentOutOfRangeException(nameof(mode));
        var price=SeekerSubscriptionPolicy.Price(product);
        using var c=database.Open();using var tx=c.BeginTransaction();
        if(!LockUser(c,tx,user))throw new InvalidOperationException("Account unavailable.");
        if(product==SeekerSubscriptionPolicy.MonthlyProduct&&ActivePaid(c,tx,user))throw new MonthlyPlanActiveException();
        // A stale, unsubmitted checkout is not charged at an outdated price.
        using var stale=Cmd(c,tx,"UPDATE dbo.SeekerSubscriptionPayments SET Status='rejected',UpdatedAt=SYSUTCDATETIME() WHERE UserId=@u AND Mode=@mode AND Product=@product AND Status='created' AND Amount<>@amount",("@u",user),("@mode",mode),("@product",product),("@amount",price));
        stale.ExecuteNonQuery();
        using var pending=Cmd(c,tx,"SELECT TOP(1) PaymentId FROM dbo.SeekerSubscriptionPayments WHERE UserId=@u AND Mode=@mode AND Product=@product AND Status IN ('created','initiating','awaiting_confirmation','confirming','uncertain') ORDER BY CreatedAt DESC",("@u",user),("@mode",mode),("@product",product));
        if(pending.ExecuteScalar() is Guid existing){tx.Commit();return existing;}
        var id=Guid.NewGuid();
        using var q=Cmd(c,tx,"INSERT dbo.SeekerSubscriptionPayments(PaymentId,UserId,Mode,Status,Amount,Currency,Product) VALUES(@id,@u,@mode,'created',@amount,'JOD',@product)",("@id",id),("@u",user),("@mode",mode),("@amount",price),("@product",product));
        q.ExecuteNonQuery();tx.Commit();return id;
    }
    public bool Transition(int user,Guid id,string mode,string from,string to,string? message=null,string? instruction=null)
    {
        using var c=database.Open();using var tx=c.BeginTransaction();
        if(!LockUser(c,tx,user))return false;
        if(to is "initiating" or "confirming")
        {
            using var kind=Cmd(c,tx,"SELECT Product FROM dbo.SeekerSubscriptionPayments WHERE UserId=@u AND PaymentId=@id AND Mode=@mode AND Status=@from",("@u",user),("@id",id),("@mode",mode),("@from",from));
            if(kind.ExecuteScalar() is not string product)return false;
            if(product==SeekerSubscriptionPolicy.MonthlyProduct)
            {
                if(ActivePaid(c,tx,user))return false;
                using var competing=Cmd(c,tx,"SELECT COUNT(*) FROM dbo.SeekerSubscriptionPayments WHERE UserId=@u AND Product='monthly' AND PaymentId<>@id AND Mode='sandbox' AND Status IN ('initiating','awaiting_confirmation','confirming','uncertain')",("@u",user),("@id",id));
                if((int)competing.ExecuteScalar()!>0)return false;
            }
        }
        using var q=Cmd(c,tx,"""
            UPDATE dbo.SeekerSubscriptionPayments SET Status=@to,MessageId=COALESCE(@msg,MessageId),InstructionId=COALESCE(@ins,InstructionId),UpdatedAt=SYSUTCDATETIME()
            WHERE UserId=@u AND PaymentId=@id AND Mode=@mode AND Status=@from
            """,("@u",user),("@id",id),("@mode",mode),("@from",from),("@to",to),("@msg",message),("@ins",instruction));
        var changed=q.ExecuteNonQuery()==1;
        tx.Commit();
        if(changed)audit.TryAppend(user,"job_seeker","payment.status","subscription_payment",id.ToString(),
            mode+": "+from+" to "+to,"payment:"+id+":"+from+":"+to);
        return changed;
    }
    // With JoPACC off, an untouched gateway checkout can still be paid by the local simulation.
    public bool UseLocalDemo(int user,Guid id)
    {
        using var c=database.Open();using var q=Database.Command(c,"UPDATE dbo.SeekerSubscriptionPayments SET Mode='demo',UpdatedAt=SYSUTCDATETIME() WHERE UserId=@u AND PaymentId=@id AND Mode='sandbox' AND Status='created' AND MessageId IS NULL",("@u",user),("@id",id));
        return q.ExecuteNonQuery()==1;
    }
    public bool CompleteTestPayment(int user,Guid id,string mode,string? confirmation,string? testCard=null,string? testExpiry=null,string? testVerification=null)
    {
        if(mode=="demo" && !SeekerSubscriptionPolicy.ValidDemoCard(testCard,testExpiry,testVerification))return false;
        if(mode is not ("demo" or "sandbox") || mode=="sandbox" && string.IsNullOrWhiteSpace(confirmation))return false;
        using var c=database.Open();using var tx=c.BeginTransaction();
        if(!LockUser(c,tx,user))return false;
        SeekerPayment? order;
        using(var read=Cmd(c,tx,$"SELECT {Columns} FROM dbo.SeekerSubscriptionPayments WITH (UPDLOCK,HOLDLOCK) WHERE UserId=@u AND PaymentId=@id AND Mode=@mode",("@u",user),("@id",id),("@mode",mode)))
        using(var reader=read.ExecuteReader())order=reader.Read()?Read(reader):null;
        if(order is null || !SeekerSubscriptionPolicy.ValidProduct(order.Product) || order.Currency!="JOD")return false;
        if(order.Amount!=SeekerSubscriptionPolicy.Price(order.Product))return false;
        if(!order.IsSingleInterview&&ActivePaid(c,tx,user))return false;
        if(!order.IsSingleInterview&&mode=="demo")
        {
            using var pending=Cmd(c,tx,"SELECT COUNT(*) FROM dbo.SeekerSubscriptionPayments WHERE UserId=@u AND Product='monthly' AND PaymentId<>@id AND Mode='sandbox' AND Status IN ('initiating','awaiting_confirmation','confirming','uncertain')",("@u",user),("@id",id));
            if((int)pending.ExecuteScalar()!>0)return false;
        }
        using var q=Cmd(c,tx,"""
            UPDATE dbo.SeekerSubscriptionPayments SET Status=@done,ConfirmationId=@confirm,UpdatedAt=SYSUTCDATETIME()
            WHERE UserId=@u AND PaymentId=@id AND Mode=@mode AND Status=@from AND Amount=@amount AND Currency='JOD' AND Product=@product
            """,("@done",mode+"_confirmed"),("@confirm",confirmation),("@u",user),("@id",id),("@mode",mode),("@from",mode=="demo"?"created":"confirming"),("@amount",order.Amount),("@product",order.Product));
        if(q.ExecuteNonQuery()!=1)return false;
        if(order.IsSingleInterview)
        {
            // A completed one-time purchase gives a single credit, never a Pro subscription.
            using var credit=Cmd(c,tx,"""
                IF NOT EXISTS(SELECT 1 FROM dbo.SeekerSubscriptions WHERE UserId=@u)
                    INSERT dbo.SeekerSubscriptions(UserId,InterviewCredits) VALUES(@u,1);
                ELSE UPDATE dbo.SeekerSubscriptions SET InterviewCredits=InterviewCredits+1 WHERE UserId=@u;
                """,("@u",user));
            credit.ExecuteNonQuery();tx.Commit();
            audit.TryAppend(user,"job_seeker","payment.confirmed","subscription_payment",id.ToString(),
                mode+" single interview test payment confirmed.","payment:"+id+":confirmed");
            return true;
        }
        using var renewal=Cmd(c,tx,"""
            IF NOT EXISTS(SELECT 1 FROM dbo.SeekerSubscriptions WHERE UserId=@u)
                INSERT dbo.SeekerSubscriptions(UserId,TestPaidThrough) VALUES(@u,DATEADD(month,1,SYSUTCDATETIME()));
            ELSE UPDATE dbo.SeekerSubscriptions SET TestPaidThrough=DATEADD(month,1,CASE WHEN TestPaidThrough>SYSUTCDATETIME() THEN TestPaidThrough ELSE SYSUTCDATETIME() END) WHERE UserId=@u;
            """,("@u",user));
        renewal.ExecuteNonQuery();tx.Commit();
        audit.TryAppend(user,"job_seeker","payment.confirmed","subscription_payment",id.ToString(),
            mode+" Pro test payment confirmed.","payment:"+id+":confirmed");
        return true;
    }
    private const string ActivePaymentSql="""
        SELECT TOP(1) p.PaymentId,p.Amount,p.Currency,p.UpdatedAt FROM dbo.SeekerSubscriptionPayments p
        JOIN dbo.SeekerSubscriptions s ON s.UserId=p.UserId AND s.TestPaidThrough>SYSUTCDATETIME()
        WHERE p.UserId=@u AND p.Product='monthly' AND p.Status IN ('demo_confirmed','sandbox_confirmed') ORDER BY p.UpdatedAt DESC
        """;
    // A confirmed payment is only updated again by a refund, so UpdatedAt is when the subscription started.
    private static ActiveSubscriptionPayment? ReadActive(SqlCommand q)
    {
        using var r=q.ExecuteReader();
        return r.Read()?new(r.GetGuid(0),r.GetDecimal(1),r.GetString(2).Trim(),Date(r,3)!.Value):null;
    }
    public ActiveSubscriptionPayment? ActivePayment(int user)
    {
        using var c=database.Open();using var q=Database.Command(c,ActivePaymentSql,("@u",user));return ReadActive(q);
    }
    // refundPromised is what the confirmation dialog told the user; a refund is never silently dropped.
    public SubscriptionCancelOutcome Cancel(int user,bool refundPromised)
    {
        using var c=database.Open();using var tx=c.BeginTransaction();
        if(!LockUser(c,tx,user)||!ActivePaid(c,tx,user))return SubscriptionCancelOutcome.NotActive;
        ActiveSubscriptionPayment? payment;
        using(var q=Cmd(c,tx,ActivePaymentSql,("@u",user)))payment=ReadActive(q);
        using var clock=Cmd(c,tx,"SELECT SYSUTCDATETIME()");
        var refund=payment?.Refundable(DateTime.SpecifyKind((DateTime)clock.ExecuteScalar()!,DateTimeKind.Utc))==true;
        if(refundPromised&&!refund)return SubscriptionCancelOutcome.RefundWindowClosed;
        if(refund)
        {
            using var refunded=Cmd(c,tx,"UPDATE dbo.SeekerSubscriptionPayments SET Status='refunded',UpdatedAt=SYSUTCDATETIME() WHERE UserId=@u AND PaymentId=@id AND Status IN ('demo_confirmed','sandbox_confirmed')",("@u",user),("@id",payment!.Id));
            if(refunded.ExecuteNonQuery()!=1)return SubscriptionCancelOutcome.NotActive;
        }
        using var end=Cmd(c,tx,"UPDATE dbo.SeekerSubscriptions SET TestPaidThrough=SYSUTCDATETIME() WHERE UserId=@u",("@u",user));
        end.ExecuteNonQuery();tx.Commit();
        audit.TryAppend(user,"job_seeker","subscription.cancelled","subscription_payment",payment?.Id.ToString()??user.ToString(),
            refund?"Pro cancelled within 24 hours; test payment refunded.":"Pro cancelled after 24 hours; no refund.",payment is null?null:"payment:"+payment.Id+":cancelled");
        return refund?SubscriptionCancelOutcome.Refunded:SubscriptionCancelOutcome.CancelledWithoutRefund;
    }
    public int Usage(int user,SeekerAiFeature feature,DateTime utc)
    {
        using var c=database.Open();var start=SeekerSubscriptionPolicy.MonthStart(utc);
        using var q=Database.Command(c,"SELECT COUNT(*) FROM dbo.SeekerSubscriptionUsage WHERE UserId=@u AND Feature=@feature AND CompletedAt>=@start AND CompletedAt<@end",("@u",user),("@feature",feature.ToString()),("@start",start),("@end",start.AddMonths(1)));
        return (int)q.ExecuteScalar()!;
    }
    // Prepared for later activation; callers must determine required-first-journey on the server.
    // No existing AI request calls this as a gate. Tracking is separate and cannot block practice.
    public bool Allows(int user,SeekerAiFeature feature,bool requiredFirstJourney,bool enforceLimits,DateTime utc)
    {
        if(!enforceLimits||requiredFirstJourney)return true;
        return SeekerSubscriptionPolicy.Allows(feature,Membership(user).IsPro(utc),Usage(user,feature,utc),requiredFirstJourney,enforceLimits);
    }
    // This can be called only after a successful result has been committed; a duplicate ID does not consume twice.
    public void RecordSuccess(int user,SeekerAiFeature feature,string operationId)
    {
        if(string.IsNullOrWhiteSpace(operationId)||operationId.Length>100)throw new ArgumentException("Invalid operation ID.");
        using var c=database.Open();using var tx=c.BeginTransaction(IsolationLevel.Serializable);
        using var q=Cmd(c,tx,"""
            IF NOT EXISTS(SELECT 1 FROM dbo.SeekerSubscriptionUsage WITH (UPDLOCK,HOLDLOCK) WHERE UserId=@u AND Feature=@feature AND OperationId=@op)
                INSERT dbo.SeekerSubscriptionUsage(UserId,Feature,OperationId) VALUES(@u,@feature,@op)
            """,("@u",user),("@feature",feature.ToString()),("@op",operationId));q.ExecuteNonQuery();tx.Commit();
    }
}
