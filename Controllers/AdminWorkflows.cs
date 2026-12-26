using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

public partial class AdminController
{
    private static readonly string[] OptionTypes = ["interview_type","level","difficulty","language"];
    private static readonly string[] InterviewStatuses = ["scheduled","in_progress","processing","completed","cancelled","failed"];

    private IActionResult Back(string page, string message, string? fragment = null)
    {
        TempData["PageMessage"] = message;
        return RedirectToAction(page, null, null, fragment);
    }

    // A record that has just been created has no ID yet at this point.
    private static string Target(int id) => id == 0 ? "new" : id.ToString();

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool SafeLink(string? value) => value is null ||
        (value.Length <= 1000 && !value.Any(char.IsControl) && !value.Contains('\\') &&
         !value.StartsWith("//") && !value.StartsWith("../") &&
         !value.Split('/', '?', '#')[0].Contains(':') && !value.Contains('%'));

    [HttpPost]
    public IActionResult SaveInterview(int id,string status)
        => Back(nameof(Interviews), AuditSuccess(id>0 && InterviewStatuses.Contains(status) && store.SaveInterview(id,status),"interview.status","interview",id.ToString(),"Interview status changed.")
            ? "Interview updated." : "Select an available interview and status.");

    [HttpPost]
    public IActionResult Regenerate(int id)
        => Back(nameof(Interviews),AuditSuccess(id>0 && store.RegenerateReport(id),"interview.report","interview",id.ToString(),"Standard report rebuilt.")
            ? "Report rebuilt from the saved answers." : "This action requires a completed interview with saved answers and a standard report.");

    [HttpPost]
    public IActionResult SaveOption(int id,string kind,string? name,string? description,int sortOrder,bool active,string? code,string? dir,bool overview)
    {
        var fragment = kind switch { "interview_type"=>"interviewTypes", "level"=>"levels", "difficulty"=>"difficulties", _=>"languages" };
        var page = overview ? nameof(Dashboard) : nameof(Options);
        var tab = "options/" + fragment;
        name = Clean(name);
        description = Clean(description);
        code = Clean(code)?.ToLowerInvariant();
        if (!ModelState.IsValid || id<0 || !OptionTypes.Contains(kind) || name is null || name.Length>60
            || description?.Length>500 || sortOrder<0 || (kind=="language" &&
                (code is null || !Regex.IsMatch(code,@"^[a-z]{2,3}(-[a-z0-9]{2,8})*$") || code.Length>20 || dir is not ("ltr" or "rtl"))))
            return Back(page,"Check the option details.",tab);
        var value=kind=="language" ? code! : Regex.Replace(name.ToLowerInvariant(),@"[^a-z0-9]+","_").Trim('_');
        if (value.Length==0) value=Guid.NewGuid().ToString("N");
        if (id > 0 && kind != "language" && store.Options().FirstOrDefault(option => option.Id == id && option.Type == kind) is { } original)
            value = original.Value;
        if (active && ((kind == "interview_type" && !PracticeDefaults.SupportsInterviewType(value)) ||
            (kind == "language" && value is not ("en" or "ar"))))
            return Back(page,"Practice AI and voice currently support General, Technical, Behavioral and Job-specific interviews in English or Arabic. Choose a supported option or leave this one inactive.",tab);
        try
        {
            return Back(page,AuditSuccess(store.SaveOption(id,kind,value,name,description,sortOrder,active,dir),"option.save",kind,Target(id),active?"Interview option activated or updated.":"Interview option deactivated or updated.")
                ? "Option saved." : "Option unavailable.",tab);
        }
        catch (SqlException error) when (error.Number is 2601 or 2627)
        {
            return Back(page,"An option already uses that name or code.",tab);
        }
    }

