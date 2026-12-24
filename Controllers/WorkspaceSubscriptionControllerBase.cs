using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

public abstract class WorkspaceSubscriptionControllerBase : SiteController
{
    private WorkspaceSubscriptionStore PlansStore => HttpContext.RequestServices.GetRequiredService<WorkspaceSubscriptionStore>();
    private JoPaccWorkspaceGateway PlansGateway => HttpContext.RequestServices.GetRequiredService<JoPaccWorkspaceGateway>();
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
            membership,ready?store.Payments(UserId,role):[],selected,welcome,jobs,analyses,sessions,bookings));
    }
    protected IActionResult CreateWorkspaceCheckout(string role,string? product)
    {
        if(!PlansEnvironment.IsDevelopment()||!PlansStore.Ready())return Return(role,"Test checkout is unavailable.");
        if(product!=WorkspaceSubscriptionPolicy.Product(role))return BadRequest();
        if(PlansStore.HasActivePaid(UserId,role))return Return(role,"Your paid Pro plan is already active. You can subscribe again after it expires.");
        Guid id;
        try{id=PlansStore.CreateOrReuse(UserId,role,PlansGateway.Enabled?"sandbox":"demo");}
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
        if(order.Mode=="demo"&&gateway.Enabled)
            return Return(role,"This older local demo checkout cannot be sent to JoPACC. Open a new CliQ sandbox checkout from the plans page.",payment);
        if(!SeekerSubscriptionPolicy.ValidDemoCard(testCard,testExpiry,testVerification))
            return Return(role,"Use the fictional card preview; no real card details are accepted.",payment);
        if(order.Mode=="demo")
        {
            return Return(role,store.Complete(UserId,role,payment,"demo",null,testCard,testExpiry,testVerification)
                ?"Local Pro simulation activated. No money was transferred.":"This attempt cannot be completed.",payment);
        }
        if(order.Mode!="sandbox"||!gateway.Enabled)return Return(role,"JoPACC workspace sandbox is disabled.",payment);
        if(!store.Transition(UserId,role,payment,"sandbox","created","initiating"))return Return(role,"Payment could not start. Check your current plan or pending sandbox payment.",payment);
        try
        {
            using var result=await gateway.Start(order,HttpContext.RequestAborted);
            var verified=JoPaccSubscriptionGateway.ValidateInstruction(result.RootElement,order.GatewayPayment);
            if(verified is {} ids)
            {
                store.Transition(UserId,role,payment,"sandbox","initiating","awaiting_confirmation",ids.Message,ids.Instruction);
                return Return(role,"Sandbox initiation accepted. Confirm separately to finish the test.",payment);
            }
            store.Transition(UserId,role,payment,"sandbox","initiating","uncertain",JoPaccSubscriptionGateway.Text(result.RootElement,"messageId"));
            return Return(role,"Sandbox response could not be verified. No plan was activated.",payment);
        }
        catch(Exception error) when(error is HttpRequestException or System.Text.Json.JsonException or OperationCanceledException)
        {
            store.Transition(UserId,role,payment,"sandbox","initiating","uncertain");
            return Return(role,"Sandbox outcome uncertain. Do not submit another payment until reconciled.",payment);
        }
    }
    protected async Task<IActionResult> ConfirmWorkspacePayment(string role,Guid payment)
    {
        var store=PlansStore;var gateway=PlansGateway;
        if(!gateway.Enabled||!store.Ready())return Forbid();
        var order=store.Payment(UserId,role,payment);if(order is null)return NotFound();
        if(store.HasActivePaid(UserId,role))return Return(role,"Your paid Pro plan is already active. No new confirmation was sent.",payment);
        if(order.Mode!="sandbox"||order.Status!="awaiting_confirmation"||order.Product!=WorkspaceSubscriptionPolicy.Product(role)||
            order.Amount!=WorkspaceSubscriptionPolicy.Price(role)||order.Currency!=WorkspaceSubscriptionPolicy.Currency||
            string.IsNullOrWhiteSpace(order.MessageId)||string.IsNullOrWhiteSpace(order.InstructionId))return Return(role,"This attempt cannot be confirmed.",payment);
        if(!store.Transition(UserId,role,payment,"sandbox","awaiting_confirmation","confirming"))return Return(role,"Confirmation cannot start. Check your current plan or pending sandbox payment.",payment);
        try
        {
            using var status=await gateway.Status(order,HttpContext.RequestAborted);
            if(JoPaccSubscriptionGateway.ValidateInstruction(status.RootElement,order.GatewayPayment) is null)
            {store.Transition(UserId,role,payment,"sandbox","confirming","uncertain");return Return(role,"Payment details do not match. Nothing was activated.",payment);}
            using var response=await gateway.Confirm(order,HttpContext.RequestAborted);
            if(JoPaccSubscriptionGateway.ValidateConfirmation(response.RootElement,order.GatewayPayment) is {} reference)
                return Return(role,store.Complete(UserId,role,payment,"sandbox",reference)?"Sandbox confirmation received. Test Pro activated; no actual funds were collected.":"JoPACC responded, but the entitlement could not be saved. This attempt needs review; do not start another payment.",payment);
            store.Transition(UserId,role,payment,"sandbox","confirming","uncertain");
            return Return(role,"Sandbox confirmation not verified. No plan was activated.",payment);
        }
        catch(Exception error) when(error is HttpRequestException or System.Text.Json.JsonException or OperationCanceledException)
        {store.Transition(UserId,role,payment,"sandbox","confirming","uncertain");return Return(role,"Confirmation outcome uncertain. Do not retry blindly.",payment);}
    }
    private IActionResult Return(string role,string message,Guid? payment=null)
    {TempData["SubscriptionMessage"]=message;return RedirectToAction("Subscriptions",role==WorkspaceSubscriptionPolicy.Employer?"Employer":"Expert",new{payment});}
}
