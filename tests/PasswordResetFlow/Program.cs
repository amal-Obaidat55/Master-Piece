using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SpeakUp.Models;

static void Check(bool condition, string message) { if (!condition) throw new Exception(message); Console.WriteLine("PASS " + message); }
var root = Environment.CurrentDirectory;
var configuration = new ConfigurationBuilder().SetBasePath(root).AddJsonFile("appsettings.json").AddJsonFile("appsettings.Local.json", optional:true).Build();
var accounts = new Accounts(new Database(configuration));
var keyDirectory = Path.Combine(Path.GetTempPath(), "SpeakUp-password-reset-test-keys");
Directory.CreateDirectory(keyDirectory);
var protection = DataProtectionProvider.Create(new DirectoryInfo(keyDirectory), options => options.SetApplicationName("SpeakUp.ResetFlow.Tests"));
var email = new SiteEmail(new AdminStore(new Database(configuration)), protection, NullLogger<SiteEmail>.Instance);
var initialPassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
var nextPassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
Account? account = null;
Process? server = null;
try
{
    account = accounts.Register("reset-check-" + Guid.NewGuid().ToString("N") + "@example.invalid", "Reset Check", initialPassword, null, "employer");
    Check(account is not null, "Created an isolated synthetic test account (no email sent).");
    var sentAt = accounts.ReservePasswordReset(account!)!.Value;
    var token = email.PasswordResetToken(account!, sentAt);
    var verification = email.ReadPasswordReset(token)!;
    Check(accounts.CanResetPassword(verification), "A fresh signed link matches its pending reset request.");
    var launch = new ProcessStartInfo("dotnet") { WorkingDirectory=root, UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true, RedirectStandardError=true };
    launch.ArgumentList.Add(args[0]); launch.ArgumentList.Add("--urls"); launch.ArgumentList.Add("http://localhost:53078");
    launch.Environment["ASPNETCORE_ENVIRONMENT"]="Development";
    launch.Environment["DataProtection__KeyDirectory"]=keyDirectory;
    launch.Environment["DataProtection__ApplicationName"]="SpeakUp.ResetFlow.Tests";
    launch.Environment["Notifications__EmailWorkerEnabled"]="false";
    launch.Environment["Logging__EventLog__LogLevel__Default"]="None";
    server=Process.Start(launch)!;
    _=server.StandardOutput.ReadToEndAsync(); _=server.StandardError.ReadToEndAsync();
    using var handler=new HttpClientHandler { AllowAutoRedirect=false, CookieContainer=new CookieContainer() };
    using var client=new HttpClient(handler) { BaseAddress=new Uri("http://localhost:53078"), Timeout=TimeSpan.FromSeconds(10) };
    for(var i=0;i<40;i++) { try { using var ready=await client.GetAsync("/Job%20seeker/reset-password"); if(ready.StatusCode==HttpStatusCode.OK) break; } catch(HttpRequestException) {} await Task.Delay(250); }
    var url="/Job%20seeker/reset-password?token="+Uri.EscapeDataString(token);
    var page=await client.GetStringAsync(url);
    Check(page.Contains("name=\"password\""), "The emailed link opens the actual reset form.");
    string AntiForgery(string html) => WebUtility.HtmlDecode(Regex.Match(html,"name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
    var antiforgery=AntiForgery(page);
    async Task<HttpResponseMessage> Reset(string password,string confirm) => await client.PostAsync("/Job%20seeker/reset-password",new FormUrlEncodedContent(new Dictionary<string,string> {
        ["token"]=token,["password"]=password,["confirmPassword"]=confirm,["__RequestVerificationToken"]=antiforgery }));
    using var mismatch=await Reset(nextPassword,"different");
    Check(mismatch.StatusCode==HttpStatusCode.OK && accounts.CanResetPassword(verification), "A password mismatch preserves the pending link without changing the password.");
    using var success=await Reset(nextPassword,nextPassword);
    Check(success.StatusCode==HttpStatusCode.Redirect && success.Headers.Location?.OriginalString.EndsWith("/reset-password/complete")==true, "Saving the new password redirects to the standalone success screen.");
    var saved=accounts.Find(account!.Id)!;
    Check(accounts.MatchesPassword(saved,nextPassword) && !accounts.MatchesPassword(saved,initialPassword), "The new database password works and the old password no longer works.");
    Check(!accounts.CanResetPassword(verification) && !accounts.ResetPassword(verification,initialPassword), "The same reset link cannot be reused.");
    var used=await client.GetStringAsync(url);
    Check(!used.Contains("name=\"password\""), "A used link displays the expired/used screen, not another password form.");
    var login=await client.GetStringAsync("/Job%20seeker/auth.html");
    using var signedIn=await client.PostAsync("/Job%20seeker/login",new FormUrlEncodedContent(new Dictionary<string,string> {
        ["email"]=account.Email,["password"]=nextPassword,["__RequestVerificationToken"]=AntiForgery(login) }));
    Check(signedIn.StatusCode==HttpStatusCode.Redirect && signedIn.Headers.Location?.OriginalString.StartsWith("/Employer/")==true, "The real login endpoint accepts the new password.");
}
finally
{
    if(server is not null) { if(!server.HasExited) server.Kill(entireProcessTree:true); server.Dispose(); }
    if(account is not null) Check(accounts.Delete(account.Id), "Removed the synthetic test account.");
}