    [HttpPost]
    public IActionResult SaveQuestion(int id,string? text,string? hint,string? typeId,string? levelId,
        string? difficultyId,string? languageId,int? timeLimitSec,string? tags,string? idealAnswer,bool active)
    {
        text=Clean(text);
        if (!ModelState.IsValid || id<0 || text is null || text.Length>4000 || hint?.Length>300 ||
            tags?.Length>300 || idealAnswer?.Length>8000 || timeLimitSec is <0 or >3600)
            return Back(nameof(Questions),"Check the question details.");
        var options=store.Options();
        bool Valid(string kind,string? value) => options.Any(x=>x.Type==kind && x.Value==value);
        if (!Valid("interview_type",typeId) || (levelId is not null && !Valid("level",levelId)) ||
            (difficultyId is not null && !Valid("difficulty",difficultyId)) || (languageId is not null && !Valid("language",languageId)))
            return Back(nameof(Questions),"Choose options from the question bank.");
        var item=new AdminQuestion(id,text,null,typeId,difficultyId,active,hint,levelId,languageId,timeLimitSec,tags,idealAnswer);
        return Back(nameof(Questions),AuditSuccess(store.SaveQuestion(item,UserId),"question.save","question",Target(id),"Question bank item saved.") ? "Question saved." : "Question unavailable.");
    }

    [HttpPost]
    public IActionResult SavePrompt(string mode)
    {
        var values = FormValues(["agent-prompt","prompt-role","prompt-level","prompt-type","prompt-language","prompt-count","prompt-difficulty"]);
        if (Clean(values.GetValueOrDefault("agent-prompt")) is not string prompt || prompt.Length>12000)
            return Back(nameof(Questions),"Enter a prompt of up to 12,000 characters.");
        if (!int.TryParse(values["prompt-count"], out var previewCount) ||
            previewCount is < PracticeDefaults.MinimumQuestions or > PracticeDefaults.MaximumQuestions)
            return Back(nameof(Questions),"Choose a preview count from 5 to 40.");
        if (mode=="preview")
        {
            store.SetSettings($"prompt-preview:{UserId}",values,UserId);
            TempData["PageMessage"]="Preview loaded from the saved question bank.";
            return RedirectToAction(nameof(Questions), new { preview = true });
        }
        if (mode is not ("draft" or "publish")) return BadRequest();
        store.SetSettings("prompt",values,UserId);
        if (mode == "publish") store.SetSettings("prompt-live", values, UserId);
        audit.TryAppend(UserId,"admin",mode=="publish"?"prompt.publish":"prompt.draft","prompt","platform","Interview guidance changed.");
        return Back(nameof(Questions), mode == "publish" ? "Prompt published for new practice interviews." : "Prompt draft saved.");
    }

    [HttpPost]
    public IActionResult SaveCriterion(int id,string? name,string? description,decimal weight,bool active,bool overview)
    {
        var page=nameof(Score);
        string? fragment=null;
        name=Clean(name);
        if (!ModelState.IsValid || name is null || name.Length>100 || description?.Length>500 || weight is <0 or >100)
            return Back(page,"Check the criterion and weight.",fragment);
        try
        {
            return Back(page,AuditSuccess(store.SaveDraftCriterion(new AdminCriterion(id,name,description,weight,active),UserId),"rubric.draft","criterion",Target(id),"Rubric draft criterion saved.")
                ? "Criterion saved to the draft. Publish the rubric to apply it." : "Criterion unavailable or duplicate.",fragment);
        }
        catch (SqlException error) when (error.Number is 2601 or 2627)
        {
            return Back(page,"A criterion already uses that name.",fragment);
        }
    }

    [HttpPost]
    public IActionResult Rubric(string mode)
    {
        var criteria=store.DraftCriteria();
        if (mode is not ("draft" or "publish") || criteria.Count==0) return Back(nameof(Score),"No rubric to save.");
        var values=new Dictionary<string,string> { ["applied"]=Request.Form.ContainsKey("applied") ? "on" : "" };
        var proposed=new List<AdminCriterion>();
        foreach (var item in criteria)
        {
            if (!decimal.TryParse(Request.Form["weight-"+item.Id],CultureInfo.InvariantCulture,out var weight) || weight is <0 or >100)
                return Back(nameof(Score),"Each weight must be between 0 and 100.");
            var active=Request.Form.ContainsKey("active-"+item.Id);
            values["weight-"+item.Id]=weight.ToString(CultureInfo.InvariantCulture);
            values["active-"+item.Id]=active ? "on" : "";
            proposed.Add(item with { Weight=weight,Active=active });
        }
        if (mode=="publish")
        {
            if (proposed.Where(item=>item.Active).Sum(item=>item.Weight)!=100)
                return Back(nameof(Score),"Active weights must add up to 100%.");
            try { store.PublishRubric(proposed,UserId,values["applied"]=="on"); audit.TryAppend(UserId,"admin","rubric.publish","rubric","live","Rubric published."); }
            catch (InvalidOperationException error) { return Back(nameof(Score),error.Message); }
            catch (SqlException error) when (error.Number is 2601 or 2627)
            { return Back(nameof(Score),"A live criterion already uses that name. Refresh and review the draft."); }
        }
        else { store.SetSettings("rubric-draft",values,UserId); audit.TryAppend(UserId,"admin","rubric.draft","rubric","draft","Rubric draft settings saved."); }
        return Back(nameof(Score),mode=="draft" ? "Rubric draft saved." : "Rubric published.");
    }

