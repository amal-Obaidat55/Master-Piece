using SpeakUp.Models;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using System.Net;
using System.Net.Http;
using Microsoft.Data.SqlClient;

int checks=0;
void Check(bool condition,string name){if(!condition)throw new Exception(name);checks++;Console.WriteLine("PASS "+name);}
var utc=new DateTime(2026,12,24,13,0,0,DateTimeKind.Utc);
Check(SeekerSubscriptionPolicy.MonthlyPrice==20m&&SeekerSubscriptionPolicy.SingleInterviewPrice==5m&&SeekerSubscriptionPolicy.Currency=="JOD","server catalog");
Check(Enum.GetValues<SeekerAiFeature>().Select(f=>SeekerSubscriptionPolicy.Limit(f,false)).SequenceEqual(new[]{4,3,2,2}),"Free allowances");
Check(Enum.GetValues<SeekerAiFeature>().Select(f=>SeekerSubscriptionPolicy.Limit(f,true)).SequenceEqual(new[]{7,15,8,6}),"Pro allowances");
Check(Enum.GetValues<SeekerAiFeature>().All(f=>SeekerSubscriptionPolicy.Allows(f,false,100000,false,false)),"limits disabled regardless of usage");
Check(!SeekerSubscriptionPolicy.Allows(SeekerAiFeature.Interview,false,4,false,true),"future quota boundary");
Check(SeekerSubscriptionPolicy.Allows(SeekerAiFeature.Interview,false,4,true,true),"first journey exemption");
Check(!SeekerSubscriptionPolicy.ValidDemoCard(null,null,null),"missing card details denied");
Check(!SeekerSubscriptionPolicy.ValidDemoCard("demo-visa","demo-expiry",null),"incomplete demo card denied");
Check(!SeekerSubscriptionPolicy.ValidDemoCard("unexpected","demo-expiry","demo-code"),"unknown card denied");
Check(SeekerSubscriptionPolicy.ValidDemoCard("demo-visa","demo-expiry","demo-code"),"valid mock details only");
Check(SeekerSubscriptionPolicy.DemoTrialAllowed(true,false)&&!SeekerSubscriptionPolicy.DemoTrialAllowed(false,false)&&SeekerSubscriptionPolicy.DemoTrialAllowed(true,true),"local trial remains available with sandbox enabled");
Check(new SeekerMembership(utc,null).TrialEnds==utc.AddDays(7),"seven-day trial");
Check(!SeekerSubscriptionPolicy.CanStartTrial(utc,null,utc.AddDays(8)),"one trial per account");
Check(!new SeekerMembership(utc,null).IsPro(utc.AddDays(7)),"trial expires without charging");
Check(SeekerSubscriptionPolicy.RenewThrough(utc.AddDays(2),utc)==utc.AddDays(2).AddMonths(1),"renew by month, not discard balance");
var payment=new SeekerPayment(Guid.NewGuid(),"sandbox","created",20m,"JOD",null,null,null,utc);
using var good=JsonDocument.Parse("""{"messageId":"msg","totalResult":"Accepted","groupHeader":{"paymentMethod":"DOMESTIC.CLIQ","totalTrxAmount":{"amount":20,"currency":"JOD"}},"instructionsInfo":[{"instructionId":"i","trxAmount":{"amount":"20.000","currency":"JOD"}}]}""");
Check(JoPaccSubscriptionGateway.ValidateInstruction(good.RootElement,payment)==("msg","i"),"valid JoPACC initiation");
Check(JoPaccSubscriptionGateway.ValidateInstruction(good.RootElement,payment with {Amount=5m}) is null,"wrong amount rejected");
Check(JoPaccSubscriptionGateway.ValidateInstruction(good.RootElement,payment with {Currency="USD"}) is null,"wrong currency rejected");
Check(JoPaccSubscriptionGateway.ValidateInstruction(good.RootElement,payment with {MessageId="other"}) is null,"foreign reference rejected");
Check(JoPaccSubscriptionGateway.ValidateInstruction(good.RootElement,payment with {InstructionId="other"}) is null,"wrong instruction rejected");
using var confirmed=JsonDocument.Parse("""{"totalResult":"Accepted","confirmationId":"ok","messageId":"msg","instructionId":"i","groupHeader":{"totalTrxAmount":{"amount":20,"currency":"JOD"}}}""");
Check(JoPaccSubscriptionGateway.ValidateConfirmation(confirmed.RootElement,payment with {MessageId="msg",InstructionId="i"})=="ok","matching confirmation accepted");
Check(JoPaccSubscriptionGateway.ValidateConfirmation(confirmed.RootElement,payment with {Amount=5m,MessageId="msg",InstructionId="i"}) is null,"confirmation amount mismatch rejected");
Check(JoPaccSubscriptionGateway.ValidateConfirmation(confirmed.RootElement,payment with {Currency="USD",MessageId="msg",InstructionId="i"}) is null,"confirmation currency mismatch rejected");
using var confirmation=JsonDocument.Parse(JsonSerializer.Serialize(JoPaccSubscriptionGateway.ConfirmationPayload(payment with {InstructionId="i"})));
Check(!confirmation.RootElement.TryGetProperty("messageId",out _)&&confirmation.RootElement.GetProperty("confirmationInfo")[0].GetProperty("instructionId").GetString()=="i","confirmation shape omits unsupported messageId");
var handler=new FakeHttp();
var empty=new ConfigurationBuilder().Build();
var gateway=new JoPaccSubscriptionGateway(new HttpClient(handler),empty,new Env {EnvironmentName="Development"});
Check(!gateway.Enabled,"default gateway disabled");
try{await gateway.Start(payment,CancellationToken.None);throw new Exception("Unexpected network call.");}catch(InvalidOperationException){}
Check(handler.Calls==0,"disabled mode sends no HTTP");
var enabled=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"SeekerSubscriptions:EnableJoPaccSandbox","true"}}).Build();
Check(!new JoPaccSubscriptionGateway(new HttpClient(handler),enabled,new Env{EnvironmentName="Production"}).Enabled,"production cannot call sandbox or charge");
var active=new JoPaccSubscriptionGateway(new HttpClient(handler),enabled,new Env{EnvironmentName="Development"});
using var response=await active.Start(payment,CancellationToken.None);
Check(handler.Calls==1 && handler.Uri!.StartsWith(JoPaccSubscriptionGateway.SandboxHost) && handler.Idem==payment.Id.ToString(),"sandbox request and stable idempotency");
using var second=await active.Confirm(payment with {InstructionId="i"},CancellationToken.None);
Check(handler.Calls==2 && handler.Idem=="confirm-"+payment.Id,"distinct confirmation idempotency");
foreach(var amount in new[]{5m,20m})
{
    var order=payment with {Id=Guid.NewGuid(),Amount=amount,Product=amount==5m?SeekerSubscriptionPolicy.InterviewProduct:SeekerSubscriptionPolicy.MonthlyProduct,MessageId="msg",InstructionId="i"};
    var instructionJson=JsonSerializer.Serialize(new{messageId="msg",totalResult="Accepted",groupHeader=new{paymentMethod="DOMESTIC.CLIQ",totalTrxAmount=new{amount,currency="JOD"}},instructionsInfo=new[]{new{instructionId="i",trxAmount=new{amount,currency="JOD"}}}});
    handler.ResponseJson.Enqueue(instructionJson);
    handler.ResponseJson.Enqueue(instructionJson);
    handler.ResponseJson.Enqueue("""{"totalResult":"Accepted","confirmationId":"done","messageId":"msg","instructionId":"i"}""");
    using var start=await active.Start(order,CancellationToken.None);
    using var status=await active.Status(order,CancellationToken.None);
    using var finish=await active.Confirm(order,CancellationToken.None);
    Check(JoPaccSubscriptionGateway.ValidateInstruction(start.RootElement,order)==("msg","i")&&JoPaccSubscriptionGateway.ValidateInstruction(status.RootElement,order)==("msg","i")&&JoPaccSubscriptionGateway.ValidateConfirmation(finish.RootElement,order)=="done","mock sandbox sequence verified "+amount);
    var startRequest=handler.Requests[^3];var statusRequest=handler.Requests[^2];var confirmRequest=handler.Requests[^1];
    using var startBody=JsonDocument.Parse(startRequest.Body!);
    Check(startRequest.Method=="POST"&&startBody.RootElement.GetProperty("groupHeader").GetProperty("totalTrxAmount").GetProperty("amount").GetDecimal()==amount,"initiation amount "+amount);
    Check(startBody.RootElement.GetProperty("groupHeader").GetProperty("totalTrxAmount").GetProperty("currency").GetString()=="JOD"&&startRequest.Body!.Contains("SU-"+order.Id.ToString("N")),"currency and anonymous order reference "+amount);
    Check(!startRequest.Body!.Contains("4242")&&!startRequest.Body.Contains("DEMO USER")&&!startRequest.Body.Contains("cardNumber")&&!startRequest.Body.Contains("accountNumber"),"no card or personal details sent "+amount);
    Check(statusRequest.Method=="GET"&&statusRequest.Uri.EndsWith("/msg"),"status by message id "+amount);
    Check(confirmRequest.Method=="POST"&&confirmRequest.Body!.Contains("\"instructionId\":\"i\"")&&confirmRequest.Idem=="confirm-"+order.Id,"confirmation by instruction id "+amount);
}

