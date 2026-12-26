using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SpeakUp.Controllers;
using SpeakUp.Models;

int checks=0;
void Check(bool condition,string label){if(!condition)throw new Exception(label);checks++;Console.WriteLine("PASS "+label);}
void CheckThrows<T>(Action action,string label) where T:Exception
{try{action();throw new Exception("Expected "+typeof(T).Name+": "+label);}catch(T){Check(true,label);}}
var attr=typeof(AdminController).GetCustomAttribute<AuthorizeAttribute>();
Check(attr?.Roles=="admin","both ledger routes inherit Admin authorization");
Check(typeof(AdminController).GetMethod("SandboxPayments") is not null && typeof(AdminController).GetMethod("AuditLog") is not null,"admin route actions exist");
Check(typeof(EmployerController).GetCustomAttribute<AuthorizeAttribute>()?.Roles=="employer"&&
    typeof(ExpertController).GetMethod("Subscriptions")!.GetCustomAttribute<AuthorizeAttribute>()?.Roles=="expert",
    "role plan routes require their server-side roles");
Check(File.ReadAllText(Path.Combine(Directory.GetCurrentDirectory(),"wwwroot/js/navigation.js")).Contains("/Employer/Subscriptions")&&
    File.ReadAllText(Path.Combine(Directory.GetCurrentDirectory(),"Views/Expert/_ExpertNavigation.cshtml")).Contains("Subscriptions"),
    "both workspaces link to plans in their sidebar");
Check(LegacyRoutes.PageUrl("/Admin/admin-payments.html")=="/Admin/SandboxPayments" && LegacyRoutes.PageUrl("/Admin/admin-audit.html")=="/Admin/AuditLog","legacy route links resolve");
AdminPaymentRow Row(string mode,string status,decimal amount,string? msg="m",string? ins="i",string? confirm="c")=>
    new(Guid.NewGuid(),1,mode,"monthly",status,amount,"JOD",DateTime.UtcNow,DateTime.UtcNow,msg,ins,confirm);
Check(Row("sandbox","sandbox_confirmed",20).Verified,"verified sandbox confirmation");
Check(!Row("demo","demo_confirmed",5).Verified&&!Row("sandbox","created",5).Verified&&!Row("sandbox","sandbox_confirmed",20,ins:null).Verified,"demo pending and incomplete excluded");
Check(WorkspaceSubscriptionPolicy.Price("employer")==30m&&WorkspaceSubscriptionPolicy.Price("expert")==15m&&
    WorkspaceSubscriptionPolicy.Product("employer")=="employer_pro"&&WorkspaceSubscriptionPolicy.Product("expert")=="expert_pro","role prices and products");
Check(WorkspaceSubscriptionPolicy.Limit("employer","published_job",false)==2&&WorkspaceSubscriptionPolicy.Limit("employer","published_job",true)==10&&
    WorkspaceSubscriptionPolicy.Limit("employer","candidate_analysis",false)==5&&WorkspaceSubscriptionPolicy.Limit("employer","candidate_analysis",true)==50&&
    WorkspaceSubscriptionPolicy.Limit("expert","published_job",false) is null,"only approved numeric limits");
Check(WorkspaceSubscriptionPolicy.Allows("employer","published_job",false,999,false)&&
    WorkspaceSubscriptionPolicy.Allows("employer","candidate_analysis",false,999,false)&&
    WorkspaceSubscriptionPolicy.FeatureEligible("expert","ai_session_report",false,false),"usage and feature blocking off");
Check(!WorkspaceSubscriptionPolicy.FeatureEligible("expert","ai_session_report",false,true)&&
    WorkspaceSubscriptionPolicy.FeatureEligible("expert","ai_session_report",true,true),"future expert feature eligibility");
var disabledRoleGateway=new JoPaccWorkspaceGateway(new HttpClient(new NoNetwork()),new ConfigurationBuilder().Build(),new TestEnvironment());
Check(!disabledRoleGateway.Enabled,"Employer and Expert sandbox disabled by default");
var developmentFlags=new ConfigurationBuilder().AddJsonFile(Path.Combine(Directory.GetCurrentDirectory(),"appsettings.Development.json")).Build();
Check(new JoPaccWorkspaceGateway(new HttpClient(new NoNetwork()),developmentFlags,new TestEnvironment()).Enabled&&
    developmentFlags.GetValue<bool>("SeekerSubscriptions:EnableJoPaccSandbox"),"Development enables both role and existing seeker sandbox");
