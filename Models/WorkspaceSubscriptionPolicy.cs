namespace SpeakUp.Models;

public static class WorkspaceSubscriptionPolicy
{
    public const string Employer="employer";
    public const string Expert="expert";
    public const string Currency="JOD";
    public static bool ValidRole(string? role) => role is Employer or Expert;
    public static string Product(string role) => role switch { Employer=>"employer_pro",Expert=>"expert_pro",_=>throw new ArgumentOutOfRangeException(nameof(role)) };
    public static decimal Price(string role) => role switch { Employer=>30m,Expert=>15m,_=>throw new ArgumentOutOfRangeException(nameof(role)) };
    public static int? Limit(string role,string feature,bool pro) => (role,feature,pro) switch
    {
        (Employer,"published_job",false)=>2,
        (Employer,"published_job",true)=>10,
        (Employer,"candidate_analysis",false)=>5,
        (Employer,"candidate_analysis",true)=>50,
        _=>null // Expert has no approved numeric quotas.
    };
    public static bool Allows(string role,string feature,bool pro,int used,bool enforce)
        => !enforce || Limit(role,feature,pro) is not int limit || used<limit;
    public static bool FeatureEligible(string role,string feature,bool pro,bool enforce)
        => !enforce || feature switch
        {
            "candidate_comparison" when role==Employer => pro,
            "advanced_statistics" or "ai_session_preparation" or "ai_session_report" or "featured_profile" when role==Expert => pro,
            _=>true
        };
    public static bool CheckoutAllowed(bool development) => development;
    public static DateTime RenewThrough(DateTime? paidThrough,DateTime now)
        => (paidThrough>now?paidThrough.Value:now).AddMonths(1);
}

public sealed record WorkspaceMembership(DateTime? PaidThrough)
{
    public bool IsPro(DateTime utc) => PaidThrough>utc;
}
public sealed record WorkspacePayment(Guid Id,int UserId,string Role,string Product,string Mode,string Status,decimal Amount,string Currency,
    string? MessageId,string? InstructionId,string? ConfirmationId,DateTime CreatedAt)
{
    public bool IsMeps => MepsGateway.IsMepsOrder(MessageId);
    public SeekerPayment GatewayPayment => new(Id,Mode,Status,Amount,Currency,MessageId,InstructionId,ConfirmationId,CreatedAt);
}
public sealed record WorkspacePlansPage(string Role,bool StorageReady,bool SandboxReady,bool DemoAvailable,WorkspaceMembership Membership,
    IReadOnlyList<WorkspacePayment> Payments,WorkspacePayment? Selected,bool Welcome,int JobsThisMonth,int AnalysesThisMonth,int SessionsPublished,int BookingsReceived,
    ActiveSubscriptionPayment? ActivePayment=null,bool MepsReady=false);
