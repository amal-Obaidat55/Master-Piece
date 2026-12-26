namespace SpeakUp.Models;

public sealed record PaymentHistoryItem(Guid Id, string Name, DateTime CreatedAt, decimal Amount, string Currency, string Status, bool Example = false)
{
    public string Reference => Id.ToString("N")[..8].ToUpperInvariant();
    public string State => Status is "demo_confirmed" or "sandbox_confirmed" ? "paid" : Status == "refunded" ? "refunded" : "open";
    public string StampText => State == "paid" ? "PAID" : State == "refunded" ? "REFUNDED" : "NOT COMPLETED";
}

public sealed record PaymentHistoryPage(string Controller, IReadOnlyList<PaymentHistoryItem> Items)
{
    // Development only: one older invoice, so the page shows a second drawer. It is never saved and never counted in the totals.
    public PaymentHistoryPage WithOlderExample(bool development, string name, decimal amount)
    {
        if (!development || Items.Count == 0) return this;
        var oldest = Items.Min(item => item.CreatedAt);
        var date = new DateTime(oldest.Year, oldest.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-1).AddDays(11);
        return this with { Items = [.. Items, new PaymentHistoryItem(new Guid("7c41e9d2-5b0a-4f36-9a18-2d6f0b83c57e"), name, date, amount, "JOD", "demo_confirmed", Example: true)] };
    }
}

public sealed record RefundedInvoice(string Controller, PaymentHistoryItem Item);
