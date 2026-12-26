using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

public abstract class WorkspaceSubscriptionControllerBase : SiteController
{
    private WorkspaceSubscriptionStore PlansStore => HttpContext.RequestServices.GetRequiredService<WorkspaceSubscriptionStore>();
    private JoPaccWorkspaceGateway PlansGateway => HttpContext.RequestServices.GetRequiredService<JoPaccWorkspaceGateway>();
    private MepsGateway PlansMeps => HttpContext.RequestServices.GetRequiredService<MepsGateway>();
    private IWebHostEnvironment PlansEnvironment => HttpContext.RequestServices.GetRequiredService<IWebHostEnvironment>();
    protected IActionResult WorkspacePlans(string role,Guid? payment,bool welcome)
    {
        Response.Headers.CacheControl="private, no-store";
        var store=PlansStore;var ready=store.Ready();
        var selected=ready&&payment is Guid id?store.Payment(UserId,role,id):null;
        if(payment.HasValue&&selected is null)return NotFound();
        var membership=ready?store.Membership(UserId,role):new WorkspaceMembership(null);
        var jobs=0;var analyses=0;var sessions=0;var bookings=0;
        if(ready)
        {
            if(role==WorkspaceSubscriptionPolicy.Employer){jobs=store.PublishedJobsThisMonth(UserId);analyses=store.AnalysesThisMonth(UserId);}
            else (sessions,bookings)=store.ExpertUsage(UserId);
        }
        return View("~/Views/Shared/workspace-subscriptions.cshtml",new WorkspacePlansPage(role,ready,PlansGateway.Enabled,PlansEnvironment.IsDevelopment(),
            membership,ready?store.Payments(UserId,role):[],selected,welcome,jobs,analyses,sessions,bookings,
            ready?store.ActivePayment(UserId,role):null,PlansMeps.Enabled));
    }
    protected IActionResult WorkspaceHistory(string role)
    {
        Response.Headers.CacheControl="private, no-store";
        var store=PlansStore;var name=role==WorkspaceSubscriptionPolicy.Employer?"Employer":"Expert";
        var items=store.Ready()?store.Payments(UserId,role,all:true):[];
        return View("~/Views/Shared/payment-history.cshtml",new PaymentHistoryPage(name,
            items.Select(p=>new PaymentHistoryItem(p.Id,name+" Pro",p.CreatedAt,p.Amount,p.Currency,p.Status)).ToList())
            .WithOlderExample(PlansEnvironment.IsDevelopment(),name+" Pro",WorkspaceSubscriptionPolicy.Price(role)));
    }
    protected IActionResult CancelWorkspaceSubscription(string role,bool refundPromised)
    {
        if(!PlansStore.Ready())return Return(role,"Subscription setup is not installed yet.");
        try
        {
            var payment=PlansStore.ActivePayment(UserId,role);var outcome=PlansStore.Cancel(UserId,role,refundPromised);
            // The plans page shows this invoice being shredded, once.
            if(outcome==SubscriptionCancelOutcome.Refunded)TempData["RefundedPayment"]=payment?.Id.ToString();
            return Return(role,SubscriptionRefundPolicy.Message(outcome));
        }
        // 547: the Status constraint does not accept 'refunded' until the setup script is rerun.
        catch(SqlException ex) when(ex.Number==547){return Return(role,SubscriptionRefundPolicy.SetupRequired);}
    }
    protected IActionResult CreateWorkspaceCheckout(string role,string? product)
    {
        if(!PlansEnvironment.IsDevelopment()||!PlansStore.Ready())return Return(role,"Checkout is unavailable.");
        if(product!=WorkspaceSubscriptionPolicy.Product(role))return BadRequest();
        if(PlansStore.HasActivePaid(UserId,role))return Return(role,"Your paid Pro plan is already active. You can subscribe again after it expires.");
        Guid id;
        try{id=PlansStore.CreateOrReuse(UserId,role,PlansGateway.Enabled||PlansMeps.Enabled?"sandbox":"demo");}
        catch(MonthlyPlanActiveException){return Return(role,"Your paid Pro plan is already active. You can subscribe again after it expires.");}
        return RedirectToAction("Subscriptions",role==WorkspaceSubscriptionPolicy.Employer?"Employer":"Expert",new{payment=id});
    }
    protected async Task<IActionResult> SubmitWorkspacePayment(string role,Guid payment,string? testCard,string? testExpiry,string? testVerification)
    {
        var store=PlansStore;var gateway=PlansGateway;
        if(!PlansEnvironment.IsDevelopment()||!store.Ready())return Forbid();
        var order=store.Payment(UserId,role,payment);if(order is null)return NotFound();
        if(store.HasActivePaid(UserId,role))return Return(role,"Your paid Pro plan is already active. No new payment was started.",payment);
        if(order.Status!="created")return Return(role,"This attempt was already submitted.",payment);
        if(order.Product!=WorkspaceSubscriptionPolicy.Product(role)||order.Amount!=WorkspaceSubscriptionPolicy.Price(role)||order.Currency!=WorkspaceSubscriptionPolicy.Currency)
            return Return(role,"The price changed. Open a new checkout.",payment);
        if(!gateway.Enabled&&order.Mode=="sandbox"&&SeekerSubscriptionPolicy.ValidDemoCard(testCard,testExpiry,testVerification)&&store.UseLocalDemo(UserId,role,payment))
            order=order with{Mode="demo"};
        if(order.Mode=="demo"&&gateway.Enabled)
            return Return(role,"This older checkout cannot be used. Open a new one from the plans page.",payment);
        if(!SeekerSubscriptionPolicy.ValidDemoCard(testCard,testExpiry,testVerification))
            return Return(role,"Complete the card details before paying.",payment);
        if(order.Mode=="demo")
        {
            return Return(role,store.Complete(UserId,role,payment,"demo",null,testCard,testExpiry,testVerification)
                ?"Payment successful. Pro activated.":"This attempt cannot be completed.",payment);
        }
        if(order.Mode!="sandbox"||!gateway.Enabled)return Return(role,"JoPACC is not available.",payment);
        if(!store.Transition(UserId,role,payment,"sandbox","created","initiating"))return Return(role,"Payment could not start. Check your current plan or pending payment.",payment);
        try
        {
            using var result=await gateway.Start(order,HttpContext.RequestAborted);
            var verified=JoPaccSubscriptionGateway.ValidateInstruction(result.RootElement,order.GatewayPayment);
            if(verified is {} ids)
            {
                store.Transition(UserId,role,payment,"sandbox","initiating","awaiting_confirmation",ids.Message,ids.Instruction);
                return Return(role,"Request accepted. Confirm to finish the payment.",payment);
            }
            store.Transition(UserId,role,payment,"sandbox","initiating","uncertain",JoPaccSubscriptionGateway.Text(result.RootElement,"messageId"));
            return Return(role,"The response could not be verified. No plan was activated.",payment);
        }
        catch(HttpRequestException error) when(JoPaccSubscriptionGateway.NeverSent(error))
        {
            store.Transition(UserId,role,payment,"sandbox","initiating","created");
            return Return(role,JoPaccSubscriptionGateway.UnreachableMessage,payment);
        }
        catch(Exception error) when(error is HttpRequestException or System.Text.Json.JsonException or OperationCanceledException)
        {
            store.Transition(UserId,role,payment,"sandbox","initiating","uncertain");
            return Return(role,"Payment outcome uncertain. Do not submit another payment until reconciled.",payment);
        }
    }
    protected async Task<IActionResult> ConfirmWorkspacePayment(string role,Guid payment)
    {
        var store=PlansStore;var gateway=PlansGateway;
        if(!gateway.Enabled||!store.Ready())return Forbid();
        var order=store.Payment(UserId,role,payment);if(order is null)return NotFound();
        if(store.HasActivePaid(UserId,role))return Return(role,"Your paid Pro plan is already active. No new confirmation was sent.",payment);
        if(order.Mode!="sandbox"||order.IsMeps||order.Status!="awaiting_confirmation"||order.Product!=WorkspaceSubscriptionPolicy.Product(role)||
            order.Amount!=WorkspaceSubscriptionPolicy.Price(role)||order.Currency!=WorkspaceSubscriptionPolicy.Currency||
            string.IsNullOrWhiteSpace(order.MessageId)||string.IsNullOrWhiteSpace(order.InstructionId))return Return(role,"This attempt cannot be confirmed.",payment);
        if(!store.Transition(UserId,role,payment,"sandbox","awaiting_confirmation","confirming"))return Return(role,"Confirmation cannot start. Check your current plan or pending payment.",payment);
        try
        {
            using var status=await gateway.Status(order,HttpContext.RequestAborted);
            if(JoPaccSubscriptionGateway.ValidateInstruction(status.RootElement,order.GatewayPayment) is null)
            {store.Transition(UserId,role,payment,"sandbox","confirming","uncertain");return Return(role,"Payment details do not match. Nothing was activated.",payment);}
            using var response=await gateway.Confirm(order,HttpContext.RequestAborted);
            if(JoPaccSubscriptionGateway.ValidateConfirmation(response.RootElement,order.GatewayPayment) is {} reference)
                return Return(role,store.Complete(UserId,role,payment,"sandbox",reference)?"Payment successful. Pro activated.":"JoPACC responded, but the entitlement could not be saved. This attempt needs review; do not start another payment.",payment);
            store.Transition(UserId,role,payment,"sandbox","confirming","uncertain");
            return Return(role,"Confirmation not verified. No plan was activated.",payment);
        }
        catch(HttpRequestException error) when(JoPaccSubscriptionGateway.NeverSent(error))
        {
            store.Transition(UserId,role,payment,"sandbox","confirming","awaiting_confirmation");
            return Return(role,JoPaccSubscriptionGateway.UnreachableMessage,payment);
        }
        catch(Exception error) when(error is HttpRequestException or System.Text.Json.JsonException or OperationCanceledException)
        {store.Transition(UserId,role,payment,"sandbox","confirming","uncertain");return Return(role,"Confirmation outcome uncertain. Do not retry blindly.",payment);}
    }
    protected async Task<IActionResult> StartWorkspaceMeps(string role,Guid payment,string? payerName)
    {
        var store=PlansStore;var meps=PlansMeps;
        if(!meps.Enabled||!store.Ready())return Forbid();
        var order=store.Payment(UserId,role,payment);if(order is null)return NotFound();
        if(store.HasActivePaid(UserId,role))return Return(role,"Your paid Pro plan is already active. No new payment was started.",payment);
        var from=order.Status;
        if(order.Mode!="sandbox"||!(from=="created"||from=="awaiting_confirmation"&&order.IsMeps))return Return(role,"This attempt was already submitted.",payment);
        if(order.Product!=WorkspaceSubscriptionPolicy.Product(role)||order.Amount!=WorkspaceSubscriptionPolicy.Price(role)||order.Currency!=WorkspaceSubscriptionPolicy.Currency)
            return Return(role,"The price changed. Open a new checkout.",payment);
        if(!store.Transition(UserId,role,payment,"sandbox",from,"initiating"))return Return(role,"Payment could not start. Check your current plan or pending payment.",payment);
        var controller=role==WorkspaceSubscriptionPolicy.Employer?"Employer":"Expert";
        var payer=new MepsPayer(MepsPayer.CleanName(payerName,User.Identity?.Name),User.FindFirstValue(ClaimTypes.Email)??"");
        TempData["MepsPayer"]=payer.Name;
        try
        {
            // Never open a second page for an order that was already paid.
            if(from=="awaiting_confirmation"&&await meps.CheckOrder(payment,order.Amount,HttpContext.RequestAborted)!=MepsOrderState.NotPaid)
            {
                store.Transition(UserId,role,payment,"sandbox","initiating",from);
                return RedirectToAction("MepsReturn",controller,new{payment});
            }
            var page=await meps.CreatePage(payment,order.Amount,"SpeakUp "+role+" Pro",
                Url.Action("MepsBack",controller,new{payment},Request.Scheme)!,payer,HttpContext.RequestAborted);
            if(page is null)
            {
                store.Transition(UserId,role,payment,"sandbox","initiating",from);
                return Return(role,"MEPS did not open a payment page. No payment was made.",payment);
            }
            store.Transition(UserId,role,payment,"sandbox","initiating","awaiting_confirmation",MepsGateway.OrderId(payment),page.Reference);
            return Redirect(page.Url);
        }
        // No card can be entered before the hosted page opens, so a failure here is safe to retry.
        catch(Exception error) when(error is HttpRequestException or System.Text.Json.JsonException or OperationCanceledException)
        {
            store.Transition(UserId,role,payment,"sandbox","initiating",from);
            return Return(role,"MEPS could not be reached. No payment was made. Please try again.",payment);
        }
    }
    protected async Task<IActionResult> ReturnFromWorkspaceMeps(string role,Guid payment)
    {
        var store=PlansStore;var meps=PlansMeps;
        if(!meps.Enabled||!store.Ready())return Forbid();
        var order=store.Payment(UserId,role,payment);if(order is null)return NotFound();
        if(!order.IsMeps||order.Status!="awaiting_confirmation")return Return(role,"This attempt cannot be confirmed.",payment);
        if(!store.Transition(UserId,role,payment,"sandbox","awaiting_confirmation","confirming"))return Return(role,"Confirmation cannot start. Check your current plan or pending payment.",payment);
        try
        {
            var state=await meps.CheckOrder(payment,order.Amount,HttpContext.RequestAborted);
            if(state==MepsOrderState.Paid)
            {
                var done=store.Complete(UserId,role,payment,"sandbox",MepsGateway.OrderId(payment));
                if(done)TempData["MepsPaid"]=payment.ToString();
                return Return(role,done?"Payment successful. Pro activated.":"MEPS confirmed the payment, but the entitlement could not be saved. This attempt needs review; do not start another payment.",payment);
            }
            if(state==MepsOrderState.NotPaid)
            {
                store.Transition(UserId,role,payment,"sandbox","confirming","awaiting_confirmation");
                return Return(role,"MEPS has no completed payment for this order yet. Nothing was activated.",payment);
            }
            store.Transition(UserId,role,payment,"sandbox","confirming","uncertain");
            return Return(role,"Payment details do not match. Nothing was activated.",payment);
        }
        catch(Exception error) when(error is HttpRequestException or System.Text.Json.JsonException or OperationCanceledException)
        {
            store.Transition(UserId,role,payment,"sandbox","confirming","awaiting_confirmation");
            return Return(role,"MEPS could not be reached to verify the payment. Check it again shortly.",payment);
        }
    }
    private IActionResult Return(string role,string message,Guid? payment=null)
    {TempData["SubscriptionMessage"]=message;return RedirectToAction("Subscriptions",role==WorkspaceSubscriptionPolicy.Employer?"Employer":"Expert",new{payment});}
}