var disabledOrder=new WorkspacePayment(Guid.NewGuid(),1,"employer","employer_pro","sandbox","created",30m,"JOD",null,null,null,DateTime.UtcNow);
try { using var unexpected=await disabledRoleGateway.Start(disabledOrder,CancellationToken.None);throw new Exception("Disabled gateway sent HTTP."); }
catch(InvalidOperationException) { Check(true,"disabled role gateway cannot send HTTP"); }
var roleFlag=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"WorkspaceSubscriptions:EnableJoPaccSandbox","true"}}).Build();
Check(!new JoPaccWorkspaceGateway(new HttpClient(new NoNetwork()),roleFlag,new TestEnvironment{EnvironmentName="Production"}).Enabled,"role sandbox cannot run in Production");
var capture=new CaptureHttp();var activeRoleGateway=new JoPaccWorkspaceGateway(new HttpClient(capture),roleFlag,new TestEnvironment());
foreach(var role in new[]{"employer","expert"})
{
    var order=new WorkspacePayment(Guid.NewGuid(),1,role,WorkspaceSubscriptionPolicy.Product(role),"sandbox","created",WorkspaceSubscriptionPolicy.Price(role),"JOD","message","instruction",null,DateTime.UtcNow);
    using var started=await activeRoleGateway.Start(order,CancellationToken.None);
    using var status=await activeRoleGateway.Status(order,CancellationToken.None);
    using var confirmedRole=await activeRoleGateway.Confirm(order,CancellationToken.None);
    var request=capture.Requests[^3];
    Check(request.Body!.Contains("\"amount\":"+WorkspaceSubscriptionPolicy.Price(role).ToString(System.Globalization.CultureInfo.InvariantCulture))&&
        request.Body.Contains("\"currency\":\"JOD\"")&&request.Body.Contains("WS-"+order.Id.ToString("N")),"fake gateway amount currency anonymous reference "+role);
    Check(!request.Body.Contains("4242")&&!request.Body.Contains("DEMO USER")&&!request.Body.Contains("cardNumber"),"fake gateway carries no card data "+role);
    Check(capture.Requests[^2].Uri.EndsWith("/message")&&capture.Requests[^1].Body!.Contains("\"instructionId\":\"instruction\""),"fake gateway status and confirmation paths "+role);
}

