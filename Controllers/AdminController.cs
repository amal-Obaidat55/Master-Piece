using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

[Authorize(Roles = "admin")]
public partial class AdminController(Accounts accounts, AdminStore store, AdminAuditStore audit, IWebHostEnvironment environment) : SiteController
{
    [HttpGet]
    public IActionResult Index() => RedirectToAction(nameof(Dashboard));

    [HttpGet]
    public IActionResult InterviewReport(int interview)
    {
        if (interview <= 0 || store.Report(interview, owner: null) is not { } report) return NotFound();
        Response.Headers.CacheControl = "private, no-store";
        ViewData["InterviewReport"] = report;
        return PageView("admin-interviews", Array.Empty<AdminInterview>());
    }

    [HttpGet]
    public IActionResult InterviewRecording(int answer, [FromServices] JobSeekerStore seeker)
    {
        if (answer <= 0 || seeker.Recording(answer, user: null) is not { } recording) return NotFound();
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
        // Players request a recording in pieces, so record it once per admin, answer and hour.
        audit.TryAppend(UserId,"admin","recording.access","answer",answer.ToString(),"Interview recording opened.",
            $"recording:{UserId}:{answer}:{DateTime.UtcNow:yyyyMMddHH}");
        return File(recording.Content, recording.Type, enableRangeProcessing: true);
    }

    [HttpGet]
    public IActionResult Dashboard(string? range, string? type, string? status, string? q, int p = 1)
    {
        ViewData["Notifications"] = store.Notifications(UserId, 10);
        return Overview("admin", range, type, status, q, p);
    }

    [HttpGet]
    public IActionResult Users() => PageView("admin-users", accounts.List());

    [HttpGet]
    public IActionResult Interviews() => PageView("admin-interviews", store.Interviews());

    [HttpGet]
    public IActionResult Options() => PageView("admin-options", store.Options());

    [HttpGet]
    public IActionResult Questions(bool preview = false) => Questions("admin-questions", preview);

    [HttpGet]
    public IActionResult Score()
    {
        var live = store.Criteria();
        var applied = store.Settings("rubric").On("applied");
        ViewData["RubricApplied"] = applied;
        ViewData["RubricState"] = applied && live.Where(item => item.Active).Sum(item => item.Weight) == 100
            ? "Applied" : applied ? "Invalid · standard scoring in use" : "Standard scoring in use";
        var draftSettings = store.Settings("rubric-draft");
        ViewData["RubricDraft"] = store.Content("config:rubric-items").Any(item => item.Key == "config:rubric-items") ||
            draftSettings.Get("applied", applied ? "on" : "") != (applied ? "on" : "") ||
            live.Any(item => decimal.TryParse(draftSettings.Get("weight-" + item.Id), System.Globalization.CultureInfo.InvariantCulture,
                out var draftWeight) && draftWeight != item.Weight ||
                draftSettings.On("active-" + item.Id, item.Active) != item.Active);
        return PageView("admin-score", new AdminConfiguration<AdminCriterion>(store.DraftCriteria(), draftSettings));
    }

    [HttpGet]
    public IActionResult Schedules() => PageView("admin-schedules",
        new AdminConfiguration<AdminSchedule>(store.Schedules(), store.Settings("schedule")));

    [HttpGet]
    public IActionResult SandboxPayments(string? status,string? from,string? to,int p,string? role,int sp,[FromServices] AdminLedgerStore ledger)
    {
        Response.Headers.CacheControl="private, no-store";
        return PageView("admin-payments",ledger.Payments(status,LedgerDate(from),LedgerDate(to),p,role,sp));
    }

    [HttpGet]
    public IActionResult AuditLog(string? eventAction,string? outcome,string? q,string? from,string? to,int p)
    {
        Response.Headers.CacheControl="private, no-store";
        return PageView("admin-audit",audit.Events(eventAction,outcome,q,LedgerDate(from),LedgerDate(to),p));
    }

    private static DateTime? LedgerDate(string? value) => DateTime.TryParseExact(value,"yyyy-MM-dd",CultureInfo.InvariantCulture,
        DateTimeStyles.None,out var date)?date:null;
    private bool AuditSuccess(bool changed,string action,string type,string id,string summary)
    {
        if(changed)audit.TryAppend(UserId,"admin",action,type,id,summary);
        return changed;
    }

