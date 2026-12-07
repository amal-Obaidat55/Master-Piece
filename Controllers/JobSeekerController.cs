using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SpeakUp.Ai;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

[Route("Job seeker")]
public partial class JobSeekerController(JobStore jobs, AdminStore admin, EmployerStore employer, JobSeekerStore seeker,
    Accounts accounts, PracticeAi ai, EmployerResearchService employerResearch) : SiteController
{
    [HttpGet("")]
    public IActionResult Index() => RedirectToAction(nameof(Page), new { page = "index" });

    [HttpGet("{page:regex(^[[a-z0-9-]]+$)}.html")]
    public async Task<IActionResult> Page(string page, string? job, int? interview, int? analysis, int? application, string? scope = null)
    {
        if (page is "find-experts" or "expert-profile" or "book-a-session")
            return LocalRedirect($"/Expert/{page}.html{Request.QueryString}");
        if (page=="report" && interview is int id && User.IsInRole("admin"))
            return RedirectToAction(nameof(AdminController.InterviewReport), "Admin", new { interview = id });
        if (page=="index")
        {
            Response.Headers.CacheControl = "private, no-store";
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
            "ai-training-plan" => TrainingPage(interview, scope == "independent"),
            "cv-analyzer" => CvPage(analysis,job,application),
            "cv-history" => PageView(page,seeker.Analyses(UserId)),
            "interview-setup" => Setup(interview, analysis, application),
            "interview-room" => await Room(interview),
            "report" => Report(interview),
            "find-jobs" => JobsPage(page, false),
            "saved-jobs" => JobsPage(page, true),
            "job-details" => JobDetails(page, job),
            "interview-management" => PageView(page, employer.Interviews(UserId, forCandidate: true)),
            "notifications" => PageView(page, admin.Notifications(UserId, int.MaxValue)),
            "my-applications" or "job-history" => PageView(page, jobs.CandidateApplications(UserId)),
            "application-details" => ApplicationDetails(application),
            _ => PageView(page)
        };
    }

    private IActionResult Dashboard()
    {
        ViewData["Welcome"] = admin.Welcome("job_seeker");
        var journey = seeker.Journey(UserId);
        ViewData["Journey"] = journey;
        var practice = seeker.Interviews(UserId);
        var training = journey.InterviewId is int plan ? seeker.Training(UserId, plan) : [];
        var now = DateTime.UtcNow;
        var today = TrainingSchedule.CalendarDate(DateTimeOffset.UtcNow);
        ViewData["TodayActions"] = CandidateToday.Build(today, now, employer.Interviews(UserId, forCandidate: true),
            jobs.CandidateFollowUps(UserId, today.AddDays(3)), training, practice);
        var recent = seeker.RecentPracticeReports(UserId);
        var latest = recent.Count > 0 ? admin.Report(recent[0].Id, UserId) : null;
        if (latest is not null && PracticeComparison.Prior(recent) is { } prior &&
            admin.Report(prior.Id, UserId) is { } previous)
            ViewData["PracticeComparison"] = PracticeComparison.Create(prior, recent[0], previous, latest,
                journey.InterviewId == recent[0].Id ? training : seeker.Training(UserId, recent[0].Id));
        return PageView("dashboard", new SeekerDashboard(seeker.Profile(UserId), practice,
            seeker.Scores(UserId), seeker.Analyses(UserId).FirstOrDefault(),
            latest is null ? null : PracticeComparison.CompleteStarCoverage(latest), latest?.Communication?.Language.Level));
    }

    private IActionResult JobsPage(string page, bool savedOnly)
    {
        var listings = jobs.FindJobs(UserId, savedOnly);
        if (!admin.Settings("platform").On("seeker-matching", true))
            return PageView(page, listings);
        var resume = seeker.ReviewedCv(UserId) is int id ? seeker.ResumeText(UserId, id) : null;
        ViewData["HasMatchingCv"] = !string.IsNullOrWhiteSpace(resume);
        if (!string.IsNullOrWhiteSpace(resume))
        {
            var sessions = seeker.Interviews(UserId);
            foreach (var job in listings) job.Fit = PracticeAi.MatchJob(job, resume, sessions);
            listings = listings.OrderByDescending(job => job.Fit?.Score).ToList();
        }
        return PageView(page, listings);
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
        ViewData["Journey"] = seeker.Journey(UserId);
        if (details is not null && admin.Settings("platform").On("seeker-matching", true) &&
            seeker.ReviewedCv(UserId) is int cvId && seeker.ResumeText(UserId, cvId) is { } source)
            details.Fit = PracticeAi.MatchJob(details, source, seeker.Interviews(UserId));
        if (details?.IsOpen == true) jobs.RecordView(id);
        return details is null ? NotFound() : PageView(page, details);
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost("respond-hiring-interview")]
    public IActionResult RespondHiringInterview(int interview, string status, int? application)
    {
        if (status is not ("confirmed" or "declined")) return BadRequest();
        if (application is int applicationId && !employer.Interviews(UserId, forCandidate: true, application).Any(item => item.Id == interview))
            return NotFound();
        TempData["PageMessage"] = employer.ChangeInterview(UserId, interview, status, forCandidate: true)
            ? "Interview response saved." : "This invitation is no longer available.";
        if (application is int ownerApplication) return LocalRedirect(CandidateApplication.Link(ownerApplication) + $"#hiring-interview-{interview}");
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
        var journey = seeker.Journey(UserId);
        if (!journey.Unlocked)
        {
            TempData["PageMessage"] = "Finish your preparation journey before applying.";
            return LocalRedirect("/Job%20seeker/" + journey.NextPage);
        }
        if (jobs.Apply(UserId, job) is int application)
        {
            TempData["PageMessage"] = "Application submitted.";
            return LocalRedirect(CandidateApplication.Link(application));
        }
        journey = seeker.Journey(UserId);
        if (!journey.Unlocked)
        {
            TempData["PageMessage"] = "Finish your preparation journey before applying.";
            return LocalRedirect("/Job%20seeker/" + journey.NextPage);
        }
        TempData["PageMessage"] = "This job is closed or you already applied.";
        return RedirectToAction(nameof(Page), new { page = "job-details", job });
    }
}
