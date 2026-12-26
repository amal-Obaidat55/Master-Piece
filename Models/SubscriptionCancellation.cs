namespace SpeakUp.Models;

public enum SubscriptionCancelOutcome { Refunded, CancelledWithoutRefund, RefundWindowClosed, NotActive }

// One rule for every paid monthly plan: job seeker, employer and expert.
public static class SubscriptionRefundPolicy
{
    public static readonly TimeSpan Window = TimeSpan.FromHours(24);
    public static bool Eligible(DateTime confirmedAt, DateTime utc) => utc < confirmedAt + Window;
    public static string Message(SubscriptionCancelOutcome outcome) => outcome switch
    {
        SubscriptionCancelOutcome.Refunded => "Subscription cancelled. Your payment was refunded in full.",
        SubscriptionCancelOutcome.CancelledWithoutRefund => "Subscription cancelled. The first 24 hours had passed, so the payment was not refunded.",
        SubscriptionCancelOutcome.RefundWindowClosed => "Your 24-hour refund period has just ended, so nothing was cancelled. Review the cancellation again if you still want to continue without a refund.",
        _ => "There is no active paid subscription to cancel."
    };
    public const string SetupRequired = "The refund could not be saved, so your subscription was not cancelled. The subscription database update is not installed yet.";
}

// The confirmed payment behind the plan that is active now.
public sealed record ActiveSubscriptionPayment(Guid Id, decimal Amount, string Currency, DateTime ConfirmedAt)
{
    public bool Refundable(DateTime utc) => SubscriptionRefundPolicy.Eligible(ConfirmedAt, utc);
    public TimeSpan RefundTimeLeft(DateTime utc) => Refundable(utc) ? ConfirmedAt + SubscriptionRefundPolicy.Window - utc : TimeSpan.Zero;
}

public sealed record CancelSubscriptionView(string Controller, ActiveSubscriptionPayment? Payment);