    [HttpGet]
    public IActionResult Cv() => CvSettingsPage("admin-cv");

    [HttpGet]
    public IActionResult SiteContent() => ContentPage("admin-content");

    [HttpGet]
    public IActionResult Settings([FromServices] SiteEmail email, int? recipient, int emailPage = 1, string? emailOutcome = null)
        => EmailSettingsPage(email, recipient, historyPage: emailPage, historyOutcome: emailOutcome);

    private IActionResult Overview(string page,string? range,string? type,string? status,string? q,int p)
    {
        ViewData["ResumeAnalyses"] = store.ResumeAnalyses();
        var users = accounts.List();
        var overview = store.Overview(users);
        var questions = store.Questions();
        var options = store.Options();
        var criteria = store.Criteria();
        var schedules = store.Schedules();
        var documents = store.Documents();
        var content = store.Content("");
        var general = store.Settings("general");
        var actions = new AdminQuickAction[]
        {
            new("Users", Url.Action(nameof(Users))!, $"{users.Count(x => x.Active)} active · {users.Count(x => !x.Active)} suspended", "Manage users"),
            new("Interviews", Url.Action(nameof(Interviews))!, $"{overview.Interviews} interviews · {overview.Completed} completed", "Open interviews"),
            new("Question bank", Url.Action(nameof(Questions))!, $"{questions.Count(x => x.Active)} available · {questions.Count(x => !x.Active)} inactive", "Open question bank"),
            new("Interview options", Url.Action(nameof(Options))!, $"{options.Count(x => x.Active && x.Type != "duration")} active choices across types, levels, difficulties and languages", "Edit options"),
            new("Scoring criteria", Url.Action(nameof(Score))!,
                $"{criteria.Count(x => x.Active)} live criteria · {criteria.Where(x => x.Active).Sum(x => x.Weight):0.##}% total · " +
                (store.Settings("rubric").On("applied") && criteria.Where(x => x.Active).Sum(x => x.Weight) == 100
                    ? "applied" : "standard scoring in use"), "Review rubric"),
            new("Schedules & sessions", Url.Action(nameof(Schedules))!, $"{schedules.Count(x => x.Date >= DateTime.UtcNow && x.Status is "scheduled" or "booked" or "confirmed")} upcoming sessions", "Open schedule"),
            new("CVs & job descriptions", Url.Action(nameof(Cv))!, $"{documents.Count(x => x.Status == "Pending")} pending · {documents.Count(x => x.Status == "Flagged")} flagged", "Review queue"),
            new("Site content", Url.Action(nameof(Dashboard))! + "#content/faq", $"{content.Count(x => x.Published && x.Key.StartsWith("faq:"))} published FAQs · {content.Count(x => x.Published && x.Key.StartsWith("announcement:"))} active announcements", "Manage content"),
            new("Role page controls", Url.Action(nameof(SiteContent))!, $"{content.Count(x => x.Published && x.Key.StartsWith("access:"))} workspace pages disabled", "Manage page access"),
            new("Platform settings", Url.Action(nameof(Settings))!, $"Registration {(general.On("registrationOpen",true) ? "open" : "closed")} · maintenance {(general.On("maintenanceMode") ? "on" : "off")}", "Open settings")
        };
        return PageView(page, new AdminHome(overview, options, criteria, schedules, documents, content, general, actions,
            DashboardData(range,type,status,q,p)));
    }

    private static readonly string[] DashboardTypes = ["general","technical","behavioral","job_specific"];

    private List<AdminInterview> DashboardInterviews(string? range,string? type,string? status,string? search)
    {
        var now=DateTime.UtcNow;
        var since=range switch { "30"=>now.AddDays(-30),"90"=>now.AddDays(-90),"180"=>now.AddDays(-180),_=>DateTime.MinValue };
        search=search?.Trim();
        return store.Interviews().Where(item=>item.Created>=since
            && (!DashboardTypes.Contains(type) || item.Type==type)
            && (!InterviewStatuses.Contains(status) || item.Status==status)
            && (string.IsNullOrWhiteSpace(search) || item.Title.Contains(search,StringComparison.OrdinalIgnoreCase)
                || item.Candidate.Contains(search,StringComparison.OrdinalIgnoreCase) || item.Id.ToString()==search)).ToList();
    }

