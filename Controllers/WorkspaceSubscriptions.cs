using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace SpeakUp.Controllers;

public partial class EmployerController
{
    [HttpGet] public IActionResult Subscriptions(Guid? payment,bool welcome=false) => WorkspacePlans("employer",payment,welcome);
    [HttpPost] public IActionResult CreateSubscriptionCheckout(string? product) => CreateWorkspaceCheckout("employer",product);
    [HttpPost] public Task<IActionResult> SubmitSubscriptionPayment(Guid payment,string? testCard,string? testExpiry,string? testVerification)
        => SubmitWorkspacePayment("employer",payment,testCard,testExpiry,testVerification);
    [HttpPost] public Task<IActionResult> ConfirmSubscriptionPayment(Guid payment) => ConfirmWorkspacePayment("employer",payment);
}

public partial class ExpertController
{
    [HttpGet,Authorize(Roles="expert")] public IActionResult Subscriptions(Guid? payment,bool welcome=false) => WorkspacePlans("expert",payment,welcome);
    [HttpPost,Authorize(Roles="expert")] public IActionResult CreateSubscriptionCheckout(string? product) => CreateWorkspaceCheckout("expert",product);
    [HttpPost,Authorize(Roles="expert")] public Task<IActionResult> SubmitSubscriptionPayment(Guid payment,string? testCard,string? testExpiry,string? testVerification)
        => SubmitWorkspacePayment("expert",payment,testCard,testExpiry,testVerification);
    [HttpPost,Authorize(Roles="expert")] public Task<IActionResult> ConfirmSubscriptionPayment(Guid payment) => ConfirmWorkspacePayment("expert",payment);
}
