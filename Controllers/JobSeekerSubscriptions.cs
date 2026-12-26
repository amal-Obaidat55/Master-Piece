using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

public partial class JobSeekerController
{
    [HttpGet,Authorize(Roles="job_seeker")]
    public IActionResult Subscriptions(Guid? payment,bool trialCheckout,bool welcome,[FromServices] SeekerSubscriptionStore store,[FromServices] JoPaccSubscriptionGateway gateway,[FromServices] IWebHostEnvironment env,[FromServices] MepsGateway meps)
    {
        Response.Headers.CacheControl="private, no-store";
        ViewData["PlansWelcome"]=welcome;
        var ready=store.Ready();
        var selected=ready && payment is Guid id ?store.Payment(UserId,id):null;
        if(payment.HasValue && selected is null)return NotFound();
        return PageView("subscriptions",new SeekerSubscriptionPage(ready, gateway.Enabled,env.IsDevelopment(),ready?store.Membership(UserId):new(null,null),
            ready?store.Payments(UserId):[],selected,trialCheckout,ready?store.ActivePayment(UserId):null,meps.Enabled));
    }
    [HttpGet,Authorize(Roles="job_seeker")]
    public IActionResult PaymentHistory([FromServices] SeekerSubscriptionStore store,[FromServices] IWebHostEnvironment env)
    {
        Response.Headers.CacheControl="private, no-store";
        var items=store.Ready()?store.Payments(UserId,all:true):[];
        return View("~/Views/Shared/payment-history.cshtml",new PaymentHistoryPage("JobSeeker",
            items.Select(p=>new PaymentHistoryItem(p.Id,p.ProductName,p.CreatedAt,p.Amount,p.Currency,p.Status)).ToList())
            .WithOlderExample(env.IsDevelopment(),"SpeakUp Pro",SeekerSubscriptionPolicy.MonthlyPrice));
    }
    [HttpPost,Authorize(Roles="job_seeker")]
    public IActionResult CancelSubscription(bool refundPromised,[FromServices] SeekerSubscriptionStore store)
    {
        if(!store.Ready())return SubscriptionReturn("Subscription setup is not installed yet.");
        try
        {
            var payment=store.ActivePayment(UserId);var outcome=store.Cancel(UserId,refundPromised);
            // The plans page shows this invoice being shredded, once.
            if(outcome==SubscriptionCancelOutcome.Refunded)TempData["RefundedPayment"]=payment?.Id.ToString();
            return SubscriptionReturn(SubscriptionRefundPolicy.Message(outcome));
        }
        // 547: the Status constraint does not accept 'refunded' until the setup script is rerun.
        catch(Microsoft.Data.SqlClient.SqlException ex) when(ex.Number==547){return SubscriptionReturn(SubscriptionRefundPolicy.SetupRequired);}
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
            TempData["SubscriptionMessage"]="Complete the card details to start the trial.";
            return RedirectToAction(nameof(Subscriptions),new{trialCheckout=true});
        }
        if(!store.StartDemoTrial(UserId,testCard,testExpiry,testVerification))return SubscriptionReturn("The trial has already been used or Pro is active.");
        TempData["TrialActivated"]=true;
        return RedirectToAction(nameof(Subscriptions),new{trialCheckout=true});
    }
    [HttpPost,Authorize(Roles="job_seeker")]
    public IActionResult CreateSubscriptionCheckout(string? product,[FromServices] SeekerSubscriptionStore store,[FromServices] JoPaccSubscriptionGateway gateway,[FromServices] IWebHostEnvironment env,[FromServices] MepsGateway meps)
    {
        if(!store.Ready()||!env.IsDevelopment())return SubscriptionReturn("Checkout is not available.");
        // Mode, product and amount are chosen by the server, never by the browser.
        product ??= SeekerSubscriptionPolicy.MonthlyProduct;
        if(!SeekerSubscriptionPolicy.ValidProduct(product))return BadRequest();
        if(product==SeekerSubscriptionPolicy.MonthlyProduct&&store.HasActivePaid(UserId))return SubscriptionReturn("Your paid Pro plan is already active. You can subscribe again after it expires.");
        Guid id;
        try{id=store.CreateOrReuse(UserId,gateway.Enabled||meps.Enabled?"sandbox":"demo",product);}
        catch(MonthlyPlanActiveException){return SubscriptionReturn("Your paid Pro plan is already active. You can subscribe again after it expires.");}
        return RedirectToAction(nameof(Subscriptions),new{payment=id});
    }
    [HttpPost,Authorize(Roles="job_seeker")]
    public async Task<IActionResult> SubmitSubscriptionPayment(Guid payment,string? testCard,string? testExpiry,string? testVerification,[FromServices] SeekerSubscriptionStore store,[FromServices] JoPaccSubscriptionGateway gateway,[FromServices] IWebHostEnvironment env,[FromServices] MepsGateway meps)
    {
        if(!env.IsDevelopment()||!store.Ready())return Forbid();
        var order=store.Payment(UserId,payment);
        if(order is null)return NotFound();
        if(!order.IsSingleInterview&&store.HasActivePaid(UserId))return SubscriptionReturn("Your paid Pro plan is already active. No new payment was started.",payment);
        if(order.Status!="created")return SubscriptionReturn("This attempt has already been submitted.",payment);
        if(!SeekerSubscriptionPolicy.ValidProduct(order.Product)||order.Amount!=SeekerSubscriptionPolicy.Price(order.Product)||order.Currency!=SeekerSubscriptionPolicy.Currency)
            return SubscriptionReturn("The price has changed. Return to plans to open a new checkout.",payment);
        if(!gateway.Enabled&&order.Mode=="sandbox"&&SeekerSubscriptionPolicy.ValidDemoCard(testCard,testExpiry,testVerification)&&store.UseLocalDemo(UserId,payment))
            order=order with{Mode="demo"};
        if(order.Mode=="demo")
        {
            if(gateway.Enabled)return SubscriptionReturn("This older checkout cannot be used. Open a new one from plans.",payment);
            if(!SeekerSubscriptionPolicy.ValidDemoCard(testCard,testExpiry,testVerification))
                return SubscriptionReturn("Complete the card details before paying.",payment);
            return SubscriptionReturn(store.CompleteTestPayment(UserId,payment,"demo",null,testCard,testExpiry,testVerification)?"Payment confirmed.":"This attempt cannot be completed. Check your current plan or pending payment.",payment);
        }
        if(!gateway.Enabled)return SubscriptionReturn("JoPACC is not available.",payment);
        if(!SeekerSubscriptionPolicy.ValidDemoCard(testCard,testExpiry,testVerification))
            return SubscriptionReturn("Complete the card details before starting the CliQ request.",payment);
        if(!store.Transition(UserId,payment,"sandbox","created","initiating"))return SubscriptionReturn("Payment could not start. Check your current plan or pending payment.",payment);
        try
        {
            using var result=await gateway.Start(order,HttpContext.RequestAborted);
            var root=result.RootElement;
            var reference=JoPaccSubscriptionGateway.ValidateInstruction(root,order);
            if(reference is {} verified)
            {
                store.Transition(UserId,payment,"sandbox","initiating","awaiting_confirmation",verified.Message,verified.Instruction);
                return SubscriptionReturn("Request accepted. Confirm to finish the payment.",payment);
            }
            store.Transition(UserId,payment,"sandbox","initiating","uncertain",JoPaccSubscriptionGateway.Text(root,"messageId"));
            return SubscriptionReturn("The response could not be verified. No subscription was activated.",payment);
        }
        catch(HttpRequestException ex) when(JoPaccSubscriptionGateway.NeverSent(ex))
        {
            store.Transition(UserId,payment,"sandbox","initiating","created");
            return SubscriptionReturn(JoPaccSubscriptionGateway.UnreachableMessage,payment);
        }
        catch(Exception ex) when(ex is HttpRequestException or System.Text.Json.JsonException or OperationCanceledException)
        {
            store.Transition(UserId,payment,"sandbox","initiating","uncertain");
            return SubscriptionReturn("Payment outcome uncertain. Do not submit another payment until reconciled.",payment);
        }
    }
    [HttpPost,Authorize(Roles="job_seeker")]
    public async Task<IActionResult> ConfirmSubscriptionPayment(Guid payment,[FromServices] SeekerSubscriptionStore store,[FromServices] JoPaccSubscriptionGateway gateway)
    {
        if(!gateway.Enabled||!store.Ready())return Forbid();
        var order=store.Payment(UserId,payment);
        if(order is null)return NotFound();
        if(!order.IsSingleInterview&&store.HasActivePaid(UserId))return SubscriptionReturn("Your paid Pro plan is already active. No new confirmation was sent.",payment);
        if(order.Mode!="sandbox"||order.IsMeps||order.Status!="awaiting_confirmation"||!SeekerSubscriptionPolicy.ValidProduct(order.Product)||
            order.Amount!=SeekerSubscriptionPolicy.Price(order.Product)||order.Currency!=SeekerSubscriptionPolicy.Currency||
            string.IsNullOrWhiteSpace(order.MessageId)||string.IsNullOrWhiteSpace(order.InstructionId))
            return SubscriptionReturn("This attempt cannot be confirmed.",payment);
        if(!store.Transition(UserId,payment,"sandbox","awaiting_confirmation","confirming"))return SubscriptionReturn("Confirmation cannot start. Check your current plan or pending payment.",payment);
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
                return SubscriptionReturn(done?(order.IsSingleInterview?"Payment successful. One interview credit added.":"Payment successful. Pro activated."):"JoPACC responded, but the entitlement could not be saved. This attempt needs review; do not start another payment.",payment);
            }
            store.Transition(UserId,payment,"sandbox","confirming","uncertain");
            return SubscriptionReturn("Confirmation not verified. No subscription was activated.",payment);
        }
        catch(HttpRequestException ex) when(JoPaccSubscriptionGateway.NeverSent(ex))
        {
            store.Transition(UserId,payment,"sandbox","confirming","awaiting_confirmation");
            return SubscriptionReturn(JoPaccSubscriptionGateway.UnreachableMessage,payment);
        }
        catch(Exception ex) when(ex is HttpRequestException or System.Text.Json.JsonException or OperationCanceledException)
        {
            store.Transition(UserId,payment,"sandbox","confirming","uncertain");
            return SubscriptionReturn("Confirmation outcome uncertain. Do not retry blindly.",payment);
        }
    }
    // Also used to reopen MEPS after the payer left the hosted page without paying.
    [HttpPost,Authorize(Roles="job_seeker")]
    public async Task<IActionResult> StartMepsPayment(Guid payment,string? payerName,[FromServices] SeekerSubscriptionStore store,[FromServices] MepsGateway meps)
    {
        if(!meps.Enabled||!store.Ready())return Forbid();
        var order=store.Payment(UserId,payment);
        if(order is null)return NotFound();
        if(!order.IsSingleInterview&&store.HasActivePaid(UserId))return SubscriptionReturn("Your paid Pro plan is already active. No new payment was started.",payment);
        var from=order.Status;
        if(order.Mode!="sandbox"||!(from=="created"||from=="awaiting_confirmation"&&order.IsMeps))return SubscriptionReturn("This attempt has already been submitted.",payment);
        if(!SeekerSubscriptionPolicy.ValidProduct(order.Product)||order.Amount!=SeekerSubscriptionPolicy.Price(order.Product)||order.Currency!=SeekerSubscriptionPolicy.Currency)
            return SubscriptionReturn("The price has changed. Return to plans to open a new checkout.",payment);
        if(!store.Transition(UserId,payment,"sandbox",from,"initiating"))return SubscriptionReturn("Payment could not start. Check your current plan or pending payment.",payment);
        var payer=new MepsPayer(MepsPayer.CleanName(payerName,User.Identity?.Name),User.FindFirstValue(ClaimTypes.Email)??"");
        TempData["MepsPayer"]=payer.Name;
        try
        {
            // Never open a second page for an order that was already paid.
            if(from=="awaiting_confirmation"&&await meps.CheckOrder(payment,order.Amount,HttpContext.RequestAborted)!=MepsOrderState.NotPaid)
            {
                store.Transition(UserId,payment,"sandbox","initiating",from);
                return RedirectToAction(nameof(MepsReturn),new{payment});
            }
            var page=await meps.CreatePage(payment,order.Amount,"SpeakUp "+order.ProductName,
                Url.Action(nameof(MepsBack),"JobSeeker",new{payment},Request.Scheme)!,payer,HttpContext.RequestAborted);
            if(page is null)
            {
                store.Transition(UserId,payment,"sandbox","initiating",from);
                return SubscriptionReturn("MEPS did not open a payment page. No payment was made.",payment);
            }
            store.Transition(UserId,payment,"sandbox","initiating","awaiting_confirmation",MepsGateway.OrderId(payment),page.Reference);
            return Redirect(page.Url);
        }
        // No card can be entered before the hosted page opens, so a failure here is safe to retry.
        catch(Exception ex) when(ex is HttpRequestException or System.Text.Json.JsonException or OperationCanceledException)
        {
            store.Transition(UserId,payment,"sandbox","initiating",from);
            return SubscriptionReturn("MEPS could not be reached. No payment was made. Please try again.",payment);
        }
    }
    // MEPS posts the payer back from its own site, so the sign-in cookie and antiforgery token are not sent.
    // Nothing is read from that post; it only redirects to the signed-in check below.
    [HttpPost,AllowAnonymous,IgnoreAntiforgeryToken]
    public IActionResult MepsBack(Guid payment) => RedirectToAction(nameof(MepsReturn),new{payment});
    [HttpGet,Authorize(Roles="job_seeker")]
    public async Task<IActionResult> MepsReturn(Guid payment,[FromServices] SeekerSubscriptionStore store,[FromServices] MepsGateway meps)
    {
        if(!meps.Enabled||!store.Ready())return Forbid();
        var order=store.Payment(UserId,payment);
        if(order is null)return NotFound();
        if(!order.IsMeps||order.Status!="awaiting_confirmation")return SubscriptionReturn("This attempt cannot be confirmed.",payment);
        if(!store.Transition(UserId,payment,"sandbox","awaiting_confirmation","confirming"))return SubscriptionReturn("Confirmation cannot start. Check your current plan or pending payment.",payment);
        try
        {
            var state=await meps.CheckOrder(payment,order.Amount,HttpContext.RequestAborted);
            if(state==MepsOrderState.Paid)
            {
                var done=store.CompleteTestPayment(UserId,payment,"sandbox",MepsGateway.OrderId(payment));
                if(done)TempData["MepsPaid"]=payment.ToString();
                return SubscriptionReturn(done?(order.IsSingleInterview?"Payment successful. One interview credit added.":"Payment successful. Pro activated."):"MEPS confirmed the payment, but the entitlement could not be saved. This attempt needs review; do not start another payment.",payment);
            }
            if(state==MepsOrderState.NotPaid)
            {
                store.Transition(UserId,payment,"sandbox","confirming","awaiting_confirmation");
                return SubscriptionReturn("MEPS has no completed payment for this order yet. Nothing was activated.",payment);
            }
            store.Transition(UserId,payment,"sandbox","confirming","uncertain");
            return SubscriptionReturn("Payment details do not match. Nothing was activated.",payment);
        }
        // Reading an order changes nothing at the gateway, so it can be checked again.
        catch(Exception ex) when(ex is HttpRequestException or System.Text.Json.JsonException or OperationCanceledException)
        {
            store.Transition(UserId,payment,"sandbox","confirming","awaiting_confirmation");
            return SubscriptionReturn("MEPS could not be reached to verify the payment. Check it again shortly.",payment);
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
