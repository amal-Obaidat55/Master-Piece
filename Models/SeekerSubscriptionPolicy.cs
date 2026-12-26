namespace SpeakUp.Models;

public enum SeekerAiFeature { Interview, CvAnalysis, LinkedInAnalysis, TrainingPlan }

public sealed class MonthlyPlanActiveException() : InvalidOperationException("A paid monthly Pro plan is already active.");

public static class SeekerSubscriptionPolicy
{
    public const decimal MonthlyPrice = 20m;
    public const decimal SingleInterviewPrice = 5m;
    public const string MonthlyProduct = "monthly";
    public const string InterviewProduct = "interview";
    public static bool ValidProduct(string? product) => product is MonthlyProduct or InterviewProduct;
    public static decimal Price(string product) => product switch
    {
        MonthlyProduct => MonthlyPrice,
        InterviewProduct => SingleInterviewPrice,
        _ => throw new ArgumentOutOfRangeException(nameof(product))
    };
    public const string Currency = "JOD";
    public const int TrialDays = 7;
    public static int Limit(SeekerAiFeature feature, bool pro) => (feature, pro) switch
    {
        (SeekerAiFeature.Interview, false) => 4,
        (SeekerAiFeature.Interview, true) => 7,
        (SeekerAiFeature.CvAnalysis, false) => 3,
        (SeekerAiFeature.CvAnalysis, true) => 15,
        (SeekerAiFeature.LinkedInAnalysis, false) => 2,
        (SeekerAiFeature.LinkedInAnalysis, true) => 8,
        (SeekerAiFeature.TrainingPlan, false) => 2,
        (SeekerAiFeature.TrainingPlan, true) => 6,
        _ => throw new ArgumentOutOfRangeException(nameof(feature))
    };
    public static DateTime MonthStart(DateTime utc) => new(utc.Year, utc.Month, 1, 0, 0, 0, DateTimeKind.Utc);
    // Prepared for a later rollout. No existing feature is gated by this policy yet.
    public static bool Allows(SeekerAiFeature feature, bool pro, int successfulUsage, bool requiredFirstJourney, bool enforceLimits)
        => !enforceLimits || requiredFirstJourney || successfulUsage < Limit(feature, pro);
    public static bool CanStartTrial(DateTime? trialStarted, DateTime? paidThrough, DateTime utc)
        => trialStarted is null && !(paidThrough > utc);
    // Local simulation only: these are fixed fake selections, never card credentials.
    public static bool ValidDemoCard(string? card,string? expiry,string? verification)
        => card == "demo-visa" && expiry == "demo-expiry" && verification == "demo-code";
    public static bool DemoTrialAllowed(bool development,bool _sandboxEnabled)
        => development;
    public static DateTime RenewThrough(DateTime? paidThrough, DateTime utc)
        => (paidThrough > utc ? paidThrough.Value : utc).AddMonths(1);
}

public sealed record SeekerMembership(DateTime? TrialStarted, DateTime? PaidThrough, int InterviewCredits = 0)
{
    public DateTime? TrialEnds => TrialStarted?.AddDays(SeekerSubscriptionPolicy.TrialDays);
    public bool IsPro(DateTime utc) => TrialEnds > utc || PaidThrough > utc;
}
public sealed record SeekerPayment(Guid Id, string Mode, string Status, decimal Amount, string Currency,
    string? MessageId, string? InstructionId, string? ConfirmationId, DateTime CreatedAt, string Product = SeekerSubscriptionPolicy.MonthlyProduct)
{
    public bool IsMeps => MepsGateway.IsMepsOrder(MessageId);
    public bool IsSingleInterview => Product == SeekerSubscriptionPolicy.InterviewProduct;
    public string ProductName => IsSingleInterview ? "Single Interview" : "SpeakUp Pro";
}
public sealed record SeekerSubscriptionPage(bool StorageReady, bool SandboxReady, bool DemoAvailable,
    SeekerMembership Membership, IReadOnlyList<SeekerPayment> Payments, SeekerPayment? Selected, bool TrialCheckout = false,
    ActiveSubscriptionPayment? ActivePayment = null, bool MepsReady = false);
