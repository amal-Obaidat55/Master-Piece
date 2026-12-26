using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SpeakUp.Ai;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

[Authorize(Roles = "employer")]
public partial class EmployerController(JobStore jobs, Profiles profiles, AdminStore admin, EmployerStore employer,
    EmployerExperienceStore experience, EmployerAiService employerAi) : WorkspaceSubscriptionControllerBase
{
    private EmployerAccess? access;
    private EmployerAccess Access => access ??= employer.Access(UserId);
    private int Owner => Access.OwnerId;

    [HttpGet]
    public IActionResult Index() => RedirectToAction(nameof(Dashboard));

    public override void OnActionExecuting(Microsoft.AspNetCore.Mvc.Filters.ActionExecutingContext context)
    {
        if (HttpMethods.IsGet(Request.Method) && context.RouteData.Values["action"] is not (nameof(Index) or nameof(Resume)))
        {
            if (!ModelState.IsValid) { context.Result = BadRequest(); return; }
            ViewData["Access"] = Access;
        }
        base.OnActionExecuting(context);
    }

    [HttpGet]
    public IActionResult Dashboard() => Dashboard("employer-dashboard");

    [HttpGet]
    public IActionResult HiringInsights() => PageView("hiring-insights", experience.Analytics(Owner));

    [HttpGet]
    public IActionResult Messages() => Messages("employer-messages");

    [HttpGet]
    public IActionResult JobPreview(int? job) => JobPreview("job-preview", job);

    [HttpGet]
    public IActionResult ManageJobs() => PageView("manage-jobs", jobs.EmployerJobs(Owner));

    [HttpGet]
    public IActionResult CreateEditJob(int? job) => Edit("create-edit-job", job);

    [HttpGet]
    public IActionResult Applicants(int? job) => Applications("applicants", job);

    [HttpGet]
    public IActionResult RecruitmentPipeline(int? job) => Applications("recruitment-pipeline", job);

    [HttpGet]
    public IActionResult AiCandidateMatching(int? job, int[]? compare) => Applications("ai-candidate-matching", job, compare);

    [HttpGet]
    public IActionResult CandidateProfile(int? application) => Candidate("candidate-profile", application);

    [HttpGet]
    public IActionResult InterviewManagement(int? job, int? application, string? interviewer, string? view, DateOnly? date)
        => Interviews("interview-management", job, application, interviewer, view, date);

    [HttpGet]
    public IActionResult InterviewCalendar(int? job, int? application, string? interviewer, string? view, DateOnly? date)
        => Interviews("interview-calendar", job, application, interviewer, view, date);

    [HttpGet]
    public IActionResult CompanyProfile() => PageView("company-profile", profiles.Company(Owner));

    [HttpGet]
    public IActionResult Settings() => Settings("employer-settings");

    [HttpGet]
    public IActionResult Notifications() => PageView("employer-notifications", admin.Notifications(UserId, int.MaxValue));

    private IActionResult Messages(string page)
    {
        ViewData["Candidates"] = employer.Candidates(Owner).Where(item => item.Status != "withdrawn").ToArray();
        ViewData["TimeZone"] = employer.Settings(UserId).TimeZone;
        return PageView(page, experience.Messages(Owner));
    }

    private IActionResult JobPreview(string page, int? id)
    {
        if (id is null) return BadRequest();
        var job = jobs.EmployerJob(Owner, id.Value);
        if (job is null || job.Status == "removed") return NotFound();
        ViewData["CompanyProfile"] = profiles.Company(Owner);
        return PageView(page, job);
    }

    private IActionResult Dashboard(string page)
    {
        ViewData["Welcome"] = admin.Welcome("employer");
        ViewData["Jobs"] = jobs.EmployerJobs(Owner).Where(job => job.IsOpen).ToArray();
        ViewData["Interviews"] = employer.Interviews(Owner);
        ViewData["TimeZone"] = employer.Settings(UserId).TimeZone;
        return PageView(page, jobs.EmployerApplications(Owner, null));
    }

    private IActionResult Edit(string page, int? id)
    {
        if (!Access.ManageJobs) return Forbid();
        var job = id is int jobId ? jobs.EmployerJob(Owner, jobId) : new Job { HiringManager = User.Identity?.Name };
        return job is null || job.Status == "removed" ? NotFound() : PageView(page, job);
    }

    private IActionResult Applications(string page, int? job, int[]? compare = null)
    {
        var listings = jobs.EmployerJobs(Owner);
        if (job.HasValue && listings.All(item => item.Id != job)) return NotFound();
        ViewData["Jobs"] = listings;
        if (page == "ai-candidate-matching")
        {
            var selected = listings.FirstOrDefault(item => item.Id == job)
                ?? listings.FirstOrDefault(item => item.IsOpen) ?? listings.FirstOrDefault();
            ViewData["Job"] = selected;
            var matches = selected is null ? [] : employer.Candidates(Owner, selected.Id)
                .Where(item => item.Status is not ("rejected" or "withdrawn" or "hired"))
                .OrderByDescending(item => item.Match).ThenByDescending(item => item.MatchedSkills.Length).ToArray();
            var selectedIds = (compare ?? []).Distinct().Take(3).ToHashSet();
            ViewData["Compare"] = matches.Where(item => selectedIds.Contains(item.Id)).ToArray();
            return PageView(page, matches);
        }
        ViewData["JobId"] = job;
        if (page == "applicants")
            ViewData["SkillMatches"] = employer.Candidates(Owner, job)
                .ToDictionary(item => item.Id, item => (item.MatchText, item.SkillNote));
        return PageView(page, jobs.EmployerApplications(Owner, job));
    }

    private IActionResult Candidate(string page, int? application)
    {
        if (application is null) return EmployerPage(nameof(Applicants));
        var details = employer.Candidates(Owner, application: application).SingleOrDefault();
        ViewData["Scorecard"] = details is null ? null : experience.Scorecard(Owner, UserId, application.Value);
        ViewData["ScorecardReviews"] = details is null ? new List<HiringScorecardReview>() : experience.Reviews(Owner, application.Value);
        return details is null ? NotFound() : PageView(page, details);
    }

    private IActionResult Interviews(string page, int? job, int? application, string? interviewer, string? view, DateOnly? date)
    {
        var listings = jobs.EmployerJobs(Owner);
        if (job.HasValue && listings.All(item => item.Id != job)) return NotFound();
        var candidates = employer.Candidates(Owner).Where(item => item.CanInvite).ToArray();
        if (application.HasValue && !candidates.Any(item => item.Id == application && (!job.HasValue || item.JobId == job)))
            return NotFound();
        var allInterviews = employer.Interviews(Owner);
        ViewData["Candidates"] = candidates;
        ViewData["Jobs"] = listings;
        ViewData["JobId"] = job;
        ViewData["ApplicationId"] = application;
        ViewData["Interviewer"] = interviewer;
        ViewData["TimeZone"] = employer.Settings(UserId).TimeZone;
        ViewData["CalendarView"] = view is "week" ? "week" : "month";
        ViewData["CalendarDate"] = date ?? DateOnly.FromDateTime(DateTime.UtcNow);
        return PageView(page, allInterviews);
    }

    [HttpPost]
    public async Task<IActionResult> AiJob([FromForm] JobImprovementInput input, CancellationToken token)
    {
        if (!Access.ManageJobs) return Forbid();
        Response.Headers.CacheControl = "private, no-store";
        if (!ModelState.IsValid) return BadRequest(new { error = "Enter a job title and keep each field within its length limit." });
        var job = input.ToJob();
        if (!EmployerAiService.HasJobDetails(job)) return BadRequest(new { error = "Add a job title and a few concrete responsibilities or requirements (at least 40 characters). AI will improve those details." });
        var result = await employerAi.ImproveJobSections(job, token);
        return result is null ? StatusCode(503, new { error = employerAi.JobFailure })
            : Json(new { result = result.Value.Output, model = result.Value.Model });
    }

    [HttpPost]
    public async Task<IActionResult> AiCandidate(int application, CancellationToken token)
    {
        Response.Headers.CacheControl = "private, no-store";
        var candidate = employer.Candidates(Owner, application: application).SingleOrDefault();
        if (candidate is null) return NotFound();
        var job = jobs.EmployerJob(Owner, candidate.JobId)!;
        var result = await employerAi.SummarizeCandidate(job, candidate, token);
        if(result is not null)
        {
            try
            {
                var plans=HttpContext.RequestServices.GetRequiredService<WorkspaceSubscriptionStore>();
                if(plans.Ready())plans.RecordAnalysis(Owner,WorkspaceSubscriptionPolicy.Employer,Guid.NewGuid().ToString("N"));
            }
            catch(Microsoft.Data.SqlClient.SqlException) { /* Usage reporting never blocks existing AI work. */ }
        }
        return result is null ? StatusCode(503, new { error = "The AI assistant did not respond. Please try again in a moment." })
            : Json(new { result = result.Value.Output, model = result.Value.Model });
    }

    [HttpPost]
    public async Task<IActionResult> AiInterview(int job, int? application, CancellationToken token)
    {
        var listing = jobs.EmployerJob(Owner, job);
        if (listing is null) return NotFound();
        HiringCandidate? candidate = null;
        if (application.HasValue)
        {
            candidate = employer.Candidates(Owner, application: application).SingleOrDefault();
            if (candidate is null || candidate.JobId != job) return NotFound();
        }
        var result = await employerAi.InterviewQuestions(listing, candidate, token);
        return result is null ? StatusCode(503, new { error = "The AI assistant did not respond. Please try again in a moment." })
            : Json(new { result = result.Value.Output, model = result.Value.Model });
    }

    [HttpPost]
    public async Task<IActionResult> AiMessage(int application, string? intent, CancellationToken token)
    {
        var allowed = new[] { "Interview invitation", "Follow-up", "Application update", "Decline" };
        if (intent is null || !allowed.Contains(intent, StringComparer.Ordinal)) return BadRequest();
        var candidate = employer.Candidates(Owner, application: application).SingleOrDefault();
        if (candidate is null) return NotFound();
        var job = jobs.EmployerJob(Owner, candidate.JobId)!;
        var result = await employerAi.Message(job, candidate, intent, employer.Settings(UserId).Language, token);
        return result is null ? StatusCode(503, new { error = "The AI assistant did not respond. Please try again in a moment." })
            : Json(new { result = result.Value.Output });
    }

    [HttpPost]
    public async Task<IActionResult> AiCopilot(CancellationToken token)
    {
        var analytics = experience.Analytics(Owner);
        var result = await employerAi.Copilot(analytics, token);
        return result is null ? StatusCode(503, new { error = "The AI assistant did not respond. Please try again in a moment." })
            : Json(new { result = result.Value.Output, model = result.Value.Model,
                metrics = new { analytics.TotalApplicants, analytics.Interviews, analytics.Offers, analytics.ConversionRate } });
    }

    [HttpPost]
    public IActionResult SaveScorecard(int application, HiringScorecardInput score)
    {
        if (!ModelState.IsValid || score.Skills is null || score.Experience is null || score.Communication is null || score.RoleFit is null)
        {
            TempData["PageMessage"] = "Choose a rating for each scorecard criterion.";
            return EmployerPage(nameof(CandidateProfile), application: application);
        }
        if (!experience.SaveScorecard(Owner, UserId, application, score)) return NotFound();
        TempData["PageMessage"] = "Interview evaluation saved.";
        return EmployerPage(nameof(CandidateProfile), application: application);
    }

    [HttpPost]
    public IActionResult SendMessage(EmployerMessageInput message)
    {
        if (!ModelState.IsValid) return Done(nameof(Messages), "Check the message subject and body.");
        var delivered = experience.SendMessage(Owner, UserId, message.Application, message.Subject, message.Body);
        if (delivered) TempData["CandidateMessageDelivered"] = true;
        return Done(nameof(Messages), delivered
            ? "Message delivered to the candidate's SpeakUp notifications." : "This application is unavailable.");
    }

    private IActionResult Settings(string page, EmployerSettings? submitted = null)
    {
        ViewData["Access"] = Access;
        ViewData["Team"] = employer.Team(Owner, Access.CompanyId);
        ViewData["TeamInvitation"] = employer.TeamInvitation(UserId);
        return PageView(page, submitted ?? employer.Settings(UserId));
    }

    [HttpPost]
    public IActionResult SaveCompany(CompanyProfile company)
    {
        if (!Access.ManageTeam) return Forbid();
        ViewData["Access"] = Access;
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(company.Name) ||
            (company.Website is not null && (!Uri.TryCreate(company.Website, UriKind.Absolute, out var website)
                || website.Scheme is not ("https" or "http"))))
        {
            TempData["PageMessage"] = "Check the company details and website.";
            return PageView("company-profile", company);
        }
        return Done(nameof(CompanyProfile), profiles.SaveCompany(Owner, company)
            ? "Company profile saved." : "Company access changed. Refresh the page and try again.");
    }

    [HttpPost]
    public IActionResult SaveJob(Job job, string? draft)
    {
        if (!Access.ManageJobs) return Forbid();
        bool isDraft = draft == "yes";
        if (!ModelState.IsValid || job.Id < 0 || string.IsNullOrWhiteSpace(job.Title) || string.IsNullOrWhiteSpace(job.Description) ||
            (!isDraft && job.Deadline?.Date < DateTime.UtcNow.Date))
        {
            TempData["PageMessage"] = "Check the job title, description and application deadline.";
            return PageView("create-edit-job", job);
        }
        if (!jobs.SaveJob(Owner, job, isDraft))
        {
            TempData["PageMessage"] = job.Id == 0 ? "A company profile is required to post jobs." : "This job is unavailable.";
            return PageView("create-edit-job", job);
        }
        return Done(nameof(ManageJobs), isDraft ? "Job saved as draft." : "Job published.");
    }

    [HttpPost]
    public IActionResult JobStatus(int job, string status)
    {
        if (!Access.ManageJobs) return Forbid();
        if (status is not ("open" or "paused" or "closed")) return BadRequest();
        return Done(nameof(ManageJobs), jobs.SetStatus(Owner, job, status) ? "Job status updated." : "This job status could not be changed.");
    }

    [HttpPost]
    public IActionResult MoveApplication(int application, string stage, bool shortlist, int? job)
    {
        if (!EmployerText.Stages.Any(item => item.Value == stage) || shortlist && stage != "screening") return BadRequest();
        var moved = employer.ChangeStage(Owner, UserId, application, stage, shortlist);
        if (moved && jobs.EmployerApplications(Owner, null).Find(item => item.Id == application) is { } row)
            PaperScene.ForStage(stage, row.Candidate, row.Title)?.Show(TempData);
        TempData["PageMessage"] = moved
            ? (shortlist ? "Candidate shortlisted." : "Application stage updated.")
            : "This application stage could not be changed.";
        return shortlist ? EmployerPage(nameof(CandidateProfile), application: application) : EmployerPage(nameof(RecruitmentPipeline), job);
    }

    [HttpGet]
    public IActionResult Resume(int application, bool download = false)
    {
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
        if (download && employer.ResumeFile(Owner, application) is { } original)
            return File(original.Content, original.Type, original.Name);
        var candidate = employer.Candidates(Owner, application: application).SingleOrDefault();
        if (string.IsNullOrWhiteSpace(candidate?.ResumeText)) return NotFound();
        if (!download) return Content(candidate.ResumeText, "text/plain; charset=utf-8");
        var fileName = Path.GetFileNameWithoutExtension(candidate.ResumeName) ?? "Resume";
        return File(System.Text.Encoding.UTF8.GetBytes(candidate.ResumeText), "text/plain; charset=utf-8", fileName + ".txt");
    }

    [HttpPost]
    public IActionResult ScheduleInterview(HiringInvitation invitation)
    {
        if (!ModelState.IsValid || invitation is not { Date: not null, Time: not null } ||
            invitation.Format is not ("Video call" or "On-site" or "Phone") || string.IsNullOrWhiteSpace(invitation.Interviewer))
            return Done(nameof(InterviewManagement), "Check the candidate, job, date and interviewer.");
        var zone = TimeZoneInfo.FindSystemTimeZoneById(employer.Settings(UserId).TimeZone);
        var local = invitation.Date.Value.ToDateTime(invitation.Time.Value);
        if (zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local))
            return Done(nameof(InterviewManagement), "Choose another time because of the time zone change.");
        var starts = TimeZoneInfo.ConvertTimeToUtc(local, zone);
        var saved = employer.Invite(Owner, UserId, invitation, starts);
        return Done(nameof(InterviewManagement), saved ? "Interview invitation sent." : "Choose a future time and an eligible application without a pending interview.");
    }

    [HttpPost]
    public IActionResult InterviewStatus(int interview, string status)
    {
        if (status is not ("cancelled" or "completed")) return BadRequest();
        return Done(nameof(InterviewManagement), employer.ChangeInterview(Owner, interview, status, false)
            ? "Interview updated." : "This interview could not be updated.");
    }

    [HttpPost]
    public async Task<IActionResult> SaveSettings(EmployerSettings settings)
    {
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(settings.Name) || settings.Language is not ("en" or "ar") ||
            settings.TimeZone is not ("Asia/Amman" or "America/New_York"))
        {
            TempData["PageMessage"] = "Check your account settings.";
            return Settings("employer-settings", settings);
        }
        if (!employer.SaveSettings(UserId, settings))
        {
            TempData["PageMessage"] = "This email is already in use.";
            return Settings("employer-settings", settings);
        }
        if (User.Identity is ClaimsIdentity identity)
        {
            var auth = await HttpContext.AuthenticateAsync();
            var updated = new ClaimsIdentity(identity.Claims.Where(claim => claim.Type is not (ClaimTypes.Name or ClaimTypes.Email)),
                CookieAuthenticationDefaults.AuthenticationScheme);
            updated.AddClaim(new Claim(ClaimTypes.Name, settings.Name.Trim()));
            updated.AddClaim(new Claim(ClaimTypes.Email, settings.Email.Trim()));
            await HttpContext.SignInAsync(new ClaimsPrincipal(updated), auth.Properties);
        }
        return Done(nameof(Settings), "Settings saved.");
    }

    [HttpPost]
    public IActionResult InviteTeam(string? email, string? role)
    {
        if (!Access.ManageTeam || Access.Role != "owner" && role == "admin") return Forbid();
        if (email is not { Length: > 0 and <= 255 } || !new EmailAddressAttribute().IsValid(email) || !TeamRole(role))
            return Done(nameof(Settings), "Enter an employer account email and role.");
        return Done(nameof(Settings), Access.CompanyId is int company && employer.InviteTeamMember(company, email.Trim(), role!)
            ? "Team invitation sent." : "Use an active employer account that does not own or belong to a company.");
    }

    [HttpPost]
    public IActionResult RespondTeam(bool accept) => Done(nameof(Settings), employer.RespondToTeam(UserId, accept)
        ? (accept ? "You joined the hiring team." : "Team invitation declined.") : "This invitation is unavailable.");

    [HttpPost]
    public IActionResult UpdateTeam(int member, string role)
    {
        if (!Access.ManageTeam || Access.Role != "owner" && role == "admin") return Forbid();
        if (role != "remove" && !TeamRole(role)) return BadRequest();
        return Done(nameof(Settings), Access.CompanyId is int company && employer.UpdateTeamMember(company, member, role, Access.Role == "owner")
            ? "Hiring team updated." : "This member could not be updated.");
    }

    private static bool TeamRole(string? role) => role is "recruiter" or "manager" or "admin";
    private IActionResult EmployerPage(string page, int? job = null, int? application = null) =>
        RedirectToAction(page, new { job, application });

    private IActionResult Done(string page, string message)
    {
        TempData["PageMessage"] = message;
        return EmployerPage(page);
    }
}
