using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SpeakUp.Models;

// This operational probe sends nothing unless the explicit send flag and exact owner/notification IDs are supplied.
var builder = WebApplication.CreateBuilder(new WebApplicationOptions {
    ContentRootPath = Environment.CurrentDirectory, ApplicationName = "SpeakUp", EnvironmentName = "Development"
});
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true);
builder.Services.AddControllersWithViews();
builder.Services.AddDataProtection();
builder.Services.AddScoped<Database>();
builder.Services.AddScoped<AdminStore>();
builder.Services.AddScoped<SiteEmail>();
builder.Services.AddScoped<NotificationEmailDelivery>();
using var services = builder.Services.BuildServiceProvider();
using var scope = services.CreateScope();
var email = scope.ServiceProvider.GetRequiredService<SiteEmail>();
var settings = email.Settings();
Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { settings.Enabled, settings.Configured, settings.HasPassword }));
if (args is ["--send-notification", var idText, var userText] && int.TryParse(idText, out var id) && int.TryParse(userText, out var user))
{
    if (!settings.Ready) { Console.WriteLine("Email delivery is not ready; no notification was sent."); return 2; }
    var outcome = await scope.ServiceProvider.GetRequiredService<NotificationEmailDelivery>().Resend(id, user, CancellationToken.None);
    Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { Notification = id, Outcome = outcome?.ToString() ?? "BusyOrSkipped" }));
    return outcome == EmailSendResult.Sent ? 0 : 1;
}
return 0;
