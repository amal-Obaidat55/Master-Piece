using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace SpeakUp.Controllers;

public partial class EmployerController
{
    [HttpGet] public IActionResult Subscriptions(Guid? payment,bool welcome=false) => WorkspacePlans("employer",payment,welcome);
    [HttpGet] public IActionResult PaymentHistory() => WorkspaceHistory("employer");
    [HttpPost] public IActionResult CreateSubscriptionCheckout(string? product) => CreateWorkspaceCheckout("employer",product);
    [HttpPost] public Task<IActionResult> SubmitSubscriptionPayment(Guid payment,string? testCard,string? testExpiry,string? testVerification)
        => SubmitWorkspacePayment("employer",payment,testCard,testExpiry,testVerification);
    [HttpPost] public Task<IActionResult> ConfirmSubscriptionPayment(Guid payment) => ConfirmWorkspacePayment("employer",payment);
    [HttpPost] public IActionResult CancelSubscription(bool refundPromised) => CancelWorkspaceSubscription("employer",refundPromised);
    [HttpPost] public Task<IActionResult> StartMepsPayment(Guid payment,string? payerName) => StartWorkspaceMeps("employer",payment,payerName);
    [HttpGet] public Task<IActionResult> MepsReturn(Guid payment) => ReturnFromWorkspaceMeps("employer",payment);
    [HttpPost,AllowAnonymous,IgnoreAntiforgeryToken] public IActionResult MepsBack(Guid payment) => RedirectToAction("MepsReturn",new{payment});
}

public partial class ExpertController
{
    [HttpGet,Authorize(Roles="expert")] public IActionResult Subscriptions(Guid? payment,bool welcome=false) => WorkspacePlans("expert",payment,welcome);
    [HttpGet,Authorize(Roles="expert")] public IActionResult PaymentHistory() => WorkspaceHistory("expert");
    [HttpPost,Authorize(Roles="expert")] public IActionResult CreateSubscriptionCheckout(string? product) => CreateWorkspaceCheckout("expert",product);
    [HttpPost,Authorize(Roles="expert")] public Task<IActionResult> SubmitSubscriptionPayment(Guid payment,string? testCard,string? testExpiry,string? testVerification)
        => SubmitWorkspacePayment("expert",payment,testCard,testExpiry,testVerification);
    [HttpPost,Authorize(Roles="expert")] public Task<IActionResult> ConfirmSubscriptionPayment(Guid payment) => ConfirmWorkspacePayment("expert",payment);
    [HttpPost,Authorize(Roles="expert")] public IActionResult CancelSubscription(bool refundPromised) => CancelWorkspaceSubscription("expert",refundPromised);
    [HttpPost,Authorize(Roles="expert")] public Task<IActionResult> StartMepsPayment(Guid payment,string? payerName) => StartWorkspaceMeps("expert",payment,payerName);
    [HttpGet,Authorize(Roles="expert")] public Task<IActionResult> MepsReturn(Guid payment) => ReturnFromWorkspaceMeps("expert",payment);
    [HttpPost,AllowAnonymous,IgnoreAntiforgeryToken] public IActionResult MepsBack(Guid payment) => RedirectToAction("MepsReturn",new{payment});
}