// Only a connection that never opened may be retried; anything after that stays uncertain.
async Task<Exception> Failure(int port)
{
    using var client=new HttpClient();
    try{await client.PostAsync($"http://127.0.0.1:{port}/",new StringContent("x"));}catch(Exception error){return error;}
    throw new Exception("Expected a failed request.");
}
var listener=new System.Net.Sockets.TcpListener(IPAddress.Loopback,0);listener.Start();
var port=((IPEndPoint)listener.LocalEndpoint).Port;
var dropped=Task.Run(async()=>{using var socket=await listener.AcceptTcpClientAsync();await socket.GetStream().ReadAsync(new byte[1024]);});
var lost=await Failure(port);await dropped;listener.Stop();
Check(!JoPaccSubscriptionGateway.NeverSent(lost),"dropped response stays uncertain");
Check(JoPaccSubscriptionGateway.NeverSent(await Failure(port)),"refused connection can be retried");
Check(!JoPaccSubscriptionGateway.NeverSent(new TaskCanceledException())&&!JoPaccSubscriptionGateway.NeverSent(new HttpRequestException("500",null,HttpStatusCode.InternalServerError)),"timeout and server errors stay uncertain");

if(args is [var databaseName] && databaseName.StartsWith("SpeakUpSubscriptionQA_"))
{
    var cs=$"Server=localhost;Database={databaseName};Integrated Security=True;TrustServerCertificate=True";
    var cfg=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"ConnectionStrings:SpeakUp",cs}}).Build();
    var testDatabase=new Database(cfg);
    var store=new SeekerSubscriptionStore(testDatabase,new AdminAuditStore(testDatabase,Microsoft.Extensions.Logging.Abstractions.NullLogger<AdminAuditStore>.Instance));Check(store.Ready(),"migration installed on isolated test database");
    var accounts=new Accounts(new Database(cfg));
    Check(!accounts.TryPresentSeekerPlans(1)&&!accounts.TryPresentSeekerPlans(2),"existing accounts never redirected");
    var newSeeker=accounts.Register("new-seeker@example.invalid","New Seeker","DemoPassword123",null,requireEmailConfirmation:true);
    Check(newSeeker is not null && !accounts.TryPresentSeekerPlans(newSeeker.Id),"unconfirmed account does not consume first-login plans");
    using (var c=new Database(cfg).Open())
    using (var confirmationCommand=Database.Command(c,"UPDATE dbo.Users SET EmailConfirmedAt=SYSUTCDATETIME() WHERE UserId=@u",("@u",newSeeker!.Id)))
        confirmationCommand.ExecuteNonQuery();
    Check(accounts.TryPresentSeekerPlans(newSeeker!.Id)&&!accounts.TryPresentSeekerPlans(newSeeker.Id),"new confirmed job seeker sees plans exactly once");
    Check(store.Membership(newSeeker.Id).TrialStarted is null && store.Membership(newSeeker.Id).PaidThrough is null,"first-login plans do not activate subscription");
    var another=accounts.Register("new-other@example.invalid","New Other","DemoPassword123",null,role:"employer");
    Check(another is not null && !accounts.TryPresentSeekerPlans(another.Id),"employer never redirected");

    Check(!store.StartDemoTrial(1,null,null,null)&&store.Membership(1).TrialStarted is null,"missing card cannot start trial in database");
    Check(store.StartDemoTrial(1,"demo-visa","demo-expiry","demo-code")&&!store.StartDemoTrial(1,"demo-visa","demo-expiry","demo-code"),"persistent once-only trial with verified mock details");
    Check(store.Membership(1).TrialEnds>DateTime.UtcNow,"trial saved");
    var single=store.CreateOrReuse(2,"demo",SeekerSubscriptionPolicy.InterviewProduct);
    var singleOrder=store.Payment(2,single)!;
    Check(singleOrder.IsSingleInterview && singleOrder.Amount==5m,"single checkout price and product");
    Check(store.CreateOrReuse(2,"demo",SeekerSubscriptionPolicy.InterviewProduct)==single,"same single attempt reused");
    var separate=store.CreateOrReuse(2,"demo",SeekerSubscriptionPolicy.MonthlyProduct);
    Check(separate!=single&&store.Payment(2,separate)!.Amount==20m,"monthly checkout independent and correct price");
    Check(!store.CompleteTestPayment(1,single,"demo",null,"demo-visa","demo-expiry","demo-code"),"single credit cannot be granted to another account");
    Check(!store.CompleteTestPayment(2,single,"demo",null),"single credit needs demo card marker");
    Check(store.CompleteTestPayment(2,single,"demo",null,"demo-visa","demo-expiry","demo-code"),"single test purchase succeeds");
    Check(!store.CompleteTestPayment(2,single,"demo",null,"demo-visa","demo-expiry","demo-code")&&store.Membership(2).InterviewCredits==1,"single credit idempotent");
    Check(store.Membership(2).PaidThrough is null && !store.Membership(2).IsPro(DateTime.UtcNow),"single purchase does not activate Pro");
    using(var c=new Database(cfg).Open())
    using(var stale=Database.Command(c,"UPDATE dbo.SeekerSubscriptionPayments SET Amount=7 WHERE PaymentId=@id",("@id",separate)))stale.ExecuteNonQuery();
    Check(!store.CompleteTestPayment(2,separate,"demo",null,"demo-visa","demo-expiry","demo-code"),"stale unsubmitted amount not accepted");
    var replacement=store.CreateOrReuse(2,"demo",SeekerSubscriptionPolicy.MonthlyProduct);
    Check(replacement!=separate && store.Payment(2,replacement)!.Amount==20m && store.Payment(2,separate)!.Status=="rejected","outdated checkout replaced without changing historical amount");
    var id=store.CreateOrReuse(1,"demo");
    Check(store.CreateOrReuse(1,"demo")==id,"double checkout reuses attempt");
    Check(store.Payment(2,id)==null&&!store.CompleteTestPayment(2,id,"demo",null,"demo-visa","demo-expiry","demo-code"),"account isolation");
    Check(!store.CompleteTestPayment(1,id,"demo",null)&&store.Payment(1,id)!.Status=="created","demo payment without details denied");
    Check(store.CompleteTestPayment(1,id,"demo",null,"demo-visa","demo-expiry","demo-code")&&!store.CompleteTestPayment(1,id,"demo",null,"demo-visa","demo-expiry","demo-code"),"demo confirmation idempotent");
    var paidThrough=store.Membership(1).PaidThrough;Check(paidThrough>DateTime.UtcNow&&store.Payment(1,id)!.Status=="demo_confirmed","test entitlement saved");
    var sid=store.CreateOrReuse(1,"sandbox");
    Check(store.Transition(1,sid,"sandbox","created","initiating"),"single initiation claimed");
    Check(!store.Transition(1,sid,"sandbox","created","initiating"),"duplicate initiation blocked");
    Check(!store.CompleteTestPayment(1,sid,"sandbox","fake"),"initiation never activates");
    Check(store.Transition(1,sid,"sandbox","initiating","awaiting_confirmation","msg-test","i-test"),"store verified references");
    Check(store.Transition(1,sid,"sandbox","awaiting_confirmation","confirming"),"single confirmation claimed");
    Check(store.CompleteTestPayment(1,sid,"sandbox","confirmation-test")&&!store.CompleteTestPayment(1,sid,"sandbox","confirmation-test"),"atomic sandbox test grant");
    store.RecordSuccess(1,SeekerAiFeature.CvAnalysis,"cv:1");store.RecordSuccess(1,SeekerAiFeature.CvAnalysis,"cv:1");
    Check(store.Usage(1,SeekerAiFeature.CvAnalysis,DateTime.UtcNow)==1 && store.Usage(2,SeekerAiFeature.CvAnalysis,DateTime.UtcNow)==0,"deduped usage isolated to account");
    Check(store.Allows(1,SeekerAiFeature.CvAnalysis,false,false,DateTime.UtcNow),"database quota checks remain off");
}
var mepsId=Guid.NewGuid();
string MepsRow(string status,string amount="\"20.00\"",string currency="JOD") =>
    $$$"""{"tran_ref":"T1","tran_type":"Sale","cart_id":"{{{MepsGateway.OrderId(mepsId)}}}","cart_currency":"{{{currency}}}","cart_amount":{{{amount}}},"payment_result":{"response_status":"{{{status}}}"}}""";