    [HttpPost]
    public IActionResult CancelSchedule(string kind,int id,bool overview)
        => Back(overview ? nameof(Dashboard) : nameof(Schedules),AuditSuccess(id>0 && store.CancelSchedule(kind,id),"schedule.cancel",kind,id.ToString(),"Schedule cancelled.")
            ? "Schedule cancelled." : "This schedule can no longer be cancelled.",overview ? "schedules" : null);

    [HttpPost]
    public IActionResult ReviewDocument(string kind,int id,string status)
        => Back(nameof(Cv), AuditSuccess(id>0 && (kind is "cv" or "job") && (status is "Pending" or "Reviewed" or "Flagged")
            && store.ReviewDocument(kind,id,status),"document.review",kind,id.ToString(),"Review status set to "+status+".") ? "Review status updated." :
            "Document unavailable. A flagged job must be marked Reviewed before it can appear again.");

    [HttpGet]
    public IActionResult ExportReview()
    {
        var text=new StringBuilder("Document,Owner,Type,Uploaded,Review status\r\n");
        foreach(var item in store.Documents())
            text.AppendLine(string.Join(",",new[]{item.Title,item.Owner,item.Type,item.Uploaded.ToString("yyyy-MM-dd"),item.Status}.Select(CsvCell)));
        audit.TryAppend(UserId,"admin","document.export","review_queue","all","Review queue exported.");
        return File(Encoding.UTF8.GetBytes(text.ToString()),"text/csv","review-queue.csv");
    }

