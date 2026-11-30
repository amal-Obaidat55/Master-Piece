using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using SpeakUp.Models;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true);
builder.Services.AddControllersWithViews(options =>
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.LoginPath = "/Job seeker/auth.html";
    options.Events.OnValidatePrincipal = async context =>
    {
        var accounts = context.HttpContext.RequestServices.GetRequiredService<Accounts>();
        var account = int.TryParse(context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? accounts.Find(id) : null;
        if (account is null || !account.Active || !context.Principal!.IsInRole(account.Role))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync();
        }
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});
builder.Services.AddScoped<Database>();
builder.Services.AddScoped<Accounts>();
builder.Services.AddScoped<JobStore>();
builder.Services.AddScoped<Profiles>();
builder.Services.AddScoped<AdminStore>();
builder.Services.AddScoped<ExpertStore>();
builder.Services.AddScoped<EmployerStore>();
builder.Services.AddScoped<JobSeekerStore>();

var app = builder.Build();

if (args is ["--set-password", var email])
{
    using var scope = app.Services.CreateScope();
    var accounts = scope.ServiceProvider.GetRequiredService<Accounts>();
    Console.Write("New password (8–128 characters): ");
    var password = new System.Text.StringBuilder();
    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter) break;
        if (key.Key == ConsoleKey.Backspace && password.Length > 0) password.Length--;
        else if (!char.IsControl(key.KeyChar) && password.Length < 129) password.Append(key.KeyChar);
    }
    Console.WriteLine();
    if (password.Length is < 8 or > 128 || !accounts.SetPassword(email, password.ToString()))
    {
        Console.Error.WriteLine("Check the account email and password length.");
        return 1;
    }
    Console.WriteLine("Password saved.");
    return 0;
}

app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.Use(WorkspaceAccess.Check);
app.MapControllers();
app.Run();
return 0;
