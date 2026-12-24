using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

public partial class JobSeekerController
{
    [HttpGet,Authorize(Roles="job_seeker")]
    public IActionResult Subscriptions(Guid? payment,bool trialCheckout,bool welcome,[FromServices] SeekerSubscriptionStore store,[FromServices] JoPaccSubscriptionGateway gateway,[FromServices] IWebHostEnvironment env)
    {
        Response.Headers.CacheControl="private, no-store";
        ViewData["PlansWelcome"]=welcome;
        var ready=store.Ready();
        var selected=ready && payment is Guid id ?store.Payment(UserId,id):null;
        if(payment.HasValue && selected is null)return NotFound();
        return PageView("subscriptions",new SeekerSubscriptionPage(ready, gateway.Enabled,env.IsDevelopment(),ready?store.Membership(UserId):new(null,null),
            ready?store.Payments(UserId):[],selected,trialCheckout));
    }
    [HttpPost,Authorize(Roles="job_seeker")]
    public IActionResult StartSubscriptionTrial(string? testCard,string? testExpiry,string? testVerification,
        [FromServices] SeekerSubscriptionStore store,[FromServices] JoPaccSubscriptionGateway gateway,[FromServices] IWebHostEnvironment env)
    {
        // The trial is a Development-only local simulation. CliQ PIS does not verify cards.
        if(!SeekerSubscriptionPolicy.DemoTrialAllowed(env.IsDevelopment(),gateway.Enabled))return Forbid();
        if(!store.Ready())return SubscriptionReturn("Subscription setup is not installed yet.");
        if(!SeekerSubscriptionPolicy.ValidDemoCard(testCard,testExpiry,testVerification))
        {
            TempData["SubscriptionMessage"]="Complete the fictional card preview to start the local trial.";
            return RedirectToAction(nameof(Subscriptions),new{trialCheckout=true});
        }
        if(!store.StartDemoTrial(UserId,testCard,testExpiry,testVerification))return SubscriptionReturn("The trial has already been used or Pro is active.");
        TempData["TrialActivated"]=true;
        return RedirectToAction(nameof(Subscriptions),new{trialCheckout=true});
    }
    [HttpPost,Authorize(Roles="job_seeker")]
    public IActionResult CreateSubscriptionCheckout(string? product,[FromServices] SeekerSubscriptionStore store,[FromServices] JoPaccSubscriptionGateway gateway,[FromServices] IWebHostEnvironment env)
    {
        if(!store.Ready()||!env.IsDevelopment())return SubscriptionReturn("Test checkout is not available.");
        // Mode, product and amount are chosen by the server, never by the browser.
        product ??= SeekerSubscriptionPolicy.MonthlyProduct;
        if(!SeekerSubscriptionPolicy.ValidProduct(product))return BadRequest();
        if(product==SeekerSubscriptionPolicy.MonthlyProduct&&store.HasActivePaid(UserId))return SubscriptionReturn("Your paid Pro plan is already active. You can subscribe again after it expires.");
        Guid id;
        try{id=store.CreateOrReuse(UserId,gateway.Enabled?"sandbox":"demo",product);}
        catch(MonthlyPlanActiveException){return SubscriptionReturn("Your paid Pro plan is already active. You can subscribe again after it expires.");}
        return RedirectToAction(nameof(Subscriptions),new{payment=id});
    }
    [HttpPost,Authorize(Roles="job_seeker")]
    public async Task<IActionResult> SubmitSubscriptionPayment(Guid payment,string? testCard,string? testExpiry,string? testVerification,[FromServices] SeekerSubscriptionStore store,[FromServices] JoPaccSubscriptionGateway gateway,[FromServices] IWebHostEnvironment env)
    {
        if(!env.IsDevelopment()||!store.Ready())return Forbid();
        var order=store.Payment(UserId,payment);
        if(order is null)return NotFound();
        if(!order.IsSingleInterview&&store.HasActivePaid(UserId))return SubscriptionReturn("Your paid Pro plan is already active. No new payment was started.",payment);
        if(order.Status!="created")return SubscriptionReturn("This attempt has already been submitted.",payment);
        if(!SeekerSubscriptionPolicy.ValidProduct(order.Product)||order.Amount!=SeekerSubscriptionPolicy.Price(order.Product)||order.Currency!=SeekerSubscriptionPolicy.Currency)
            return SubscriptionReturn("The price has changed. Return to plans to open a new test checkout.",payment);
        if(order.Mode=="demo")
        {
            if(gateway.Enabled)return SubscriptionReturn("This older local demo checkout cannot be used while JoPACC Sandbox is enabled. Open a new checkout from plans.",payment);
            if(!SeekerSubscriptionPolicy.ValidDemoCard(testCard,testExpiry,testVerification))
                return SubscriptionReturn("Complete the test card details before paying.",payment);
            return SubscriptionReturn(store.CompleteTestPayment(UserId,payment,"demo",null,testCard,testExpiry,testVerification)?"Demo payment confirmed. No money was transferred.":"This attempt cannot be completed. Check your current plan or pending sandbox payment.",payment);
        }
        if(!gateway.Enabled)return SubscriptionReturn("JoPACC sandbox is disabled.",payment);
        if(!SeekerSubscriptionPolicy.ValidDemoCard(testCard,testExpiry,testVerification))
            return SubscriptionReturn("Complete the fictional card preview before starting the CliQ sandbox request. The card values stay in your browser.",payment);
        if(!store.Transition(UserId,payment,"sandbox","created","initiating"))return SubscriptionReturn("Payment could not start. Check your current plan or pending sandbox payment.",payment);
        try
        {
            using var result=await gateway.Start(order,HttpContext.RequestAborted);
            var root=result.RootElement;
            var reference=JoPaccSubscriptionGateway.ValidateInstruction(root,order);
            if(reference is {} verified)
            {
                store.Transition(UserId,payment,"sandbox","initiating","awaiting_confirmation",verified.Message,verified.Instruction);
                return SubscriptionReturn("Sandbox initiation accepted. Confirm separately to finish the test.",payment);
            }
            store.Transition(UserId,payment,"sandbox","initiating","uncertain",JoPaccSubscriptionGateway.Text(root,"messageId"));
            return SubscriptionReturn("The sandbox response could not be verified. No subscription was activated.",payment);
        }
        catch(Exception ex) when(ex is HttpRequestException or System.Text.Json.JsonException or OperationCanceledException)
        {
            store.Transition(UserId,payment,"sandbox","initiating","uncertain");
            return SubscriptionReturn("Sandbox outcome uncertain. Do not submit another payment until reconciled.",payment);
        }
    }
    [HttpPost,Authorize(Roles="job_seeker")]
    public async Task<IActionResult> ConfirmSubscriptionPayment(Guid payment,[FromServices] SeekerSubscriptionStore store,[FromServices] JoPaccSubscriptionGateway gateway)
    {
        if(!gateway.Enabled||!store.Ready())return Forbid();
        var order=store.Payment(UserId,payment);
        if(order is null)return NotFound();
        if(!order.IsSingleInterview&&store.HasActivePaid(UserId))return SubscriptionReturn("Your paid Pro plan is already active. No new confirmation was sent.",payment);
        if(order.Mode!="sandbox"||order.Status!="awaiting_confirmation"||!SeekerSubscriptionPolicy.ValidProduct(order.Product)||
            order.Amount!=SeekerSubscriptionPolicy.Price(order.Product)||order.Currency!=SeekerSubscriptionPolicy.Currency||
            string.IsNullOrWhiteSpace(order.MessageId)||string.IsNullOrWhiteSpace(order.InstructionId))
            return SubscriptionReturn("This attempt cannot be confirmed.",payment);
        if(!store.Transition(UserId,payment,"sandbox","awaiting_confirmation","confirming"))return SubscriptionReturn("Confirmation cannot start. Check your current plan or pending sandbox payment.",payment);
        try
        {
            using var status=await gateway.Status(order,HttpContext.RequestAborted);
            if(JoPaccSubscriptionGateway.ValidateInstruction(status.RootElement,order) is null)
            {
                store.Transition(UserId,payment,"sandbox","confirming","uncertain");
                return SubscriptionReturn("Payment details do not match. Nothing was activated.",payment);
            }
            using var result=await gateway.Confirm(order,HttpContext.RequestAborted);
            var root=result.RootElement;
            if(JoPaccSubscriptionGateway.ValidateConfirmation(root,order) is {} reference)
            {
                var done=store.CompleteTestPayment(UserId,payment,"sandbox",reference);
                return SubscriptionReturn(done?(order.IsSingleInterview?"Sandbox confirmation received. One test interview credit added; no actual funds were collected.":"Sandbox confirmation received. Test Pro activated; no actual funds were collected."):"JoPACC responded, but the entitlement could not be saved. This attempt needs review; do not start another payment.",payment);
            }
            store.Transition(UserId,payment,"sandbox","confirming","uncertain");
            return SubscriptionReturn("Sandbox confirmation not verified. No subscription was activated.",payment);
        }
        catch(Exception ex) when(ex is HttpRequestException or System.Text.Json.JsonException or OperationCanceledException)
        {
            store.Transition(UserId,payment,"sandbox","confirming","uncertain");
            return SubscriptionReturn("Confirmation outcome uncertain. Do not retry blindly.",payment);
        }
    }
    // Usage is measured after a successful committed result. A missing billing migration or
    // billing outage never changes the existing interview/CV/research behavior.
    private void RecordSubscriptionUsage(SeekerAiFeature feature,string operationId)
    {
        try
        {
            var usage=HttpContext.RequestServices.GetRequiredService<SeekerSubscriptionStore>();
            if(usage.Ready())usage.RecordSuccess(UserId,feature,operationId);
        }
        catch(Microsoft.Data.SqlClient.SqlException ex)
        {
            HttpContext.RequestServices.GetRequiredService<ILogger<JobSeekerController>>()
                .LogWarning("Unable to record subscription usage ({Feature}, SQL {Error}).",feature,ex.Number);
        }
    }

    private IActionResult SubscriptionReturn(string message,Guid? payment=null)
    {
        TempData["SubscriptionMessage"]=message;
        return RedirectToAction(nameof(Subscriptions),new{payment});
    }
}