    private static string CsvCell(string value)
    {
        if (value.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@') value="'"+value;
        return "\"" + value.Replace("\"","\"\"") + "\"";
    }

    [HttpGet]
    public IActionResult DownloadDocument(int id)
    {
        var document=store.Documents().FirstOrDefault(item=>item.Id==id && item.Kind=="cv");
        if (document is null) return NotFound();
        audit.TryAppend(UserId,"admin","document.download","cv",id.ToString(),"CV download requested.");
        var file=document.FileUrl;
        if (file is not null && file.StartsWith("/uploads/",StringComparison.Ordinal) &&
            file.IndexOfAny(['\\','?','#','%'])<0)
        {
            var uploads=Path.GetFullPath(Path.Combine(environment.WebRootPath,"uploads"))+Path.DirectorySeparatorChar;
            var path=Path.GetFullPath(Path.Combine(environment.WebRootPath,file.TrimStart('/')));
            if (path.StartsWith(uploads,StringComparison.OrdinalIgnoreCase) && System.IO.File.Exists(path))
                return PhysicalFile(path,"application/octet-stream",Path.GetFileName(document.Title));
        }
        return document.Text is null ? NotFound() :
            File(Encoding.UTF8.GetBytes(document.Text),"text/plain",Path.GetFileNameWithoutExtension(document.Title)+".txt");
    }

    [HttpPost]
    public IActionResult SaveContent(string kind,int id,string? title,string? body,int sortOrder,bool active,string? href,string? type)
    {
        var (prefix,tab)=kind switch
        {
            "faq"=>("faq:","content/faq"), "announcement"=>("announcement:","content/announcements"),
            "job_description"=>("job-description:","cvs/jobDescriptions"), _=>("","overview")
        };
        title=Clean(title);
        body=kind=="announcement" ? title : Clean(body);
        href=Clean(href);
        if (prefix=="" || id<0 || title is null || title.Length>200 || body is null || body.Length>12000 ||
            sortOrder<0 || !SafeLink(href) || (kind=="announcement" && type is not ("info" or "warning")))
            return Back(nameof(Dashboard),"Check the content fields and use a local link.",tab);
        var item=new AdminContent(id,prefix+Guid.NewGuid().ToString("N"),title,body,active,sortOrder,href,type);
        return Back(nameof(Dashboard),AuditSuccess(store.SaveContent(item,prefix,UserId),"content.save",kind,Target(id),"Site content saved.") ? "Content saved." : "Content unavailable.",tab);
    }

    [HttpPost]
    public IActionResult Broadcast(string? message,string? href,string audience)
    {
        message=Clean(message);
        href=Clean(href);
        if (message is null || message.Length>240 || !SafeLink(href) || audience is not ("all" or "admins"))
            return Back(nameof(Dashboard),"Enter a message and an optional local link.","content/broadcast");
        var count=store.Broadcast(message,href,audience=="admins");
        audit.TryAppend(UserId,"admin","content.broadcast","audience",audience,$"Notification created for {count} accounts.");
        return Back(nameof(Dashboard),$"Notification sent to {count} account(s).","content/broadcast");
    }

    [HttpPost]
    public IActionResult RemoveItem(string kind,int id,string? tab,bool overview)
    {
        var (page,fragment)=kind switch
        {
            "interview"=>(nameof(Interviews),(string?)null),"option" when overview=>(nameof(Dashboard),"options/"+OptionTab(tab)),
            "option"=>(nameof(Options),"options/"+OptionTab(tab)), "question"=>(nameof(Questions),null),
            "criterion"=>(nameof(Score),null),
            "resume"=>(nameof(Dashboard),"cvs/cvs"),"faq"=>(nameof(Dashboard),"content/faq"),"announcement"=>(nameof(Dashboard),"content/announcements"),
            "job_description"=>(nameof(Dashboard),"cvs/jobDescriptions"),_=>(nameof(Dashboard),null)
        };
        try
        {
            var removed=id!=0 && kind switch
            {
                "interview" when id>0=>store.DeleteInterview(id),"option" when id>0=>store.DeleteOption(id),"question" when id>0=>store.DeleteQuestion(id),
                "criterion"=>store.DeleteDraftCriterion(id,UserId),"resume" when id>0=>store.DeleteResume(id),"faq" when id>0=>store.DeleteContent(id,"faq:"),
                "announcement" when id>0=>store.DeleteContent(id,"announcement:"),"job_description" when id>0=>store.DeleteContent(id,"job-description:"),
                _=>false
            };
            return Back(page,AuditSuccess(removed,"record.remove",kind,id.ToString(),"Record removed.") ? "Record removed from the list." : "Record unavailable.",fragment);
        }
        catch (SqlException error) when (error.Number==547)
        {
            return Back(page,"This record is linked to other data and cannot be deleted.",fragment);
        }
    }

    private static string OptionTab(string? tab) => tab is "levels" or "difficulties" or "languages" ? tab : "interviewTypes";
    private Dictionary<string,string> FormValues(IEnumerable<string> keys) => keys.ToDictionary(key=>key,key=>Request.Form[key].ToString().Trim());

    [HttpPost]
    public IActionResult SaveSettings(string scope)
    {
        var (page,fragment,keys)=scope switch
        {
            "general"=>(nameof(Settings),"general",new[] {"siteName","supportEmail","registrationOpen","maintenanceMode","cvMaxMB","cvExtensions",
                "jdMaxChars","questionsMin","questionsMax","durationMin2","durationMax","durationStep","typeId","levelId","difficultyId"}),
            "platform"=>(nameof(Settings),"platform-access",new[] {"seeker-practice","seeker-cv","seeker-matching",
                "employer-matching","seeker-bookings","expert-bookings","default-language","question-count","fallback-bank","default-theme","support-email"}),
            "cv"=>(nameof(Cv),null,new[] {"cv-skills","cv-ats","cv-keywords","cv-suggestions","cv-tone","allow-pdf","allow-docx","require-review","file-limit"}),
            "schedule"=>(nameof(Schedules),null,new[] {"session-length","max-sessions","allow-reschedule","reminder","booking-window","cancel-window","pause-bookings"}),
            _=>(nameof(Dashboard),null,Array.Empty<string>())
        };
        if (keys.Length==0) return BadRequest();
        var values=FormValues(keys);
        if (values.Values.Any(value=>value.Length>255) || scope=="general" && !ValidGeneral(values))
            return Back(page,"Check the settings and limits.",fragment);
        if (scope=="platform" && !ValidPlatform(values, new PracticeDefaults(store.Settings("general"), new(), new()), store.Options()))
            return Back(page,"Check the interview defaults, appearance and support email.",fragment);
        if (scope == "general")
        {
            var previous = store.Settings(scope);
            string[] retained = ["questionCount", "durationMin", "languageId", "supportEmail"];
            foreach (var key in retained)
                if (previous.TryGet(key, out var value) && value is not null) values[key] = value;
        }
        store.SetSettings(scope,values,UserId);
        audit.TryAppend(UserId,"admin","settings.save","settings",scope,"Platform settings saved.");
        return Back(page,"Settings saved.",fragment);
    }

    private static bool ValidPlatform(IReadOnlyDictionary<string,string> settings, PracticeDefaults limits, IEnumerable<AdminOption> options) =>
        settings["default-language"] is "Match user's language" or "English" or "Arabic" &&
        int.TryParse(settings["question-count"], out var count) && count >= limits.MinQuestions && count <= limits.MaxQuestions &&
        (settings["fallback-bank"] == "" || options.Any(option => PracticeDefaults.IsBankCategory(option) && option.Value == settings["fallback-bank"])) &&
        settings["default-theme"] is "Follow device" or "Light" or "Dark" &&
        (settings["support-email"] == "" || new EmailAddressAttribute().IsValid(settings["support-email"]));

    private static bool ValidGeneral(Dictionary<string,string> values)
    {
        bool InRange(string key,int min,int max) => int.TryParse(values[key],out int n) && n>=min && n<=max;
        return (values["supportEmail"]=="" || new EmailAddressAttribute().IsValid(values["supportEmail"])) &&
            values["siteName"] is { Length: > 0 and <= 40 } && CvAnalysisPolicy.ValidExtensions(values["cvExtensions"]) &&
            InRange("cvMaxMB",1,50) && InRange("jdMaxChars",500,8000) &&
            InRange("questionsMin",PracticeDefaults.MinimumQuestions,PracticeDefaults.MaximumQuestions) &&
            InRange("questionsMax",int.Parse(values["questionsMin"]),PracticeDefaults.MaximumQuestions) &&
            InRange("durationMin2",1,240) && InRange("durationMax",int.Parse(values["durationMin2"]),240) &&
            InRange("durationStep",1,240);
    }

    [HttpPost]
    public IActionResult PageAccess(string? path,bool enabled,string? reason)
    {
        path = Clean(path) is string requested ? LegacyRoutes.AccessKey(requested) : null;
        reason=Clean(reason);
        if (path is null || !Regex.IsMatch(path,@"^/(job seeker|employer|expert)/[a-z0-9-]+\.html$") ||
            path.Length>93 || (!enabled && (path is "/job seeker/auth.html" or "/job seeker/index.html" || reason is null || reason.Length>400)))
            return Back(nameof(SiteContent),"Select a workspace page and enter a reason.");
        store.SetContent("admin","access:"+path,path,enabled ? "" : reason!,!enabled,UserId);
        audit.TryAppend(UserId,"admin","page.access","workspace_page",path,enabled?"Page access restored.":"Page disabled.");
        return Back(nameof(SiteContent),enabled ? "Page access restored." : "Page disabled.");
    }

    [HttpPost]
    public IActionResult WorkspaceCopy(string mode,string? seeker,string? employer,string? expert)
    {
        var copy = new Dictionary<string,string> {
            ["job_seeker"]=Clean(seeker) ?? "",["employer"]=Clean(employer) ?? "",["expert"]=Clean(expert) ?? ""
        };
        if (mode is not ("draft" or "publish") || copy.Values.Any(text=>text.Length>200))
            return Back(nameof(SiteContent),"Use up to 200 characters per welcome message.");
        store.SaveWelcome(copy,UserId,mode=="publish");
        audit.TryAppend(UserId,"admin",mode=="publish"?"welcome.publish":"welcome.draft","workspace_copy","all","Workspace welcome copy saved.");
        return Back(nameof(SiteContent),mode=="publish" ? "Workspace copy published." : "Workspace copy draft saved.");
    }

    [HttpPost]
    public IActionResult ReadNotifications(string? page)
    {
        store.MarkRead(UserId);
        return RedirectToAction(LegacyRoutes.AdminAction(page) ?? nameof(Dashboard));
    }
}
