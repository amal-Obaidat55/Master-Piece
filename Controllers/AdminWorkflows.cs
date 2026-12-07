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
        return LocalRedirect("/Admin/" + page + ".html" + (fragment is null ? "" : "#" + fragment));
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool SafeLink(string? value) => value is null ||
        (value.Length <= 1000 && !value.Any(char.IsControl) && !value.Contains('\\') &&
         !value.StartsWith("//") && !value.StartsWith("../") &&
         !value.Split('/', '?', '#')[0].Contains(':') && !value.Contains('%'));

    [HttpPost("save-interview")]
    public IActionResult SaveInterview(int id,string status)
        => Back("admin-interviews", id>0 && InterviewStatuses.Contains(status) && store.SaveInterview(id,status)
            ? "Interview updated." : "Select an available interview and status.");

    [HttpPost("regenerate-report")]
    public IActionResult Regenerate(int id)
        => Back("admin-interviews",id>0 && store.RegenerateReport(id)
            ? "Report rebuilt from the saved answers." : "This action requires a completed interview with saved answers and a standard report.");

    [HttpPost("save-option")]
    public IActionResult SaveOption(int id,string kind,string? name,string? description,int sortOrder,bool active,string? code,string? dir,bool overview)
    {
        var fragment = kind switch { "interview_type"=>"interviewTypes", "level"=>"levels", "difficulty"=>"difficulties", _=>"languages" };
        var page = overview ? "admin" : "admin-options";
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
        try
        {
            return Back(page,store.SaveOption(id,kind,value,name,description,sortOrder,active,dir)
                ? "Option saved." : "Option unavailable.",tab);
        }
        catch (SqlException error) when (error.Number is 2601 or 2627)
        {
            return Back(page,"An option already uses that name or code.",tab);
        }
    }

    [HttpPost("save-question")]
    public IActionResult SaveQuestion(int id,string? text,string? hint,string? typeId,string? levelId,
        string? difficultyId,string? languageId,int? timeLimitSec,string? tags,string? idealAnswer,bool active)
    {
        text=Clean(text);
        if (!ModelState.IsValid || id<0 || text is null || text.Length>4000 || hint?.Length>300 ||
            tags?.Length>300 || idealAnswer?.Length>8000 || timeLimitSec is <0 or >3600)
            return Back("admin-questions","Check the question details.");
        var options=store.Options();
        bool Valid(string kind,string? value) => options.Any(x=>x.Type==kind && x.Value==value);
        if (!Valid("interview_type",typeId) || (levelId is not null && !Valid("level",levelId)) ||
            (difficultyId is not null && !Valid("difficulty",difficultyId)) || (languageId is not null && !Valid("language",languageId)))
            return Back("admin-questions","Choose options from the question bank.");
        var item=new AdminQuestion(id,text,null,typeId,difficultyId,active,hint,levelId,languageId,timeLimitSec,tags,idealAnswer);
        return Back("admin-questions",store.SaveQuestion(item,UserId) ? "Question saved." : "Question unavailable.");
    }

    [HttpPost("prompt")]
    public IActionResult SavePrompt(string mode)
    {
        var values = FormValues(["agent-prompt","prompt-role","prompt-level","prompt-type","prompt-language","prompt-count","prompt-difficulty"]);
        if (Clean(values.GetValueOrDefault("agent-prompt")) is not string prompt || prompt.Length>12000)
            return Back("admin-questions","Enter a prompt of up to 12,000 characters.");
        if (!int.TryParse(values["prompt-count"], out var previewCount) ||
            previewCount is < PracticeDefaults.MinimumQuestions or > PracticeDefaults.MaximumQuestions)
            return Back("admin-questions","Choose a preview count from 5 to 40.");
        if (mode=="preview")
        {
            store.SetSettings($"prompt-preview:{UserId}",values,UserId);
            TempData["PageMessage"]="Preview loaded from the saved question bank.";
            return LocalRedirect("/Admin/admin-questions.html?preview=true");
        }
        if (mode is not ("draft" or "publish")) return BadRequest();
        store.SetSettings("prompt",values,UserId);
        if (mode == "publish") store.SetSettings("prompt-live", values, UserId);
        return Back("admin-questions", mode == "publish" ? "Prompt published for new practice interviews." : "Prompt draft saved.");
    }

    [HttpPost("save-criterion")]
    public IActionResult SaveCriterion(int id,string? name,string? description,decimal weight,bool active,bool overview)
    {
        var page=overview ? "admin" : "admin-score";
        var fragment=overview ? "criteria" : null;
        name=Clean(name);
        if (!ModelState.IsValid || id<0 || name is null || name.Length>100 || description?.Length>500 || weight is <0 or >100)
            return Back(page,"Check the criterion and weight.",fragment);
        try
        {
            return Back(page,store.SaveCriterion(new AdminCriterion(id,name,description,weight,active))
                ? "Criterion saved." : "Criterion unavailable.",fragment);
        }
        catch (SqlException error) when (error.Number is 2601 or 2627)
        {
            return Back(page,"A criterion already uses that name.",fragment);
        }
    }

    [HttpPost("rubric")]
    public IActionResult Rubric(string mode)
    {
        var criteria=store.Criteria();
        if (mode is not ("draft" or "publish") || criteria.Count==0) return Back("admin-score","No rubric to save.");
        var values=new Dictionary<string,string> { ["applied"]=Request.Form.ContainsKey("applied") ? "on" : "" };
        var proposed=new List<AdminCriterion>();
        foreach (var item in criteria)
        {
            if (!decimal.TryParse(Request.Form["weight-"+item.Id],CultureInfo.InvariantCulture,out var weight) || weight is <0 or >100)
                return Back("admin-score","Each weight must be between 0 and 100.");
            var active=Request.Form.ContainsKey("active-"+item.Id);
            values["weight-"+item.Id]=weight.ToString(CultureInfo.InvariantCulture);
            values["active-"+item.Id]=active ? "on" : "";
            proposed.Add(item with { Weight=weight,Active=active });
        }
        if (mode=="publish")
        {
            if (proposed.Where(item=>item.Active).Sum(item=>item.Weight)!=100)
                return Back("admin-score","Active weights must add up to 100%.");
            try { store.PublishRubric(proposed,UserId,values["applied"]=="on"); }
            catch (InvalidOperationException error) { return Back("admin-score",error.Message); }
        }
        store.SetSettings("rubric-draft",values,UserId);
        return Back("admin-score",mode=="draft" ? "Rubric draft saved." : "Rubric published.");
    }

    [HttpPost("cancel-schedule")]
    public IActionResult CancelSchedule(string kind,int id,bool overview)
        => Back(overview ? "admin" : "admin-schedules",id>0 && store.CancelSchedule(kind,id)
            ? "Schedule cancelled." : "This schedule can no longer be cancelled.",overview ? "schedules" : null);

    [HttpPost("review-document")]
    public IActionResult ReviewDocument(string kind,int id,string status)
        => Back("admin-cv", id>0 && (kind is "cv" or "job") && (status is "Pending" or "Reviewed" or "Flagged")
            && store.ReviewDocument(kind,id,status) ? "Review status updated." : "Document unavailable.");

    [HttpGet("export-review")]
    public IActionResult ExportReview()
    {
        var text=new StringBuilder("Document,Owner,Type,Uploaded,Review status\r\n");
        foreach(var item in store.Documents())
            text.AppendLine(string.Join(",",new[]{item.Title,item.Owner,item.Type,item.Uploaded.ToString("yyyy-MM-dd"),item.Status}.Select(CsvCell)));
        return File(Encoding.UTF8.GetBytes(text.ToString()),"text/csv","review-queue.csv");
    }

    private static string CsvCell(string value)
    {
        if (value.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@') value="'"+value;
        return "\"" + value.Replace("\"","\"\"") + "\"";
    }

    [HttpGet("document")]
    public IActionResult DownloadDocument(int id)
    {
        var document=store.Documents().FirstOrDefault(item=>item.Id==id && item.Kind=="cv");
        if (document is null) return NotFound();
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

    [HttpPost("save-content")]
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
            return Back("admin","Check the content fields and use a local link.",tab);
        var item=new AdminContent(id,prefix+Guid.NewGuid().ToString("N"),title,body,active,sortOrder,href,type);
        return Back("admin",store.SaveContent(item,prefix,UserId) ? "Content saved." : "Content unavailable.",tab);
    }

    [HttpPost("broadcast")]
    public IActionResult Broadcast(string? message,string? href,string audience)
    {
        message=Clean(message);
        href=Clean(href);
        if (message is null || message.Length>240 || !SafeLink(href) || audience is not ("all" or "admins"))
            return Back("admin","Enter a message and an optional local link.","content/broadcast");
        return Back("admin",$"Notification sent to {store.Broadcast(message,href,audience=="admins")} account(s).","content/broadcast");
    }

    [HttpPost("remove-item")]
    public IActionResult RemoveItem(string kind,int id,string? tab,bool overview)
    {
        var (page,fragment)=kind switch
        {
            "interview"=>("admin-interviews",(string?)null),"option" when overview=>("admin","options/"+OptionTab(tab)),
            "option"=>("admin-options","options/"+OptionTab(tab)), "question"=>("admin-questions",null),
            "criterion" when overview=>("admin","criteria"),"criterion"=>("admin-score",null),
            "resume"=>("admin","cvs/cvs"),"faq"=>("admin","content/faq"),"announcement"=>("admin","content/announcements"),
            "job_description"=>("admin","cvs/jobDescriptions"),_=>("admin",null)
        };
        try
        {
            var removed=id>0 && kind switch
            {
                "interview"=>store.DeleteInterview(id),"option"=>store.DeleteOption(id),"question"=>store.DeleteQuestion(id),
                "criterion"=>store.DeleteCriterion(id),"resume"=>store.DeleteResume(id),"faq"=>store.DeleteContent(id,"faq:"),
                "announcement"=>store.DeleteContent(id,"announcement:"),"job_description"=>store.DeleteContent(id,"job-description:"),
                _=>false
            };
            return Back(page,removed ? "Record removed from the list." : "Record unavailable.",fragment);
        }
        catch (SqlException error) when (error.Number==547)
        {
            return Back(page,"This record is linked to other data and cannot be deleted.",fragment);
        }
    }

    private static string OptionTab(string? tab) => tab is "levels" or "difficulties" or "languages" ? tab : "interviewTypes";
    private Dictionary<string,string> FormValues(IEnumerable<string> keys) => keys.ToDictionary(key=>key,key=>Request.Form[key].ToString().Trim());

    [HttpPost("save-settings")]
    public IActionResult SaveSettings(string scope)
    {
        var (page,fragment,keys)=scope switch
        {
            "general"=>("admin","settings",new[] {"siteName","supportEmail","registrationOpen","maintenanceMode","cvMaxMB","cvExtensions",
                "jdMaxChars","questionsMin","questionsMax","durationMin2","durationMax","durationStep","typeId","levelId","difficultyId"}),
            "platform"=>("admin-settings","platform-access",new[] {"seeker-practice","seeker-cv","seeker-matching",
                "employer-matching","seeker-bookings","expert-bookings","default-language","question-count","fallback-bank","default-theme","support-email"}),
            "cv"=>("admin-cv",null,new[] {"cv-skills","cv-ats","cv-keywords","cv-suggestions","cv-tone","allow-pdf","allow-docx","require-review","file-limit"}),
            "schedule"=>("admin-schedules",null,new[] {"session-length","max-sessions","allow-reschedule","reminder","booking-window","cancel-window","pause-bookings"}),
            _=>("admin",null,Array.Empty<string>())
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

    [HttpPost("page-access")]
    public IActionResult PageAccess(string? path,bool enabled,string? reason)
    {
        path=Clean(path)?.ToLowerInvariant();
        reason=Clean(reason);
        if (path is null || !Regex.IsMatch(path,@"^/(job seeker|employer|expert)/[a-z0-9-]+\.html$") ||
            path.Length>93 || (!enabled && (path is "/job seeker/auth.html" or "/job seeker/index.html" || reason is null || reason.Length>400)))
            return Back("admin-content","Select a workspace page and enter a reason.");
        store.SetContent("admin","access:"+path,path,enabled ? "" : reason!,!enabled,UserId);
        return Back("admin-content",enabled ? "Page access restored." : "Page disabled.");
    }

    [HttpPost("workspace-copy")]
    public IActionResult WorkspaceCopy(string mode,string? seeker,string? employer,string? expert)
    {
        var copy = new Dictionary<string,string> {
            ["job_seeker"]=Clean(seeker) ?? "",["employer"]=Clean(employer) ?? "",["expert"]=Clean(expert) ?? ""
        };
        if (mode is not ("draft" or "publish") || copy.Values.Any(text=>text.Length>200))
            return Back("admin-content","Use up to 200 characters per welcome message.");
        store.SaveWelcome(copy,UserId,mode=="publish");
        return Back("admin-content",mode=="publish" ? "Workspace copy published." : "Workspace copy draft saved.");
    }

    [HttpPost("read-notifications")]
    public IActionResult ReadNotifications(string? page)
    {
        store.MarkRead(UserId);
        return RedirectToAction(nameof(Page),new { page=page ?? "admin" });
    }
}
