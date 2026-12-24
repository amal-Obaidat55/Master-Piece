using System.Net.Http.Json;
using System.Text.Json;

namespace SpeakUp.Models;

// Prepared only for the JoPACC PIS sandbox; separately disabled from the seeker gateway.
public sealed class JoPaccWorkspaceGateway(HttpClient http,IConfiguration config,IWebHostEnvironment environment)
{
    public bool Enabled => environment.IsDevelopment() && config.GetValue("WorkspaceSubscriptions:EnableJoPaccSandbox",false);
    public Task<JsonDocument> Start(WorkspacePayment payment,CancellationToken token) => Send(HttpMethod.Post,JoPaccSubscriptionGateway.Initiation,new
    {
        groupHeader=JoPaccSubscriptionGateway.Header(payment.Amount),
        instructionsInfo=new[]{new{trxAmount=new{amount=payment.Amount,currency=WorkspaceSubscriptionPolicy.Currency},
            identifications=new{endToEnd="WS-"+payment.Id.ToString("N")},
            remittanceInformation=new{unstructured=new[]{"SpeakUp "+payment.Role+" Pro sandbox"}}}}
    },payment.Id.ToString(),token);
    public Task<JsonDocument> Status(WorkspacePayment payment,CancellationToken token) => Send(HttpMethod.Get,
        JoPaccSubscriptionGateway.Initiation+"/"+Uri.EscapeDataString(payment.MessageId??throw new InvalidOperationException("Missing payment reference.")),null,null,token);
    public Task<JsonDocument> Confirm(WorkspacePayment payment,CancellationToken token) => Send(HttpMethod.Post,JoPaccSubscriptionGateway.Confirmation,
        JoPaccSubscriptionGateway.ConfirmationPayload(payment.GatewayPayment),"confirm-"+payment.Id,token);
    private async Task<JsonDocument> Send(HttpMethod method,string path,object? body,string? key,CancellationToken token)
    {
        if(!Enabled)throw new InvalidOperationException("Workspace sandbox is disabled.");
        using var request=new HttpRequestMessage(method,JoPaccSubscriptionGateway.SandboxHost+path);
        request.Headers.Add("x-interactions-id",Guid.NewGuid().ToString());
        if(key is not null)request.Headers.Add("x-idempotency-key",key);
        if(body is not null)request.Content=JsonContent.Create(body);
        using var response=await http.SendAsync(request,token);response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
    }
}
