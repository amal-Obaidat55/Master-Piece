using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SpeakUp.Ai;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

public partial class JobSeekerController(JobStore jobs, AdminStore admin, EmployerStore employer, JobSeekerStore seeker,
    Accounts accounts, PracticeAi ai, EmployerResearchService employerResearch) : SiteController
{
    [HttpGet]
    public IActionResult Index() => RedirectToAction("Index", "Home");

    [HttpGet]
    public IActionResult NotFoundPage() => PageView("404");

    public override void OnActionExecuting(Microsoft.AspNetCore.Mvc.Filters.ActionExecutingContext context)
    {
        if (HttpMethods.IsGet(Request.Method) && User.IsInRole("job_seeker") &&
            context.RouteData.Values["action"] is not (nameof(Index) or nameof(NotFoundPage) or nameof(Avatar)
                or nameof(PracticeRecording) or nameof(QuestionSpeech) or nameof(ExportProfile)
                or nameof(OptimizedCv) or nameof(ApplicationResume) or nameof(InterviewCoach)))
            seeker.Reminders(UserId, admin.Settings("schedule").On("reminder", true));
        base.OnActionExecuting(context);
    }

    [HttpGet, Authorize(Roles = "job_seeker")]
    public IActionResult History() => PageView("history", seeker.Interviews(UserId));

    [HttpGet, Authorize(Roles = "job_seeker")]
    public IActionResult Profile() => PageView("profile", seeker.Profile(UserId));

    [HttpGet, Authorize(Roles = "job_seeker")]
    public IActionResult AiTrainingPlan(int? interview, string? scope) => TrainingPage(interview, scope == "independent");

    [HttpGet, Authorize(Roles = "job_seeker")]
    public IActionResult CvAnalyzer(int? analysis, string? job, int? application) => CvPage(analysis, job, application);

    [HttpGet, Authorize(Roles = "job_seeker")]
    public IActionResult CvHistory() => PageView("cv-history", seeker.Analyses(UserId));

    [HttpGet, Authorize(Roles = "job_seeker")]
    public IActionResult InterviewSetup(int? interview, int? analysis, int? application) => Setup(interview, analysis, application);

    [HttpGet, Authorize(Roles = "job_seeker")]
    public Task<IActionResult> InterviewRoom(int? interview) => Room(interview);

    [HttpGet, Authorize(Roles = "job_seeker,admin")]
    public IActionResult Report(int? interview)
    {
        if (User.IsInRole("admin"))
            return interview.HasValue ? RedirectToAction(nameof(AdminController.InterviewReport), "Admin", new { interview }) : Forbid();
        return PracticeReport(interview);
    }

    [HttpGet, Authorize(Roles = "job_seeker")]
    public IActionResult FindJobs() => JobsPage("find-jobs", false);

    [HttpGet, Authorize(Roles = "job_seeker")]
    public IActionResult SavedJobs() => JobsPage("saved-jobs", true);

    [HttpGet, Authorize(Roles = "job_seeker")]
    public IActionResult InterviewManagement() => PageView("interview-management", employer.Interviews(UserId, forCandidate: true));

    [HttpGet, Authorize(Roles = "job_seeker")]
    public IActionResult Notifications() => PageView("notifications", admin.Notifications(UserId, int.MaxValue));

    [HttpGet, Authorize(Roles = "job_seeker")]
    public IActionResult MyApplications() => PageView("my-applications", jobs.CandidateApplications(UserId));

    [HttpGet, Authorize(Roles = "job_seeker")]
    public IActionResult JobHistory() => PageView("job-history", jobs.CandidateApplications(UserId));

    [HttpGet, Authorize(Roles = "job_seeker")]
    public IActionResult Dashboard()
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
        return RedirectToAction(page, new { interview });
    }

    [HttpGet, Authorize(Roles = "job_seeker")]
    public IActionResult JobDetails(string? job)
    {
        if (!int.TryParse(job, out var id)) return RedirectToAction(nameof(FindJobs));
        var details = jobs.FindJob(UserId, id);
        ViewData["Journey"] = seeker.Journey(UserId);
        if (details is not null && admin.Settings("platform").On("seeker-matching", true) &&
            seeker.ReviewedCv(UserId) is int cvId && seeker.ResumeText(UserId, cvId) is { } source)
            details.Fit = PracticeAi.MatchJob(details, source, seeker.Interviews(UserId));
        if (details?.IsOpen == true) jobs.RecordView(id);
        return details is null ? NotFound() : PageView("job-details", details);
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost]
    public IActionResult RespondHiringInterview(int interview, string status, int? application)
    {
        if (status is not ("confirmed" or "declined")) return BadRequest();
        if (application is int applicationId && !employer.Interviews(UserId, forCandidate: true, application).Any(item => item.Id == interview))
            return NotFound();
        TempData["PageMessage"] = employer.ChangeInterview(UserId, interview, status, forCandidate: true)
            ? "Interview response saved." : "This invitation is no longer available.";
        if (application is int ownerApplication) return LocalRedirect(CandidateApplication.Link(ownerApplication) + $"#hiring-interview-{interview}");
        return RedirectToAction(nameof(InterviewManagement));
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost]
    public IActionResult SaveJob(int job, bool save, string page)
    {
        jobs.ChangeSaved(UserId, job, save);
        TempData["PageMessage"] = save ? "Job saved." : "Job removed from saved jobs.";
        if (save && jobs.FindJob(UserId, job) is { Saved: true } saved) new PaperScene("pin", "Job saved.", saved.Title, saved.Company).Show(TempData);
        return page switch
        {
            "job-details" => RedirectToAction(nameof(JobDetails), new { job }),
            "saved-jobs" => RedirectToAction(nameof(SavedJobs)),
            _ => RedirectToAction(nameof(FindJobs))
        };
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost]
    public IActionResult Apply(int job)
    {
        var journey = seeker.Journey(UserId);
        if (!journey.Unlocked)
        {
            TempData["PageMessage"] = "Finish your preparation journey before applying.";
            return LocalRedirect(journey.NextPage);
        }
        if (jobs.Apply(UserId, job) is int application)
        {
            TempData["PageMessage"] = "Application submitted.";
            var applied = jobs.FindJob(UserId, job);
            new PaperScene("apply", "Application submitted.", applied?.Title, applied?.Company).Show(TempData);
            return LocalRedirect(CandidateApplication.Link(application));
        }
        journey = seeker.Journey(UserId);
        if (!journey.Unlocked)
        {
            TempData["PageMessage"] = "Finish your preparation journey before applying.";
            return LocalRedirect(journey.NextPage);
        }
        TempData["PageMessage"] = "This job is closed or you already applied.";
        return RedirectToAction(nameof(JobDetails), new { job });
    }
}
