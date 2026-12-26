using System.Data;
using Microsoft.Data.SqlClient;

namespace SpeakUp.Models;

public sealed class WorkspaceSubscriptionStore(Database database,AdminAuditStore audit)
{
    private const string Columns="PaymentId,UserId,Role,Product,Mode,Status,Amount,Currency,MessageId,InstructionId,ConfirmationId,CreatedAt";
    private const string QualifiedColumns="p.PaymentId,p.UserId,p.Role,p.Product,p.Mode,p.Status,p.Amount,p.Currency,p.MessageId,p.InstructionId,p.ConfirmationId,p.CreatedAt";
    private static WorkspacePayment Read(SqlDataReader r) => new(r.GetGuid(0),r.GetInt32(1),r.GetString(2),r.GetString(3),r.GetString(4),r.GetString(5),
        r.GetDecimal(6),r.GetString(7).Trim(),r.IsDBNull(8)?null:r.GetString(8),r.IsDBNull(9)?null:r.GetString(9),
        r.IsDBNull(10)?null:r.GetString(10),DateTime.SpecifyKind(r.GetDateTime(11),DateTimeKind.Utc));
    private static SqlCommand Cmd(SqlConnection c,SqlTransaction tx,string sql,params (string,object?)[] values)
    {var cmd=Database.Command(c,sql,values);cmd.Transaction=tx;return cmd;}
    private static bool LockRole(SqlConnection c,SqlTransaction tx,int user,string role)
    {using var q=Cmd(c,tx,"SELECT UserId FROM dbo.Users WITH (UPDLOCK,HOLDLOCK) WHERE UserId=@u AND Role=@role AND IsActive=1",("@u",user),("@role",role));return q.ExecuteScalar() is int;}
    public bool Ready()
    {
        using var c=database.Open();using var q=Database.Command(c,"SELECT CASE WHEN OBJECT_ID('dbo.WorkspaceSubscriptions','U') IS NOT NULL AND OBJECT_ID('dbo.WorkspaceSubscriptionPayments','U') IS NOT NULL AND OBJECT_ID('dbo.WorkspaceSubscriptionUsage','U') IS NOT NULL AND OBJECT_ID('dbo.WorkspacePlanOnboarding','U') IS NOT NULL THEN 1 ELSE 0 END");
        return (int)q.ExecuteScalar()! == 1;
    }
    public WorkspaceMembership Membership(int user,string role)
    {
        using var c=database.Open();using var q=Database.Command(c,"SELECT s.TestPaidThrough FROM dbo.WorkspaceSubscriptions s JOIN dbo.Users u ON u.UserId=s.UserId AND u.Role=s.Role WHERE s.UserId=@u AND s.Role=@role",("@u",user),("@role",role));
        var value=q.ExecuteScalar();return new(value is DateTime date?DateTime.SpecifyKind(date,DateTimeKind.Utc):null);
    }
    public bool HasActivePaid(int user,string role)
    {
        using var c=database.Open();using var q=Database.Command(c,"SELECT CASE WHEN EXISTS(SELECT 1 FROM dbo.WorkspaceSubscriptions s JOIN dbo.Users u ON u.UserId=s.UserId AND u.Role=s.Role WHERE s.UserId=@u AND s.Role=@role AND s.TestPaidThrough>SYSUTCDATETIME()) THEN 1 ELSE 0 END",("@u",user),("@role",role));
        return (int)q.ExecuteScalar()! == 1;
    }
    private static bool ActivePaid(SqlConnection c,SqlTransaction tx,int user,string role)
    {
        using var q=Cmd(c,tx,"SELECT CASE WHEN EXISTS(SELECT 1 FROM dbo.WorkspaceSubscriptions WITH (UPDLOCK,HOLDLOCK) WHERE UserId=@u AND Role=@role AND TestPaidThrough>SYSUTCDATETIME()) THEN 1 ELSE 0 END",("@u",user),("@role",role));
        return (int)q.ExecuteScalar()! == 1;
    }
    public IReadOnlyList<WorkspacePayment> Payments(int user,string role,bool all=false)
    {
        using var c=database.Open();using var q=Database.Command(c,$"SELECT {(all?"":"TOP(20)")} {QualifiedColumns} FROM dbo.WorkspaceSubscriptionPayments p JOIN dbo.Users u ON u.UserId=p.UserId AND u.Role=p.Role WHERE p.UserId=@u AND p.Role=@role ORDER BY p.CreatedAt DESC",("@u",user),("@role",role));
        using var r=q.ExecuteReader();var list=new List<WorkspacePayment>();while(r.Read())list.Add(Read(r));return list;
    }
    public WorkspacePayment? Payment(int user,string role,Guid id)
    {
        using var c=database.Open();using var q=Database.Command(c,$"SELECT {QualifiedColumns} FROM dbo.WorkspaceSubscriptionPayments p JOIN dbo.Users u ON u.UserId=p.UserId AND u.Role=p.Role WHERE p.UserId=@u AND p.Role=@role AND p.PaymentId=@id",("@u",user),("@role",role),("@id",id));
        using var r=q.ExecuteReader();return r.Read()?Read(r):null;
    }
    public Guid CreateOrReuse(int user,string role,string mode)
    {
        if(!WorkspaceSubscriptionPolicy.ValidRole(role)||mode is not ("demo" or "sandbox"))throw new ArgumentOutOfRangeException();
        var price=WorkspaceSubscriptionPolicy.Price(role);var product=WorkspaceSubscriptionPolicy.Product(role);
        using var c=database.Open();using var tx=c.BeginTransaction(IsolationLevel.Serializable);
        if(!LockRole(c,tx,user,role))throw new InvalidOperationException("Role account unavailable.");
        if(ActivePaid(c,tx,user,role))throw new MonthlyPlanActiveException();
        using(var stale=Cmd(c,tx,"UPDATE dbo.WorkspaceSubscriptionPayments SET Status='rejected',UpdatedAt=SYSUTCDATETIME() WHERE UserId=@u AND Role=@role AND Mode=@mode AND Status='created' AND (Amount<>@amount OR Product<>@product OR Currency<>'JOD')",("@u",user),("@role",role),("@mode",mode),("@amount",price),("@product",product)))stale.ExecuteNonQuery();
        using(var pending=Cmd(c,tx,"SELECT TOP(1) PaymentId FROM dbo.WorkspaceSubscriptionPayments WHERE UserId=@u AND Role=@role AND Mode=@mode AND Product=@product AND Status IN ('created','initiating','awaiting_confirmation','confirming','uncertain') ORDER BY CreatedAt DESC",("@u",user),("@role",role),("@mode",mode),("@product",product)))
        if(pending.ExecuteScalar() is Guid existing){tx.Commit();return existing;}
        var id=Guid.NewGuid();
        using(var q=Cmd(c,tx,"INSERT dbo.WorkspaceSubscriptionPayments(PaymentId,UserId,Role,Product,Mode,Status,Amount,Currency) VALUES(@id,@u,@role,@product,@mode,'created',@amount,'JOD')",("@id",id),("@u",user),("@role",role),("@product",product),("@mode",mode),("@amount",price)))q.ExecuteNonQuery();
        tx.Commit();audit.TryAppend(user,role,"subscription.checkout","workspace_payment",id.ToString(),role+" test checkout created.","workspace-payment:"+id+":created");return id;
    }
    public bool Transition(int user,string role,Guid id,string mode,string from,string to,string? message=null,string? instruction=null)
    {
        using var c=database.Open();using var tx=c.BeginTransaction(IsolationLevel.Serializable);
        if(!LockRole(c,tx,user,role))return false;
        if(to is "initiating" or "confirming")
        {
            if(ActivePaid(c,tx,user,role))return false;
            using var competing=Cmd(c,tx,"SELECT COUNT(*) FROM dbo.WorkspaceSubscriptionPayments WHERE UserId=@u AND Role=@role AND PaymentId<>@id AND Mode='sandbox' AND Status IN ('initiating','awaiting_confirmation','confirming','uncertain')",("@u",user),("@role",role),("@id",id));
            if((int)competing.ExecuteScalar()!>0)return false;
        }
        using var q=Cmd(c,tx,"""
            UPDATE p SET Status=@to,MessageId=COALESCE(@msg,MessageId),InstructionId=COALESCE(@ins,InstructionId),UpdatedAt=SYSUTCDATETIME()
            FROM dbo.WorkspaceSubscriptionPayments p JOIN dbo.Users u ON u.UserId=p.UserId AND u.Role=p.Role AND u.IsActive=1
            WHERE p.UserId=@u AND p.Role=@role AND p.PaymentId=@id AND p.Mode=@mode AND p.Status=@from
            """,("@u",user),("@role",role),("@id",id),("@mode",mode),("@from",from),("@to",to),("@msg",message),("@ins",instruction));
        var changed=q.ExecuteNonQuery()==1;
        tx.Commit();
        if(changed)audit.TryAppend(user,role,"payment.status","workspace_payment",id.ToString(),mode+": "+from+" to "+to,"workspace-payment:"+id+":"+from+":"+to);
        return changed;
    }
    // With JoPACC off, an untouched gateway checkout can still be paid by the local simulation.
    public bool UseLocalDemo(int user,string role,Guid id)
    {
        using var c=database.Open();using var q=Database.Command(c,"UPDATE dbo.WorkspaceSubscriptionPayments SET Mode='demo',UpdatedAt=SYSUTCDATETIME() WHERE UserId=@u AND Role=@role AND PaymentId=@id AND Mode='sandbox' AND Status='created' AND MessageId IS NULL",("@u",user),("@role",role),("@id",id));
        return q.ExecuteNonQuery()==1;
    }
    public bool Complete(int user,string role,Guid id,string mode,string? confirmation,string? markerCard=null,string? markerExpiry=null,string? markerCode=null)
    {
        if(!WorkspaceSubscriptionPolicy.ValidRole(role)||mode is not ("demo" or "sandbox")||
           mode=="demo"&&!SeekerSubscriptionPolicy.ValidDemoCard(markerCard,markerExpiry,markerCode)||
           mode=="sandbox"&&string.IsNullOrWhiteSpace(confirmation))return false;
        using var c=database.Open();using var tx=c.BeginTransaction(IsolationLevel.Serializable);
        if(!LockRole(c,tx,user,role))return false;
        WorkspacePayment? payment;
        using(var q=Cmd(c,tx,$"SELECT {Columns} FROM dbo.WorkspaceSubscriptionPayments WITH (UPDLOCK,HOLDLOCK) WHERE UserId=@u AND Role=@role AND PaymentId=@id AND Mode=@mode",("@u",user),("@role",role),("@id",id),("@mode",mode)))
        using(var r=q.ExecuteReader())payment=r.Read()?Read(r):null;
        if(payment is null||payment.Product!=WorkspaceSubscriptionPolicy.Product(role)||payment.Amount!=WorkspaceSubscriptionPolicy.Price(role)||payment.Currency!=WorkspaceSubscriptionPolicy.Currency||
           payment.Status!=(mode=="demo"?"created":"confirming")||mode=="sandbox"&&(string.IsNullOrWhiteSpace(payment.MessageId)||string.IsNullOrWhiteSpace(payment.InstructionId)))return false;
        if(ActivePaid(c,tx,user,role))return false;
        if(mode=="demo")
        {
            using var pending=Cmd(c,tx,"SELECT COUNT(*) FROM dbo.WorkspaceSubscriptionPayments WHERE UserId=@u AND Role=@role AND PaymentId<>@id AND Mode='sandbox' AND Status IN ('initiating','awaiting_confirmation','confirming','uncertain')",("@u",user),("@role",role),("@id",id));
            if((int)pending.ExecuteScalar()!>0)return false;
        }
        using(var update=Cmd(c,tx,"UPDATE dbo.WorkspaceSubscriptionPayments SET Status=@done,ConfirmationId=@confirmation,UpdatedAt=SYSUTCDATETIME() WHERE PaymentId=@id AND UserId=@u AND Role=@role AND Status=@from AND Amount=@amount AND Currency='JOD' AND Product=@product",("@done",mode+"_confirmed"),("@confirmation",confirmation),("@id",id),("@u",user),("@role",role),("@from",payment.Status),("@amount",payment.Amount),("@product",payment.Product)))
        if(update.ExecuteNonQuery()!=1)return false;
        using(var grant=Cmd(c,tx,"""
            IF NOT EXISTS(SELECT 1 FROM dbo.WorkspaceSubscriptions WHERE UserId=@u)
                INSERT dbo.WorkspaceSubscriptions(UserId,Role,TestPaidThrough) VALUES(@u,@role,DATEADD(month,1,SYSUTCDATETIME()));
            ELSE UPDATE dbo.WorkspaceSubscriptions SET
                TestPaidThrough=DATEADD(month,1,CASE WHEN Role=@role AND TestPaidThrough>SYSUTCDATETIME() THEN TestPaidThrough ELSE SYSUTCDATETIME() END),
                Role=@role WHERE UserId=@u;
            """,("@u",user),("@role",role)))grant.ExecuteNonQuery();
        tx.Commit();audit.TryAppend(user,role,"payment.confirmed","workspace_payment",id.ToString(),mode+" "+role+" Pro test payment confirmed.","workspace-payment:"+id+":confirmed");return true;
    }
    private const string ActivePaymentSql="""
        SELECT TOP(1) p.PaymentId,p.Amount,p.Currency,p.UpdatedAt FROM dbo.WorkspaceSubscriptionPayments p
        JOIN dbo.WorkspaceSubscriptions s ON s.UserId=p.UserId AND s.Role=p.Role AND s.TestPaidThrough>SYSUTCDATETIME()
        JOIN dbo.Users u ON u.UserId=p.UserId AND u.Role=p.Role
        WHERE p.UserId=@u AND p.Role=@role AND p.Status IN ('demo_confirmed','sandbox_confirmed') ORDER BY p.UpdatedAt DESC
        """;
    // A confirmed payment is only updated again by a refund, so UpdatedAt is when the subscription started.
    private static ActiveSubscriptionPayment? ReadActive(SqlCommand q)
    {
        using var r=q.ExecuteReader();
        return r.Read()?new(r.GetGuid(0),r.GetDecimal(1),r.GetString(2).Trim(),DateTime.SpecifyKind(r.GetDateTime(3),DateTimeKind.Utc)):null;
    }
    public ActiveSubscriptionPayment? ActivePayment(int user,string role)
    {
        using var c=database.Open();using var q=Database.Command(c,ActivePaymentSql,("@u",user),("@role",role));return ReadActive(q);
    }
    // refundPromised is what the confirmation dialog told the user; a refund is never silently dropped.
    public SubscriptionCancelOutcome Cancel(int user,string role,bool refundPromised)
    {
        using var c=database.Open();using var tx=c.BeginTransaction(IsolationLevel.Serializable);
        if(!LockRole(c,tx,user,role)||!ActivePaid(c,tx,user,role))return SubscriptionCancelOutcome.NotActive;
        ActiveSubscriptionPayment? payment;
        using(var q=Cmd(c,tx,ActivePaymentSql,("@u",user),("@role",role)))payment=ReadActive(q);
        using var clock=Cmd(c,tx,"SELECT SYSUTCDATETIME()");
        var refund=payment?.Refundable(DateTime.SpecifyKind((DateTime)clock.ExecuteScalar()!,DateTimeKind.Utc))==true;
        if(refundPromised&&!refund)return SubscriptionCancelOutcome.RefundWindowClosed;
        if(refund)
        {
            using var refunded=Cmd(c,tx,"UPDATE dbo.WorkspaceSubscriptionPayments SET Status='refunded',UpdatedAt=SYSUTCDATETIME() WHERE UserId=@u AND Role=@role AND PaymentId=@id AND Status IN ('demo_confirmed','sandbox_confirmed')",("@u",user),("@role",role),("@id",payment!.Id));
            if(refunded.ExecuteNonQuery()!=1)return SubscriptionCancelOutcome.NotActive;
        }
        using var end=Cmd(c,tx,"UPDATE dbo.WorkspaceSubscriptions SET TestPaidThrough=SYSUTCDATETIME() WHERE UserId=@u AND Role=@role",("@u",user),("@role",role));
        end.ExecuteNonQuery();tx.Commit();
        audit.TryAppend(user,role,"subscription.cancelled","workspace_payment",payment?.Id.ToString()??user.ToString(),
            refund?"Pro cancelled within 24 hours; test payment refunded.":"Pro cancelled after 24 hours; no refund.",payment is null?null:"workspace-payment:"+payment.Id+":cancelled");
        return refund?SubscriptionCancelOutcome.Refunded:SubscriptionCancelOutcome.CancelledWithoutRefund;
    }
    public void RecordAnalysis(int user,string role,string operationId)
    {
        if(role!=WorkspaceSubscriptionPolicy.Employer||string.IsNullOrWhiteSpace(operationId)||operationId.Length>100)return;
        using var c=database.Open();using var q=Database.Command(c,"""
            IF EXISTS(SELECT 1 FROM dbo.Users WHERE UserId=@u AND Role=@role)
            AND NOT EXISTS(SELECT 1 FROM dbo.WorkspaceSubscriptionUsage WHERE UserId=@u AND Role=@role AND Feature='candidate_analysis' AND OperationId=@op)
                INSERT dbo.WorkspaceSubscriptionUsage(UserId,Role,Feature,OperationId) VALUES(@u,@role,'candidate_analysis',@op)
            """,("@u",user),("@role",role),("@op",operationId));q.ExecuteNonQuery();
    }
    public int AnalysesThisMonth(int user)
    {
        using var c=database.Open();using var q=Database.Command(c,"SELECT COUNT(*) FROM dbo.WorkspaceSubscriptionUsage WHERE UserId=@u AND Role='employer' AND Feature='candidate_analysis' AND CompletedAt>=DATEFROMPARTS(YEAR(SYSUTCDATETIME()),MONTH(SYSUTCDATETIME()),1)",("@u",user));return (int)q.ExecuteScalar()!;
    }
    public int PublishedJobsThisMonth(int user)
    {
        using var c=database.Open();using var q=Database.Command(c,"SELECT COUNT(*) FROM dbo.Jobs WHERE PostedByUserId=@u AND PostedAt>=DATEFROMPARTS(YEAR(SYSUTCDATETIME()),MONTH(SYSUTCDATETIME()),1) AND PostedAt<DATEADD(month,1,DATEFROMPARTS(YEAR(SYSUTCDATETIME()),MONTH(SYSUTCDATETIME()),1))",("@u",user));return (int)q.ExecuteScalar()!;
    }
    public (int Published,int Bookings) ExpertUsage(int user)
    {
        using var c=database.Open();using var q=Database.Command(c,"SELECT (SELECT COUNT(*) FROM dbo.ExpertPublishedSessions WHERE ExpertUserId=@u AND IsPublished=1),(SELECT COUNT(*) FROM dbo.ExpertBookings WHERE ExpertUserId=@u)",("@u",user));
        using var r=q.ExecuteReader();r.Read();return(r.GetInt32(0),r.GetInt32(1));
    }
}
