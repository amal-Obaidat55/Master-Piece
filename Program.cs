using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.DataProtection;
using SpeakUp.Ai;
using SpeakUp.Models;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true);
var keyDirectory = builder.Configuration["DataProtection:KeyDirectory"];
if (!string.IsNullOrWhiteSpace(keyDirectory))
    builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keyDirectory));
if (builder.Configuration["DataProtection:ApplicationName"] is { Length: > 0 } protectionApplication)
    builder.Services.AddDataProtection().SetApplicationName(protectionApplication);
builder.Services.AddControllersWithViews(options =>
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
builder.Services.AddHttpClient<OpenAiClient>(client =>
{
    client.BaseAddress = new Uri("https://api.openai.com/v1/");
    client.Timeout = TimeSpan.FromSeconds(90);
});
builder.Services.AddHttpClient<OllamaClient>(client =>
{
    client.BaseAddress = new Uri("http://127.0.0.1:11434/");
    client.Timeout = TimeSpan.FromMinutes(4);
}).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
{
    AllowAutoRedirect = false, UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(3)
});
builder.Services.AddSingleton(services => new OllamaModelLoader(new HttpClient(new SocketsHttpHandler
{
    AllowAutoRedirect = false, UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(3)
}) { BaseAddress = new Uri("http://127.0.0.1:11434/"), Timeout = TimeSpan.FromMinutes(4) },
    services.GetRequiredService<ILogger<OllamaModelLoader>>()));
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<OfficialResourceService>(client => client.Timeout = TimeSpan.FromSeconds(15))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<TrainingQuizService>();
builder.Services.AddHttpClient<TrainingResearchService>(client => client.Timeout = TimeSpan.FromSeconds(12))
    .ConfigurePrimaryHttpMessageHandler(CvEmployerWebSources.CreateHandler);
builder.Services.AddScoped<TrainingTutorService>();
builder.Services.AddHttpClient<CoachVideoSearch>(client => client.BaseAddress = new Uri("https://youtube.googleapis.com/youtube/v3/"))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<PracticeAi>();
builder.Services.AddScoped<EmployerResearchService>();
builder.Services.AddScoped<CvEmployerResearchService>();
builder.Services.AddScoped<EmployerInterviewResearch>();
builder.Services.AddHttpClient<CvEmployerWebSources>(client => client.Timeout = TimeSpan.FromSeconds(12))
    .ConfigurePrimaryHttpMessageHandler(CvEmployerWebSources.CreateHandler);
builder.Services.AddSingleton<EdgeTts>();
builder.Services.AddHttpClient<LocalTranscription>()
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false });
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.Events.OnValidatePrincipal = async context =>
    {
        var accounts = context.HttpContext.RequestServices.GetRequiredService<Accounts>();
        var account = int.TryParse(context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? accounts.Find(id) : null;
        if (account is null || !account.Active || account.NeedsEmailConfirmation || account.AwaitingApproval || !context.Principal!.IsInRole(account.Role))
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
builder.Services.AddScoped<SiteEmail>();
builder.Services.AddScoped<NotificationEmailDelivery>();
if (builder.Configuration.GetValue("Notifications:EmailWorkerEnabled", true))
    builder.Services.AddHostedService<NotificationEmailWorker>();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("registration", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 8, Window = TimeSpan.FromMinutes(10) }));
    options.AddPolicy("authentication", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(10) }));
});
builder.Services.AddScoped<JobStore>();
builder.Services.AddScoped<Profiles>();
builder.Services.AddScoped<AdminStore>();
builder.Services.AddScoped<IWorkspaceAccessStore>(services => services.GetRequiredService<AdminStore>());
builder.Services.AddScoped<ExpertStore>();
builder.Services.AddScoped<EmployerStore>();
builder.Services.AddScoped<EmployerExperienceStore>();
builder.Services.AddScoped<EmployerAiService>();
builder.Services.AddScoped<JobSeekerStore>();
builder.Services.AddScoped<SeekerSubscriptionStore>();
builder.Services.AddScoped<WorkspaceSubscriptionStore>();
builder.Services.AddHttpClient<JoPaccWorkspaceGateway>(client => client.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddScoped<AdminLedgerStore>();
builder.Services.AddScoped<AdminAuditStore>();
builder.Services.AddHttpClient<JoPaccSubscriptionGateway>(client => client.Timeout = TimeSpan.FromSeconds(30))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient<MepsGateway>(client => client.Timeout = TimeSpan.FromSeconds(30))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddHostedService<PracticeReminderWorker>();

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

app.Use(RequestCancellation.Handle);
var staticTypes = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
staticTypes.Mappings[".glb"] = "model/gltf-binary";
app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = staticTypes });
// A missing page keeps its 404 status and shows the "page not found" view. Scripts and downloads get the plain status.
app.UseStatusCodePages(async pages =>
{
    var http = pages.HttpContext;
    if (http.Response.StatusCode != StatusCodes.Status404NotFound || !HttpMethods.IsGet(http.Request.Method) ||
        !http.Request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase)) return;
    http.Request.Path = "/JobSeeker/NotFoundPage";
    http.Request.QueryString = QueryString.Empty;
    http.SetEndpoint(null);
    http.Request.RouteValues.Clear();
    await pages.Next(http);
});
app.Use(LegacyRoutes.Handle);
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.Use(WorkspaceAccess.Check);
app.MapControllerRoute("mvc", "{controller}/{action}");
app.MapControllerRoute("home", "", new { controller = "Home", action = "Index" });
app.Run();
return 0;
