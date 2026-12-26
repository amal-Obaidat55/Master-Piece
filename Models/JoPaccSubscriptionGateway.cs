using System.Net.Http.Json;
using System.Text.Json;

namespace SpeakUp.Models;

// Only the previously used JoPACC PIS sandbox is supported here; no production endpoint or money movement.
public sealed class JoPaccSubscriptionGateway(HttpClient http, IConfiguration config, IWebHostEnvironment environment)
{
    public const string SandboxHost = "https://jpcjofsdev.apigw-az-eu.webmethods.io";
    public const string Initiation = "/gateway/RFC%20-%20Payment%20Initiation%20Services%20%28PIS%29/v0.4.3/PIS/initiation";
    public const string Confirmation = "/gateway/RFC%20-%20Payment%20Initiation%20Services%20%28PIS%29/v0.4.3/PIS/instruction/confirmation";
    public bool Enabled => environment.IsDevelopment() && config.GetValue("SeekerSubscriptions:EnableJoPaccSandbox", false);
    public static object Header(decimal amount) => new { batchBooking="true",numberOfTrx="1",paymentMethod="DOMESTIC.CLIQ",totalTrxAmount=new { amount,currency="JOD" },batchPurpose="PIS.IPS.Initiation.ecom" };
    public static object InitiationPayload(SeekerPayment payment) => new
    {
        groupHeader=Header(payment.Amount),
        instructionsInfo=new[]{new{trxAmount=new{amount=payment.Amount,currency="JOD"},identifications=new{endToEnd="SU-"+payment.Id.ToString("N")},remittanceInformation=new{unstructured=new[]{payment.IsSingleInterview?"SpeakUp sandbox single interview":"SpeakUp Pro sandbox subscription"}}}}
    };
    public static object ConfirmationPayload(SeekerPayment payment) => new
    {
        groupHeader=Header(payment.Amount),confirmationInfo=new[]{new{instructionId=payment.InstructionId,trxAmount=new{amount=payment.Amount,currency=payment.Currency}}}
    };
    public Task<JsonDocument> Start(SeekerPayment payment,CancellationToken ct) => Send(HttpMethod.Post,Initiation,InitiationPayload(payment),payment.Id.ToString(),ct);
    public Task<JsonDocument> Status(SeekerPayment payment,CancellationToken ct) =>
        Send(HttpMethod.Get,Initiation+"/"+Uri.EscapeDataString(payment.MessageId ?? throw new InvalidOperationException("Missing payment reference.")),null,null,ct);
    public Task<JsonDocument> Confirm(SeekerPayment payment,CancellationToken ct) =>
        Send(HttpMethod.Post,Confirmation,ConfirmationPayload(payment),"confirm-"+payment.Id.ToString(),ct);
    private async Task<JsonDocument> Send(HttpMethod method,string path,object? body,string? idem,CancellationToken ct)
    {
        if(!Enabled)throw new InvalidOperationException("JoPACC sandbox is disabled.");
        using var req=new HttpRequestMessage(method,SandboxHost+path);
        req.Headers.Add("x-interactions-id",Guid.NewGuid().ToString());
        if(idem is not null)req.Headers.Add("x-idempotency-key",idem);
        if(body is not null)req.Content=JsonContent.Create(body);
        using var response=await http.SendAsync(req,ct);
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
    }
    public static string? Text(JsonElement e,string property) =>
        e.ValueKind==JsonValueKind.Object && e.TryGetProperty(property,out var v) && v.ValueKind==JsonValueKind.String && v.GetString() is {Length:>0 and <=160} s ? s:null;
    public const string UnreachableMessage = "JoPACC could not be reached, so nothing was sent or charged. Please try again.";
    // True only when no connection was opened, so JoPACC cannot have received the request and a retry is safe.
    // Timeouts and dropped responses stay uncertain because the request may have arrived.
    public static bool NeverSent(Exception error) =>
        error is HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError };
    public static bool Accepted(JsonElement root) => Text(root,"totalResult")=="Accepted";
    public static string? ValidateConfirmation(JsonElement root,SeekerPayment payment)
    {
        if(!Accepted(root)||Text(root,"confirmationId") is not {} confirmation ||
            (Text(root,"messageId") is {} message && message!=payment.MessageId) ||
            (Text(root,"instructionId") is {} instruction && instruction!=payment.InstructionId))return null;
        if(root.TryGetProperty("groupHeader",out var header) &&
            (header.ValueKind!=JsonValueKind.Object||!header.TryGetProperty("totalTrxAmount",out var total)||!AmountMatches(total,payment)))return null;
        return confirmation;
    }
    public static (string Message,string Instruction)? ValidateInstruction(JsonElement root,SeekerPayment p)
    {
        if(!Accepted(root)||Text(root,"messageId") is not { } message ||
            (p.MessageId is not null && message!=p.MessageId) ||
            !root.TryGetProperty("groupHeader",out var header)||header.ValueKind!=JsonValueKind.Object ||
            Text(header,"paymentMethod")!="DOMESTIC.CLIQ" ||
            !header.TryGetProperty("totalTrxAmount",out var total)||!AmountMatches(total,p) ||
            !root.TryGetProperty("instructionsInfo",out var items)||items.ValueKind!=JsonValueKind.Array||items.GetArrayLength()!=1)return null;
        var item=items[0];
        if(Text(item,"instructionId") is not {} instruction||(p.InstructionId is not null && p.InstructionId!=instruction)||
           !item.TryGetProperty("trxAmount",out var actual)||!AmountMatches(actual,p))return null;
        return (message,instruction);
    }
    private static bool AmountMatches(JsonElement e,SeekerPayment p)
    {
        if(Text(e,"currency")!=p.Currency||!e.TryGetProperty("amount",out var a))return false;
        return (a.ValueKind==JsonValueKind.Number&&a.TryGetDecimal(out var amount)&&amount==p.Amount)
            || (a.ValueKind==JsonValueKind.String&&decimal.TryParse(a.GetString(),System.Globalization.NumberStyles.Number,System.Globalization.CultureInfo.InvariantCulture,out amount)&&amount==p.Amount);
    }
}