var config=new ConfigurationBuilder().AddJsonFile(Path.Combine(Directory.GetCurrentDirectory(),"appsettings.json")).Build();
var source=config.GetConnectionString("SpeakUp");
if(string.IsNullOrWhiteSpace(source)){Console.WriteLine("SKIP isolated SQL: no local connection configured.");return;}
if(args.Contains("--install-audit"))
{
    var installBuilder=new SqlConnectionStringBuilder(source){DataSource="localhost",TrustServerCertificate=true,ConnectTimeout=4};
    if(string.IsNullOrWhiteSpace(installBuilder.InitialCatalog)||installBuilder.InitialCatalog.Equals("master",StringComparison.OrdinalIgnoreCase))throw new Exception("Refusing to install audit outside the configured application database.");
    using var connection=new SqlConnection(installBuilder.ConnectionString);connection.Open();
    using var install=new SqlCommand(File.ReadAllText(Path.Combine(Directory.GetCurrentDirectory(),"Sql/AdminAuditSetup.sql")),connection);
    install.ExecuteNonQuery();
    using var check=new SqlCommand("SELECT CASE WHEN OBJECT_ID('dbo.AdminAuditEvents','U') IS NOT NULL THEN 1 ELSE 0 END",connection);
    Check((int)check.ExecuteScalar()! == 1,"additive audit table installed in configured local database");
    return;
}
if(args.Contains("--install-workspace"))
{
    var installBuilder=new SqlConnectionStringBuilder(source){DataSource="localhost",TrustServerCertificate=true,ConnectTimeout=4};
    if(string.IsNullOrWhiteSpace(installBuilder.InitialCatalog)||installBuilder.InitialCatalog.Equals("master",StringComparison.OrdinalIgnoreCase))throw new Exception("Refusing to install outside the configured application database.");
    using var connection=new SqlConnection(installBuilder.ConnectionString);connection.Open();
    using var install=new SqlCommand(File.ReadAllText(Path.Combine(Directory.GetCurrentDirectory(),"Sql/WorkspaceSubscriptionsSetup.sql")),connection);
    install.ExecuteNonQuery();
    using var check=new SqlCommand("SELECT CASE WHEN OBJECT_ID('dbo.WorkspaceSubscriptions','U') IS NOT NULL AND OBJECT_ID('dbo.WorkspaceSubscriptionPayments','U') IS NOT NULL THEN 1 ELSE 0 END",connection);
    Check((int)check.ExecuteScalar()! == 1,"additive role subscription tables installed in configured local database");
    return;
}
if(args.Contains("--verify-local-reads"))
{
    var localBuilder=new SqlConnectionStringBuilder(source){DataSource="localhost",TrustServerCertificate=true,ConnectTimeout=4};
    var localConfig=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"ConnectionStrings:SpeakUp",localBuilder.ConnectionString}}).Build();
    var localDb=new Database(localConfig);
    var payments=new AdminLedgerStore(localDb).Payments(null,null,null,1);
    var events=new AdminAuditStore(localDb,NullLogger<AdminAuditStore>.Instance).Events(null,null,null,null,null,1);
    Check(payments.Ready&&events.Ready,"configured local database supports both Admin read pages");
    Console.WriteLine("Local read models loaded; no records changed.");
    return;
}
var masterBuilder=new SqlConnectionStringBuilder(source){DataSource="localhost",InitialCatalog="master",TrustServerCertificate=true,ConnectTimeout=4};
var testName="SpeakUpAdminLedgerQA_"+Guid.NewGuid().ToString("N");
var created=false;
try
{
    using(var master=new SqlConnection(masterBuilder.ConnectionString))
    {
        master.Open();using var create=new SqlCommand("CREATE DATABASE ["+testName+"]",master);create.ExecuteNonQuery();created=true;
    }
    var testBuilder=new SqlConnectionStringBuilder(masterBuilder.ConnectionString){InitialCatalog=testName};
    var cfg=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"ConnectionStrings:SpeakUp",testBuilder.ConnectionString}}).Build();
    var db=new Database(cfg);
    using(var c=db.Open())
    {
        using var users=new SqlCommand("""
            CREATE TABLE dbo.Users(UserId INT NOT NULL PRIMARY KEY,Role VARCHAR(16) NOT NULL,IsActive BIT NOT NULL DEFAULT 1,
                EmailConfirmationRequired BIT NOT NULL DEFAULT 0,EmailConfirmedAt DATETIME2 NULL);
            INSERT dbo.Users(UserId,Role) VALUES(1,'job_seeker'),(2,'employer'),(3,'expert'),(4,'employer'),(5,'expert'),(6,'job_seeker'),(7,'job_seeker'),(8,'job_seeker');
            CREATE TABLE dbo.Jobs(PostedByUserId INT NOT NULL,PostedAt DATETIME2 NULL);
            CREATE TABLE dbo.ExpertPublishedSessions(ExpertUserId INT NOT NULL,IsPublished BIT NOT NULL);
            CREATE TABLE dbo.ExpertBookings(ExpertUserId INT NOT NULL);
            """,c);users.ExecuteNonQuery();
        var root=Directory.GetCurrentDirectory();
        foreach(var script in new[]{"Sql/SeekerSubscriptionsSetup.sql","Sql/AdminAuditSetup.sql","Sql/WorkspaceSubscriptionsSetup.sql"})
        {using var cmd=new SqlCommand(File.ReadAllText(Path.Combine(root,script)),c){CommandTimeout=30};cmd.ExecuteNonQuery();}
        using var seed=new SqlCommand("""
            INSERT dbo.SeekerSubscriptionPayments(PaymentId,UserId,Mode,Status,Amount,Currency,Product,MessageId,InstructionId,ConfirmationId)
            VALUES
            (NEWID(),1,'sandbox','sandbox_confirmed',20,'JOD','monthly','m20','i20','c20'),
            (NEWID(),1,'sandbox','sandbox_confirmed',5,'JOD','interview','m5','i5','c5'),
            (NEWID(),1,'sandbox','sandbox_confirmed',999,'JOD','monthly','m999',NULL,'c999'),
            (NEWID(),1,'sandbox','created',5,'JOD','interview',NULL,NULL,NULL),
            (NEWID(),2,'sandbox','uncertain',20,'JOD','monthly',NULL,NULL,NULL),
            (NEWID(),2,'demo','demo_confirmed',20,'JOD','monthly',NULL,NULL,NULL)
            """,c);seed.ExecuteNonQuery();
    }
    var ledger=new AdminLedgerStore(db);var page=ledger.Payments(null,null,null,1);
    Check(page.Ready&&page.Confirmed.Single().Amount==25m&&page.Confirmed.Single().Count==2,"SQL total excludes demo pending and incomplete confirmations");
    Check(page.Pending==1&&page.Failed==1&&page.LocalDemo==1&&page.Total==6,"SQL status counts");
    Check(ledger.Payments("sandbox_confirmed",null,null,1).Total==3&&ledger.Payments("created",null,null,1).Total==1,"SQL status filters");
    Check(ledger.Payments("created",DateTime.UtcNow.AddDays(1),null,1).Total==0,"SQL date filter");
    var audit=new AdminAuditStore(db,NullLogger<AdminAuditStore>.Instance);
    audit.TryAppend(1,"admin","settings.save","settings","general","Settings saved.","test:one");
    audit.TryAppend(1,"admin","settings.save","settings","general","Settings saved.","test:one");
    audit.TryAppend(2,"job_seeker","payment.confirmed","subscription_payment","test","Sandbox test confirmed.","test:two");
    audit.TryAppend(1,"admin","user.delete","user","1","Self deletion blocked.","test:three","failed");
    Check(audit.Events(null,null,null,null,null,1).Total==3,"append-only event key prevents duplicate");
    Check(audit.Events("settings.save",null,null,null,null,1).Total==1&&audit.Events(null,"success","subscription_payment",null,null,1).Total==1,"audit action outcome and search filters");
    Check(audit.Events(null,"failed",null,null,null,1).Total==1,"failed action outcome filter");
    Check(audit.Events(null,null,null,DateTime.UtcNow.AddDays(1),null,1).Total==0,"audit date filter");
    try
    {
        using var c=db.Open();using var update=new SqlCommand("UPDATE dbo.AdminAuditEvents SET Summary='changed' WHERE EventKey='test:one'",c);update.ExecuteNonQuery();
        throw new Exception("Audit event changed unexpectedly.");
    }
    catch(SqlException error) when(error.Number==50001){Check(true,"stored audit events cannot be edited");}
    var subscriptions=new SeekerSubscriptionStore(db,audit);
    var paymentId=subscriptions.CreateOrReuse(1,"sandbox",SeekerSubscriptionPolicy.InterviewProduct);
    Check(!subscriptions.Transition(2,paymentId,"sandbox","created","initiating")&&subscriptions.Transition(1,paymentId,"sandbox","created","initiating"),"payment transition enforces ownership");
    Check(subscriptions.Transition(1,paymentId,"sandbox","initiating","awaiting_confirmation","sandbox-message","sandbox-instruction")&&
        subscriptions.Transition(1,paymentId,"sandbox","awaiting_confirmation","confirming"),"verified references saved before confirmation");
    Check(subscriptions.CompleteTestPayment(1,paymentId,"sandbox","sandbox-confirmation")&&
        !subscriptions.CompleteTestPayment(1,paymentId,"sandbox","sandbox-confirmation")&&subscriptions.Membership(1).InterviewCredits==1,
        "confirmed sandbox credit is granted once");
    var repeatCredit=subscriptions.CreateOrReuse(1,"demo",SeekerSubscriptionPolicy.InterviewProduct);
    Check(subscriptions.CompleteTestPayment(1,repeatCredit,"demo",null,"demo-visa","demo-expiry","demo-code")&&
        subscriptions.Membership(1).InterviewCredits==2,"distinct one-time interview purchases remain repeatable");
    Check(subscriptions.StartDemoTrial(8,"demo-visa","demo-expiry","demo-code"),"local seeker trial starts");
    var trialUpgrade=subscriptions.CreateOrReuse(8,"demo",SeekerSubscriptionPolicy.MonthlyProduct);
    Check(subscriptions.CompleteTestPayment(8,trialUpgrade,"demo",null,"demo-visa","demo-expiry","demo-code")&&
        subscriptions.HasActivePaid(8),"active trial can upgrade to paid Pro");
    var seekerMonthly=subscriptions.CreateOrReuse(6,"demo",SeekerSubscriptionPolicy.MonthlyProduct);
    Check(subscriptions.CompleteTestPayment(6,seekerMonthly,"demo",null,"demo-visa","demo-expiry","demo-code")&&subscriptions.HasActivePaid(6),"seeker monthly plan activates");
    var seekerPaidThrough=subscriptions.Membership(6).PaidThrough;
    CheckThrows<MonthlyPlanActiveException>(()=>subscriptions.CreateOrReuse(6,"sandbox",SeekerSubscriptionPolicy.MonthlyProduct),"seeker active monthly plan blocks another checkout");
    Check(subscriptions.CreateOrReuse(6,"demo",SeekerSubscriptionPolicy.InterviewProduct)!=seekerMonthly&&subscriptions.Membership(6).PaidThrough==seekerPaidThrough,
        "one-time interview checkout stays separate from monthly plan");
    var staleSeeker=subscriptions.CreateOrReuse(7,"demo",SeekerSubscriptionPolicy.MonthlyProduct);
    var secondSeeker=subscriptions.CreateOrReuse(7,"sandbox",SeekerSubscriptionPolicy.MonthlyProduct);
    Check(subscriptions.Transition(7,secondSeeker,"sandbox","created","initiating")&&
        !subscriptions.CompleteTestPayment(7,staleSeeker,"demo",null,"demo-visa","demo-expiry","demo-code"),
        "unresolved sandbox attempt protects older seeker demo checkout");
    using(var c=db.Open())using(var expire=new SqlCommand("UPDATE dbo.SeekerSubscriptions SET TestPaidThrough=DATEADD(day,-1,SYSUTCDATETIME()) WHERE UserId=6",c))expire.ExecuteNonQuery();
    Check(!subscriptions.HasActivePaid(6)&&subscriptions.CreateOrReuse(6,"sandbox",SeekerSubscriptionPolicy.MonthlyProduct)!=seekerMonthly,
        "expired seeker monthly plan can be purchased again");
    var parallelSeeker=await Task.WhenAll(Task.Run(()=>subscriptions.CreateOrReuse(6,"sandbox",SeekerSubscriptionPolicy.MonthlyProduct)),
        Task.Run(()=>subscriptions.CreateOrReuse(6,"sandbox",SeekerSubscriptionPolicy.MonthlyProduct)));
    Check(parallelSeeker[0]==parallelSeeker[1],"concurrent seeker checkout requests reuse one pending attempt");
    Check(audit.Events("payment.confirmed",null,paymentId.ToString(),null,null,1).Total==1,"subscription confirmation creates one safe audit event");
    var workspace=new WorkspaceSubscriptionStore(db,audit);
    Check(workspace.Ready()&&workspace.Membership(2,"employer").PaidThrough is null&&workspace.Membership(3,"expert").PaidThrough is null,"role plans start Free");
    var employerPayment=workspace.CreateOrReuse(2,"employer","demo");
    var expertPayment=workspace.CreateOrReuse(3,"expert","demo");
    Check(workspace.Payment(2,"employer",employerPayment)!.Amount==30m&&workspace.Payment(3,"expert",expertPayment)!.Amount==15m,"server prices Employer and Expert separately");
    Check(workspace.Payment(3,"expert",employerPayment) is null&&workspace.Payment(2,"employer",expertPayment) is null,"payment ownership and role isolation");
    Check(!workspace.Complete(2,"expert",employerPayment,"demo",null,"demo-visa","demo-expiry","demo-code")&&
        !workspace.Complete(2,"employer",employerPayment,"demo",null),"wrong role and missing mock marker denied");
    Check(workspace.Complete(2,"employer",employerPayment,"demo",null,"demo-visa","demo-expiry","demo-code")&&
        workspace.Complete(3,"expert",expertPayment,"demo",null,"demo-visa","demo-expiry","demo-code"),"local demo Pro grants each role independently");
    var through=workspace.Membership(2,"employer").PaidThrough;
    Check(!workspace.Complete(2,"employer",employerPayment,"demo",null,"demo-visa","demo-expiry","demo-code")&&
        workspace.Membership(2,"employer").PaidThrough==through,"repeat confirmation never extends membership");
    Check(workspace.Membership(3,"expert").IsPro(DateTime.UtcNow)&&!workspace.Membership(3,"employer").IsPro(DateTime.UtcNow),"no cross-role entitlement");
    CheckThrows<MonthlyPlanActiveException>(()=>workspace.CreateOrReuse(2,"employer","sandbox"),"employer active plan blocks another checkout");
    CheckThrows<MonthlyPlanActiveException>(()=>workspace.CreateOrReuse(3,"expert","sandbox"),"expert active plan blocks another checkout");
    workspace.RecordAnalysis(2,"employer","analysis:one");workspace.RecordAnalysis(2,"employer","analysis:one");workspace.RecordAnalysis(3,"expert","analysis:wrong");
    Check(workspace.AnalysesThisMonth(2)==1&&workspace.AnalysesThisMonth(3)==0,"analysis usage deduplicated and role bound");
    using(var c=db.Open())
    {
        using var activity=new SqlCommand("INSERT dbo.Jobs(PostedByUserId,PostedAt) VALUES(2,SYSUTCDATETIME()); INSERT dbo.ExpertPublishedSessions(ExpertUserId,IsPublished) VALUES(3,1); INSERT dbo.ExpertBookings(ExpertUserId) VALUES(3)",c);activity.ExecuteNonQuery();
    }
    Check(workspace.PublishedJobsThisMonth(2)==1&&workspace.ExpertUsage(3)==(1,1),"actual job and expert usage counted");
    var olderDemo=workspace.CreateOrReuse(4,"employer","demo");
    var newerSandbox=workspace.CreateOrReuse(4,"employer","sandbox");
    Check(olderDemo!=newerSandbox&&workspace.Payment(4,"employer",olderDemo)!.Mode=="demo"&&
        workspace.Payment(4,"employer",newerSandbox)!.Mode=="sandbox","enabling sandbox creates a new attempt without relabeling local demo history");
    Check(workspace.Transition(4,"employer",newerSandbox,"sandbox","created","initiating")&&
        !workspace.Complete(4,"employer",olderDemo,"demo",null,"demo-visa","demo-expiry","demo-code"),
        "unresolved sandbox attempt protects older employer demo checkout");
    var parallelWorkspace=await Task.WhenAll(Task.Run(()=>workspace.CreateOrReuse(4,"employer","sandbox")),
        Task.Run(()=>workspace.CreateOrReuse(4,"employer","sandbox")));
    Check(parallelWorkspace.All(id=>id==newerSandbox),"concurrent employer checkout requests reuse one pending attempt");
    var confirmedWorkspace=workspace.CreateOrReuse(5,"expert","sandbox");
    Check(workspace.Transition(5,"expert",confirmedWorkspace,"sandbox","created","initiating")&&
        workspace.Transition(5,"expert",confirmedWorkspace,"sandbox","initiating","awaiting_confirmation","role-message","role-instruction")&&
        workspace.Transition(5,"expert",confirmedWorkspace,"sandbox","awaiting_confirmation","confirming")&&
        workspace.Complete(5,"expert",confirmedWorkspace,"sandbox","role-confirmation"),"sandbox store confirmation verified without external HTTP");
    using(var c=db.Open())using(var expire=new SqlCommand("UPDATE dbo.WorkspaceSubscriptions SET TestPaidThrough=DATEADD(day,-1,SYSUTCDATETIME()) WHERE UserId=5",c))expire.ExecuteNonQuery();
    Check(!workspace.HasActivePaid(5,"expert")&&workspace.CreateOrReuse(5,"expert","sandbox")!=confirmedWorkspace,
        "expired expert monthly plan can be purchased again");
    Check(ledger.Payments(null,null,null,1).Confirmed.Single().Amount==45m&&
        ledger.Payments(null,null,null,1,"employer").Confirmed.Count==0&&
        ledger.Payments(null,null,null,1,"expert").Confirmed.Single().Amount==15m,"admin totals exclude demo and pending by role");
    Check(ledger.Payments(null,null,null,1).ConfirmedByRole!.Any(x=>x.Role=="job_seeker"&&x.Amount==30m)&&
        ledger.Payments(null,null,null,1).ConfirmedByRole!.Any(x=>x.Role=="expert"&&x.Amount==15m),"confirmed sandbox summary breaks down by role");
    Check(ledger.Payments(null,null,null,1).Plans!.Any(x=>x.Role=="employer"&&x.Jobs==1&&x.Analyses==1)&&
        ledger.Payments(null,null,null,1).Plans!.Any(x=>x.Role=="expert"&&x.Sessions==1&&x.Bookings==1),"admin reflects plan status and meaningful usage");
    Check(ledger.Payments(null,null,null,1,"job_seeker").Plans!.Any(x=>x.UserId==8&&x.CurrentPlan(DateTime.UtcNow)=="Pro")&&
        ledger.Payments(null,null,null,1,"job_seeker").Plans!.Any(x=>x.UserId==6&&x.CurrentPlan(DateTime.UtcNow)=="Free"),
        "admin displays active and expired seeker membership accurately");
    using(var c=db.Open())
    using(var onboarding=new SqlCommand("INSERT dbo.WorkspacePlanOnboarding(UserId,Role) VALUES(3,'expert')",c))onboarding.ExecuteNonQuery();
    var accounts=new Accounts(db);
    Check(accounts.TryPresentWorkspacePlans(3,"expert")&&!accounts.TryPresentWorkspacePlans(3,"expert")&&
        !accounts.TryPresentWorkspacePlans(4,"employer")&&!accounts.TryPresentWorkspacePlans(3,"employer"),"new-role plan introduction once; existing and wrong-role skip");
    using(var c=db.Open())using(var changeRole=new SqlCommand("UPDATE dbo.Users SET Role='expert' WHERE UserId=2",c))changeRole.ExecuteNonQuery();
    Check(!workspace.Membership(2,"employer").IsPro(DateTime.UtcNow)&&workspace.Payment(2,"expert",employerPayment) is null,
        "changing account role cannot reuse old plan or payment");
    var newRolePayment=workspace.CreateOrReuse(2,"expert","demo");
    Check(workspace.Payment(2,"expert",newRolePayment)!.Amount==15m&&workspace.Complete(2,"expert",newRolePayment,"demo",null,"demo-visa","demo-expiry","demo-code")&&
        workspace.Membership(2,"expert").IsPro(DateTime.UtcNow),"new role pays its own price and gets only its own plan");
    using(var c=db.Open())using(var many=new SqlCommand("WITH n AS (SELECT 1 AS value UNION ALL SELECT value+1 FROM n WHERE value<25) INSERT dbo.Users(UserId,Role) SELECT 100+value,'employer' FROM n",c))many.ExecuteNonQuery();
    var firstPlans=ledger.Payments(null,null,null,1,"all",1);var secondPlans=ledger.Payments(null,null,null,1,"all",2);
    Check(firstPlans.PlanPages==2&&firstPlans.Plans!.Count==20&&secondPlans.Plans!.Count==13&&
        !firstPlans.Plans.Select(x=>x.UserId).Intersect(secondPlans.Plans.Select(x=>x.UserId)).Any(),"admin membership pagination covers all role accounts");
    // Cancellation: a full refund during the first 24 hours, none afterwards.
    Check(SubscriptionRefundPolicy.Eligible(DateTime.UnixEpoch,DateTime.UnixEpoch.AddHours(24).AddTicks(-1))&&
        !SubscriptionRefundPolicy.Eligible(DateTime.UnixEpoch,DateTime.UnixEpoch.AddHours(24)),"refund window closes at exactly 24 hours");
    void Sql(string text){using var c=db.Open();using var q=new SqlCommand(text,c);q.ExecuteNonQuery();}
    Sql("INSERT dbo.Users(UserId,Role) VALUES(201,'job_seeker'),(202,'employer'),(203,'expert')");
    var plans=new (string Role,Func<Guid> Buy,Func<bool,SubscriptionCancelOutcome> Cancel,Func<Guid,string> Status,Func<ActiveSubscriptionPayment?> Active,Func<bool> Paid,string Table)[]
    {
        ("job_seeker",()=>{var id=subscriptions.CreateOrReuse(201,"demo");Check(subscriptions.CompleteTestPayment(201,id,"demo",null,"demo-visa","demo-expiry","demo-code"),"job_seeker buys Pro");return id;},
            promised=>subscriptions.Cancel(201,promised),id=>subscriptions.Payment(201,id)!.Status,()=>subscriptions.ActivePayment(201),()=>subscriptions.HasActivePaid(201),"SeekerSubscriptionPayments"),
        ("employer",()=>{var id=workspace.CreateOrReuse(202,"employer","demo");Check(workspace.Complete(202,"employer",id,"demo",null,"demo-visa","demo-expiry","demo-code"),"employer buys Pro");return id;},
            promised=>workspace.Cancel(202,"employer",promised),id=>workspace.Payment(202,"employer",id)!.Status,()=>workspace.ActivePayment(202,"employer"),()=>workspace.HasActivePaid(202,"employer"),"WorkspaceSubscriptionPayments"),
        ("expert",()=>{var id=workspace.CreateOrReuse(203,"expert","demo");Check(workspace.Complete(203,"expert",id,"demo",null,"demo-visa","demo-expiry","demo-code"),"expert buys Pro");return id;},
            promised=>workspace.Cancel(203,"expert",promised),id=>workspace.Payment(203,"expert",id)!.Status,()=>workspace.ActivePayment(203,"expert"),()=>workspace.HasActivePaid(203,"expert"),"WorkspaceSubscriptionPayments")
    };
    foreach(var plan in plans)
    {
        Check(plan.Cancel(false)==SubscriptionCancelOutcome.NotActive,plan.Role+" without Pro has nothing to cancel");
        var first=plan.Buy();
        Check(plan.Active() is {} active&&active.Id==first&&active.Refundable(DateTime.UtcNow),plan.Role+" new plan is refundable");
        // Even if the dialog was opened without a refund promise, an eligible payment is refunded.
        Check(plan.Cancel(plan.Role!="expert")==SubscriptionCancelOutcome.Refunded&&!plan.Paid()&&plan.Status(first)=="refunded",plan.Role+" cancels early with refund");
        Check(plan.Cancel(true)==SubscriptionCancelOutcome.NotActive,plan.Role+" cannot be refunded twice");
        var second=plan.Buy();
        Sql($"UPDATE dbo.{plan.Table} SET UpdatedAt=DATEADD(second,-1,DATEADD(hour,-24,SYSUTCDATETIME())) WHERE PaymentId='{second}'");
        Check(plan.Cancel(true)==SubscriptionCancelOutcome.RefundWindowClosed&&plan.Paid(),plan.Role+" expired refund promise cancels nothing");
        Check(plan.Cancel(false)==SubscriptionCancelOutcome.CancelledWithoutRefund&&!plan.Paid()&&plan.Status(second)=="demo_confirmed",plan.Role+" cancels late without refund");
        Check(plan.Buy()!=second&&plan.Paid(),plan.Role+" can subscribe again after cancelling");
    }
    Check(workspace.Cancel(202,"expert",false)==SubscriptionCancelOutcome.NotActive&&workspace.HasActivePaid(202,"employer"),"cancellation is role bound");
    Check(ledger.Payments("refunded",null,null,1).Total==3&&audit.Events("subscription.cancelled",null,null,null,null,1).Total==6,"refunds and cancellations are visible to admin");
    Console.WriteLine($"{checks} checks passed against disposable SQL database.");
}

