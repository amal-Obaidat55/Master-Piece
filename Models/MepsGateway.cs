using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace SpeakUp.Models;

public enum MepsOrderState { Paid, NotPaid, Mismatch }

public sealed record MepsPaymentLink(string Reference, string Url);

// What the receipt scene shows after a verified MEPS test payment.
public sealed record MepsReceipt(string Item, string Amount, string Reference, string Payer);

public sealed record MepsPayer(string Name, string Email)
{
    // Only the name typed on the card preview is used, never the card values.
    public static string CleanName(string? typed, string? account)
    {
        foreach (var value in new[] { typed, account })
        {
            var name = new string((value ?? "").Where(c => char.IsLetter(c) || char.IsWhiteSpace(c) || c is '-' or '\'' or '.').ToArray()).Trim();
            if (name.Length >= 3) return name.Length > 60 ? name[..60].Trim() : name;
        }
        return "SpeakUp Test";
    }
}

// MEPS hosted payment page: Profile ID + Server Key (PayTabs PT2 style API). Development only;
// the card is typed on the gateway's own page and never reaches SpeakUp.
public sealed class MepsGateway(HttpClient http, IConfiguration config, IWebHostEnvironment environment)
{
    public const string OrderPrefix = "MEPS-";
    private string Setting(string name) => config["Meps:" + name]?.Trim() ?? "";
    // The server key is only ever sent over HTTPS to a MEPS or PayTabs host.
    private static Uri? Allowed(string? value) => Uri.TryCreate(value, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps &&
        (url.Host.EndsWith(".mepspay.com", StringComparison.OrdinalIgnoreCase) || url.Host.EndsWith(".paytabs.com", StringComparison.OrdinalIgnoreCase)) ? url : null;
    private Uri? Host => Allowed(Setting("BaseUrl"));
    private bool ProfileId(out int id) => int.TryParse(Setting("ProfileId"), NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0;
    public bool Enabled => environment.IsDevelopment() && Host is not null && ProfileId(out _) && Setting("ServerKey").Length > 0;
    public static string OrderId(Guid payment) => OrderPrefix + payment.ToString("N");
    public static bool IsMepsOrder(string? messageId) => messageId?.StartsWith(OrderPrefix, StringComparison.Ordinal) == true;

    // Returns the hosted payment page, or null when the gateway did not create one.
    public async Task<MepsPaymentLink?> CreatePage(Guid payment, decimal amount, string description, string returnUrl, MepsPayer payer, CancellationToken token)
    {
        using var response = await Send("payment/request", new Dictionary<string, object>
        {
            ["profile_id"] = Profile(),
            ["tran_type"] = "sale",
            ["tran_class"] = "ecom",
            ["cart_id"] = OrderId(payment),
            ["cart_description"] = description,
            ["cart_currency"] = "JOD",
            ["cart_amount"] = amount,
            ["return"] = returnUrl,
            ["hide_shipping"] = true,
            // Prefills the billing form on the test page. Address and phone are fixed test values.
            ["customer_details"] = new { name = payer.Name, email = payer.Email, phone = "+962790000000", street1 = "Amman", city = "Amman", state = "AM", country = "JO", zip = "11118" }
        }, token);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
        return ReadLink(json.RootElement);
    }
    public static MepsPaymentLink? ReadLink(JsonElement root)
    {
        if (JoPaccSubscriptionGateway.Text(root, "tran_ref") is not { } reference || !root.TryGetProperty("redirect_url", out var url) ||
            url.ValueKind != JsonValueKind.String || Allowed(url.GetString()) is not { } page) return null;
        return new(reference, page.ToString());
    }
    // The browser's return is never trusted: every transaction for the order is read back from the gateway.
    public async Task<MepsOrderState> CheckOrder(Guid payment, decimal amount, CancellationToken token)
    {
        using var response = await Send("payment/query", new Dictionary<string, object> { ["profile_id"] = Profile(), ["cart_id"] = OrderId(payment) }, token);
        // A payment page nobody finished has no transaction to find yet.
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound) return MepsOrderState.NotPaid;
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
        return ReadOrder(json.RootElement, payment, amount);
    }
    public static MepsOrderState ReadOrder(JsonElement root, Guid payment, decimal amount)
    {
        var transactions = root.ValueKind == JsonValueKind.Array ? root.EnumerateArray().ToArray() : [root];
        // Only status A (authorised) is a successful payment.
        var authorised = transactions.Where(t => t.ValueKind == JsonValueKind.Object && t.TryGetProperty("payment_result", out var result) &&
            JoPaccSubscriptionGateway.Text(result, "response_status") == "A").ToArray();
        if (authorised.Length == 0) return MepsOrderState.NotPaid;
        return authorised.Any(t => string.Equals(JoPaccSubscriptionGateway.Text(t, "tran_type"), "sale", StringComparison.OrdinalIgnoreCase) &&
            JoPaccSubscriptionGateway.Text(t, "cart_id") == OrderId(payment) && JoPaccSubscriptionGateway.Text(t, "cart_currency") == "JOD" &&
            Matches(t, "cart_amount", amount)) ? MepsOrderState.Paid : MepsOrderState.Mismatch;
    }
    private static bool Matches(JsonElement root, string property, decimal expected)
    {
        if (!root.TryGetProperty(property, out var value)) return false;
        return value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number) && number == expected
            || value.ValueKind == JsonValueKind.String && decimal.TryParse(value.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out number) && number == expected;
    }
    private int Profile() => ProfileId(out var id) ? id : throw new InvalidOperationException("MEPS test gateway is disabled.");
    private async Task<HttpResponseMessage> Send(string path, object body, CancellationToken token)
    {
        if (!Enabled) throw new InvalidOperationException("MEPS test gateway is disabled.");
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(Host!, "/" + path));
        request.Headers.TryAddWithoutValidation("authorization", Setting("ServerKey"));
        request.Content = JsonContent.Create(body);
        return await http.SendAsync(request, token);
    }
}