MepsOrderState MepsState(string json){using var doc=JsonDocument.Parse(json);return MepsGateway.ReadOrder(doc.RootElement,mepsId,20m);}
Check(MepsState("["+MepsRow("D")+","+MepsRow("A")+"]")==MepsOrderState.Paid&&MepsState(MepsRow("A","20"))==MepsOrderState.Paid,"authorised MEPS payment accepted");
Check(MepsState("["+MepsRow("D")+","+MepsRow("H")+"]")==MepsOrderState.NotPaid&&MepsState("[]")==MepsOrderState.NotPaid&&MepsState("""{"code":2,"message":"none"}""")==MepsOrderState.NotPaid,"declined, held or missing MEPS payment stays unpaid");
Check(MepsState(MepsRow("A","\"5.00\""))==MepsOrderState.Mismatch&&MepsState(MepsRow("A",currency:"USD"))==MepsOrderState.Mismatch,"MEPS amount and currency mismatch rejected");
MepsPaymentLink? MepsLink(string url){using var doc=JsonDocument.Parse($$"""{"tran_ref":"T1","redirect_url":"{{url}}"}""");return MepsGateway.ReadLink(doc.RootElement);}
Check(MepsLink("https://secure.mepspay.com/payment/page/1") is not null&&MepsLink("https://example.com/pay") is null,"MEPS redirect only to a gateway host");
bool MepsOn(string host,string key="unit-test",string environment="Development")=>new MepsGateway(new HttpClient(handler),new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"Meps:BaseUrl",host},{"Meps:ProfileId","1"},{"Meps:ServerKey",key}}).Build(),new Env{EnvironmentName=environment}).Enabled;
Check(MepsOn("https://secure.mepspay.com"),"configured MEPS test profile enabled");
Check(!MepsOn("https://example.com")&&!MepsOn("http://secure.mepspay.com")&&!MepsOn("https://secure.mepspay.com","")&&!MepsOn("https://secure.mepspay.com",environment:"Production"),"MEPS stays off without a key, on another host, HTTP or Production");
Check(PaperScene.ForStage("rejected","A","B") is null&&PaperScene.ForStage("hired","A","B")?.Kind=="hired"&&PaperScene.ForStage("offer","A","B") is {Kind:"stage",Stamp:"Offer"},"stage scenes never celebrate a rejection");
var history=new PaymentHistoryPage("JobSeeker",[new(Guid.NewGuid(),"SpeakUp Pro",new DateTime(2026,1,31),20m,"JOD","refunded")]);
var older=history.WithOlderExample(true,"SpeakUp Pro",20m);
Check(older.Items.Count==2&&older.Items[1].Example&&older.Items[1].CreatedAt.Date==new DateTime(2025,12,12)&&!older.Items[0].Example,"example invoice sits one month before the oldest real one");
Check(history.WithOlderExample(false,"SpeakUp Pro",20m).Items.Count==1&&new PaymentHistoryPage("JobSeeker",[]).WithOlderExample(true,"SpeakUp Pro",20m).Items.Count==0,"no example invoice outside Development or without real payments");
Check(MepsPayer.CleanName("  Sara 4242 Ali ","Account")=="Sara  Ali"&&MepsPayer.CleanName("4242424242424242","Account Name")=="Account Name","MEPS payer name never carries card digits");
Console.WriteLine($"{checks} checks passed; no external JoPACC or MEPS requests.");

sealed class FakeHttp:HttpMessageHandler
{
    public int Calls;public string? Uri;public string? Idem;
    public readonly Queue<string> ResponseJson=new();
    public readonly List<(string Method,string Uri,string? Idem,string? Body)> Requests=[];
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
    {
        Calls++;Uri=request.RequestUri?.ToString();Idem=request.Headers.TryGetValues("x-idempotency-key",out var v)?v.Single():null;
        Requests.Add((request.Method.Method,Uri!,Idem,request.Content is null?null:await request.Content.ReadAsStringAsync(ct)));
        return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(ResponseJson.Count>0?ResponseJson.Dequeue():"{}")};
    }
}
sealed class Env:IWebHostEnvironment
{
    public string EnvironmentName{get;set;}="Development";public string ApplicationName{get;set;}="SpeakUp";public string WebRootPath{get;set;}="";public string ContentRootPath{get;set;}="";
    public IFileProvider WebRootFileProvider{get;set;}=new NullFileProvider();public IFileProvider ContentRootFileProvider{get;set;}=new NullFileProvider();
}