catch(SqlException error) when(!created && (error.Number is 4060 or 18456 or 229 or 262 or -1 or 53 or 20))
{Console.WriteLine("SKIP isolated SQL: local database login or CREATE DATABASE permission unavailable (SQL "+error.Number+").");}
finally
{
    if(created)
    {
        SqlConnection.ClearAllPools();
        using var master=new SqlConnection(masterBuilder.ConnectionString);master.Open();
        using var drop=new SqlCommand("ALTER DATABASE ["+testName+"] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE ["+testName+"]",master);drop.ExecuteNonQuery();
    }
}

sealed class NoNetwork:HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct) => throw new Exception("Unexpected external network call.");
}
sealed class CaptureHttp:HttpMessageHandler
{
    public readonly List<(string Uri,string? Body)> Requests=[];
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
    {
        Requests.Add((request.RequestUri!.ToString(),request.Content is null?null:await request.Content.ReadAsStringAsync(ct)));
        return new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent("{}")};
    }
}
sealed class TestEnvironment:Microsoft.AspNetCore.Hosting.IWebHostEnvironment
{
    public string EnvironmentName{get;set;}="Development";public string ApplicationName{get;set;}="SpeakUp";
    public string WebRootPath{get;set;}="";public string ContentRootPath{get;set;}="";
    public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider{get;set;}=new Microsoft.Extensions.FileProviders.NullFileProvider();
    public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider{get;set;}=new Microsoft.Extensions.FileProviders.NullFileProvider();
}