    private AdminDashboard DashboardData(string? range,string? type,string? status,string? search,int p)
    {
        var interviews=DashboardInterviews(range,type,status,search);
        const int perPage=7;
        var pages=Math.Max(1,(interviews.Count+perPage-1)/perPage);
        p=Math.Clamp(p,1,pages);
        var tones=new[] {"purple","blue","gold","green","red","muted"};
        var statuses=InterviewStatuses.Select((key,i)=>new AdminDashboardCount(AdminText.Label(key),
            interviews.Count(item=>item.Status==key),tones[i])).ToArray();
        var types=DashboardTypes.Select(key=>new AdminDashboardCount(AdminText.Label(key),interviews.Count(item=>item.Type==key),"purple")).ToArray();
        return new AdminDashboard(range ?? "all",type ?? "",status ?? "",search?.Trim() ?? "",interviews.Count,
            interviews.Count(item=>item.Status=="completed"),interviews.Count(item=>item.Status is "scheduled" or "in_progress" or "processing"),
            interviews.Count(item=>item.Status is "cancelled" or "failed"),p,pages,interviews.Skip((p-1)*perPage).Take(perPage).ToArray(),
            statuses,types,interviews.Take(4).ToArray(),DashboardTrend(interviews,range));
    }

    private static IReadOnlyList<AdminDashboardTrendPoint> DashboardTrend(IReadOnlyList<AdminInterview> interviews,string? range)
    {
        const int buckets = 6;
        var today = DateTime.UtcNow.Date;
        var requestedDays = range switch { "30" => 30, "90" => 90, "180" => 180, _ => 0 };
        var earliest = interviews.Count == 0 ? today.AddDays(-29) : interviews.Min(item => item.Created.Date);
        var latest = interviews.Count == 0 ? today : interviews.Max(item => item.Created.Date);
        var end = requestedDays == 0 || latest > today ? latest : today;
        var days = Math.Max(requestedDays,(end - earliest).Days + 1);
        var width = Math.Max(1,(days + buckets - 1) / buckets);
        var beginning = end.AddDays(1 - width*buckets);
        var grouped = interviews.ToLookup(item => (item.Created.Date - beginning).Days / width);
        return Enumerable.Range(0,buckets).Select(index => new AdminDashboardTrendPoint(
            beginning.AddDays(index*width),beginning.AddDays((index+1)*width-1),
            grouped[index].Count(),grouped[index].Count(item => item.Status == "completed"))).ToArray();
    }

    [HttpGet]
    public IActionResult ExportDashboard(string? range,string? type,string? status,string? q)
    {
        var csv=new StringBuilder("Interview ID,Title,Candidate,Type,Status,Score,Created\r\n");
        foreach (var item in DashboardInterviews(range,type,status,q))
            csv.AppendLine(string.Join(",",new[] {item.Id.ToString(),item.Title,item.Candidate,AdminText.Label(item.Type),
                AdminText.Label(item.Status),item.Score?.ToString(CultureInfo.InvariantCulture) ?? "",item.Created.ToString("yyyy-MM-dd")}.Select(CsvCell)));
        audit.TryAppend(UserId,"admin","interview.export","interview_list","filtered","Interview list exported.");
        return File(Encoding.UTF8.GetBytes(csv.ToString()),"text/csv","speakup-interviews.csv");
    }

