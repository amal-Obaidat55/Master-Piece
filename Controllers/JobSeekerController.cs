using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

[Route("Job seeker")]
public partial class JobSeekerController(JobStore jobs, AdminStore admin, EmployerStore employer, JobSeekerStore seeker, Accounts accounts) : SiteController
{
    [HttpGet("")]
    public IActionResult Index() => RedirectToAction(nameof(Page), new { page = "index" });

    [HttpGet("{page:regex(^[[a-z0-9-]]+$)}.html")]
    public IActionResult Page(string page, string? job, int? interview, int? analysis)
    {
        if (page is "find-experts" or "expert-profile" or "book-a-session")
            return LocalRedirect($"/Expert/{page}.html{Request.QueryString}");
        if (page=="report" && interview is int id && User.IsInRole("admin"))
        {
            if (UserId==0) return Challenge();
            var report=admin.Report(id,User.IsInRole("admin") ? null : UserId);
            return report is null ? NotFound() : PageView(page,report);
        }
        if (page=="index")
        {
            ViewData["Faq"]=admin.Content("faq:").Where(item=>item.Published).ToArray();
            return PageView(page);
        }
        if (page=="404") return PageView(page);
        if (!User.IsInRole("job_seeker")) return UserId == 0 ? Challenge() : Forbid();
        seeker.Reminders(UserId);
        return page switch
        {
            "dashboard" => Dashboard(),
            "history" => PageView(page,seeker.Interviews(UserId)),
            "profile" => PageView(page,seeker.Profile(UserId)),
            "ai-training-plan" => PageView(page,seeker.Training(UserId)),
            "cv-analyzer" => CvPage(analysis,job),
            "interview-setup" => Setup(interview, analysis),
            "interview-room" => Room(interview),
            "report" => Report(interview),
            "find-jobs" => PageView(page, jobs.FindJobs(UserId)),
            "saved-jobs" => PageView(page, jobs.FindJobs(UserId, savedOnly: true)),
            "job-details" => JobDetails(page, job),
            "interview-management" => PageView(page, employer.Interviews(UserId, forCandidate: true)),
            "notifications" => PageView(page, admin.Notifications(UserId, int.MaxValue)),
            "my-applications" or "job-history" => PageView(page, jobs.CandidateApplications(UserId)),
            _ => PageView(page)
        };
    }

    private IActionResult Dashboard()
    {
        ViewData["Welcome"] = admin.Welcome("job_seeker");
        return PageView("dashboard", new SeekerDashboard(seeker.Profile(UserId), seeker.Interviews(UserId),
            seeker.Scores(UserId), seeker.Analyses(UserId).FirstOrDefault()));
    }

    private IActionResult Go(string page, string? message = null, int? interview = null)
    {
        if (message is not null) TempData["PageMessage"] = message;
        return RedirectToAction(nameof(Page),new { page,interview });
    }

    private IActionResult JobDetails(string page, string? job)
    {
        if (!int.TryParse(job, out var id)) return RedirectToAction(nameof(Page), new { page = "find-jobs" });
        var details = jobs.FindJob(UserId, id);
        if (details?.IsOpen == true) jobs.RecordView(id);
        return details is null ? NotFound() : PageView(page, details);
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost("respond-hiring-interview")]
    public IActionResult RespondHiringInterview(int interview, string status)
    {
        if (status is not ("confirmed" or "declined")) return BadRequest();
        TempData["PageMessage"] = employer.ChangeInterview(UserId, interview, status, forCandidate: true)
            ? "Interview response saved." : "This invitation is no longer available.";
        return RedirectToAction(nameof(Page), new { page = "interview-management" });
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost("save-job")]
    public IActionResult SaveJob(int job, bool save, string page)
    {
        jobs.ChangeSaved(UserId, job, save);
        TempData["PageMessage"] = save ? "Job saved." : "Job removed from saved jobs.";
        return page switch
        {
            "job-details" => RedirectToAction(nameof(Page), new { page, job }),
            "saved-jobs" => RedirectToAction(nameof(Page), new { page }),
            _ => RedirectToAction(nameof(Page), new { page = "find-jobs" })
        };
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost("apply-job")]
    public IActionResult Apply(int job)
    {
        TempData["PageMessage"] = jobs.Apply(UserId, job) ? "Application submitted." : "This job is closed or you already applied.";
        return RedirectToAction(nameof(Page), new { page = "job-details", job });
    }
}