    private IActionResult Questions(string page, bool preview)
    {
        var settings = store.Settings(preview ? $"prompt-preview:{UserId}" : "prompt");
        var questions = store.Questions();
        var type = settings.Get("prompt-type","Mixed").ToLowerInvariant();
        var language = settings.Get("prompt-language").StartsWith("Arabic") ? "ar" :
            settings.Get("prompt-language").StartsWith("English") ? "en" : "";
        var difficulty = settings.Get("prompt-difficulty") switch { "Mostly foundational" => "easy", "Mostly advanced" => "hard", _ => "" };
        var count = CvAnalysisPolicy.ReadLimit(settings, "prompt-count", 8, PracticeDefaults.MinimumQuestions, PracticeDefaults.MaximumQuestions);
        var role = settings.Get("prompt-role") == "Any role" ? [] : CvText.Terms(settings.Get("prompt-role"));
        var level = settings.Get("prompt-level") switch
        {
            "Entry level" => "beginner", "Mid level" => "intermediate", "Senior" => "advanced", _ => ""
        };
        var result = questions.Where(q => q.Active && (type == "mixed" || q.Type == type)
            && (language == "" || q.Language is null || q.Language == language))
            .OrderByDescending(q => role.Count(term => EmployerText.MentionsSkill($"{q.Text} {q.Tags}", term)))
            .ThenByDescending(q => level != "" && q.Seniority == level)
            .ThenByDescending(q => difficulty != "" && q.Difficulty == difficulty)
            .Take(count).ToArray();
        return PageView(page,new AdminQuestions(questions,store.Options(),settings,result));
    }

    private IActionResult CvSettingsPage(string page)
    {
        var settings = store.Settings("cv");
        ViewData["CvPolicy"] = new CvAnalysisPolicy(store.Settings("general"), settings);
        return PageView(page, new AdminConfiguration<AdminDocument>(store.Documents(), settings));
    }

    private IActionResult ContentPage(string page)
    {
        ViewData["Copy"] = store.Settings("copy-draft");
        ViewData["SeekerWelcome"] = store.Welcome("job_seeker");
        ViewData["EmployerWelcome"] = store.Welcome("employer");
        ViewData["ExpertWelcome"] = store.Welcome("expert");
        return PageView(page,store.Content("access:"));
    }

    [Authorize(Roles = "admin")]
    [HttpPost]
    public IActionResult SaveUser(int id, string? name, string? email, string? role, string? status, string? password)
    {
        name = name?.Trim();
        email = email?.Trim();
        if (id < 0 || id == UserId || name is null || name.Length is < 2 or > 80
            || email is null || email.Length > 255 || !new EmailAddressAttribute().IsValid(email)
            || role is not ("job_seeker" or "employer" or "expert" or "admin")
            || status is not ("active" or "suspended")
            || (id == 0 && (password is null || password.Length is < 8 or > 128)))
            return Users("Check the user details. You can’t edit your own account here.");

        try
        {
            var created = id == 0 ? accounts.Register(email, name, password!, null, role, status == "active") : null;
            var saved = id == 0 ? created is not null : accounts.Edit(id, email, name, role, status == "active");
            AuditSuccess(saved,id==0?"user.create":"user.update","user",(created?.Id??id).ToString(),
                "Account role "+role+"; status "+status+".");
            return Users(saved ? "User saved." : "User unavailable or email already in use.");
        }
        catch (SqlException error) when (error.Number is 2601 or 2627)
        {
            return Users("An account already uses this email.");
        }
    }

    [Authorize(Roles = "admin")]
    [HttpPost]
    public IActionResult ChangeStatus(int id, bool active)
    {
        if (id == UserId) { audit.TryAppend(UserId,"admin","user.status","user",id.ToString(),"Self status change blocked.",outcome:"failed"); return Users("You can’t change your own account status here."); }
        return Users(AuditSuccess(accounts.SetActive(id, active),"user.status","user",id.ToString(),
            active?"Account activated.":"Account suspended.") ? "Account status updated." : "User unavailable.");
    }

    [Authorize(Roles = "admin")]
    [HttpPost]
    public IActionResult Delete(int id)
    {
        if (id == UserId) { audit.TryAppend(UserId,"admin","user.delete","user",id.ToString(),"Self deletion blocked.",outcome:"failed"); return Users("You can’t delete your own account here."); }
        try
        {
            return Users(AuditSuccess(accounts.Delete(id),"user.delete","user",id.ToString(),"Account deleted.") ? "Account deleted." : "User unavailable.");
        }
        catch (SqlException error) when (error.Number == 547)
        {
            return Users("This account has linked records and can be suspended instead.");
        }
    }

    private IActionResult Users(string message)
    {
        TempData["PageMessage"] = message;
        return RedirectToAction(nameof(Users));
    }
}
