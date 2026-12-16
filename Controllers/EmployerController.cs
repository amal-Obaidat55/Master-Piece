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
[Route("Employer")]
public class EmployerController(JobStore jobs, Profiles profiles, AdminStore admin, EmployerStore employer,
    EmployerExperienceStore experience, EmployerAiService employerAi) : SiteController
{
    private EmployerAccess? access;
    private EmployerAccess Access => access ??= employer.Access(UserId);
    private int Owner => Access.OwnerId;

    [HttpGet("")]
    [HttpGet("dashboard.html")]
    public IActionResult Index() => EmployerPage("employer-dashboard");

    [AllowAnonymous]
    [HttpGet("index.html")]
    public IActionResult Home() => LocalRedirect("/");

    [HttpGet("profile.html")]
    public IActionResult ProfilePage() => EmployerPage("company-profile");

    [HttpGet("{page:regex(^[[a-z0-9-]]+$)}.html")]
    public IActionResult Page(string page, int? job, int? application, string? interviewer, string? view, DateOnly? date, int[]? compare)
    {
        if (!ModelState.IsValid) return BadRequest();
        ViewData["Access"] = Access;
        return page switch
        {
            "employer-dashboard" => Dashboard(page),
            "hiring-insights" => PageView(page, experience.Analytics(Owner)),
            "employer-messages" => Messages(page),
            "job-preview" => JobPreview(page, job),
            "manage-jobs" => PageView(page, jobs.EmployerJobs(Owner)),
            "create-edit-job" => Edit(page, job),
            "applicants" or "recruitment-pipeline" or "ai-candidate-matching" => Applications(page, job, compare),
            "candidate-profile" => Candidate(page, application),
            "interview-management" => Interviews(page, job, application, interviewer, view, date),
            "interview-calendar" => Interviews(page, job, application, interviewer, view, date),
            "company-profile" => PageView(page, profiles.Company(Owner)),
            "employer-settings" => Settings(page),
            "employer-notifications" => PageView(page, admin.Notifications(UserId, int.MaxValue)),
            _ => NotFound()
        };
    }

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
            ViewData["MatchScores"] = employer.Candidates(Owner, job).ToDictionary(item => item.Id, item => item.Match);
        return PageView(page, jobs.EmployerApplications(Owner, job));
    }

    private IActionResult Candidate(string page, int? application)
    {
        if (application is null) return EmployerPage("applicants");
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

    [HttpPost("ai-job")]
    public async Task<IActionResult> AiJob(Job job, CancellationToken token)
    {
        if (!Access.ManageJobs) return Forbid();
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(job.Title)) return BadRequest();
        var result = await employerAi.ImproveJob(job, token);
        return result is null ? StatusCode(503, new { error = "AI is unavailable. Check the local Ollama service and model." })
            : Json(new { result = result.Value.Output, model = result.Value.Model });
    }

    [HttpPost("ai-candidate")]
    public async Task<IActionResult> AiCandidate(int application, CancellationToken token)
    {
        var candidate = employer.Candidates(Owner, application: application).SingleOrDefault();
        if (candidate is null) return NotFound();
        var job = jobs.EmployerJob(Owner, candidate.JobId)!;
        var result = await employerAi.SummarizeCandidate(job, candidate, token);
        return result is null ? StatusCode(503, new { error = "AI is unavailable. Check the local Ollama service and model." })
            : Json(new { result = result.Value.Output, model = result.Value.Model });
    }

    [HttpPost("ai-interview")]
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
        return result is null ? StatusCode(503, new { error = "AI is unavailable. Check the local Ollama service and model." })
            : Json(new { result = result.Value.Output, model = result.Value.Model });
    }

    [HttpPost("ai-message")]
    public async Task<IActionResult> AiMessage(int application, string? intent, CancellationToken token)
    {
        var allowed = new[] { "Interview invitation", "Follow-up", "Application update", "Decline" };
        if (intent is null || !allowed.Contains(intent, StringComparer.Ordinal)) return BadRequest();
        var candidate = employer.Candidates(Owner, application: application).SingleOrDefault();
        if (candidate is null) return NotFound();
        var job = jobs.EmployerJob(Owner, candidate.JobId)!;
        var result = await employerAi.Message(job, candidate, intent, employer.Settings(UserId).Language, token);
        return result is null ? StatusCode(503, new { error = "AI is unavailable. Check the local Ollama service and model." })
            : Json(new { result = result.Value.Output, model = result.Value.Model });
    }

    [HttpPost("ai-copilot")]
    public async Task<IActionResult> AiCopilot(CancellationToken token)
    {
        var result = await employerAi.Copilot(experience.Analytics(Owner), token);
        return result is null ? StatusCode(503, new { error = "AI is unavailable. Check the local Ollama service and model." })
            : Json(new { result = result.Value.Output, model = result.Value.Model });
    }

    [HttpPost("save-scorecard")]
    public IActionResult SaveScorecard(int application, HiringScorecardInput score)
    {
        if (!ModelState.IsValid || score.Skills is null || score.Experience is null || score.Communication is null || score.RoleFit is null)
        {
            TempData["PageMessage"] = "Choose a rating for each scorecard criterion.";
            return EmployerPage("candidate-profile", application: application);
        }
        if (!experience.SaveScorecard(Owner, UserId, application, score)) return NotFound();
        TempData["PageMessage"] = "Interview evaluation saved.";
        return EmployerPage("candidate-profile", application: application);
    }

    [HttpPost("send-message")]
    public IActionResult SendMessage(EmployerMessageInput message)
    {
        if (!ModelState.IsValid) return Done("employer-messages", "Check the message subject and body.");
        return Done("employer-messages", experience.SendMessage(Owner, UserId, message.Application, message.Subject, message.Body)
            ? "Message delivered to the candidate's SpeakUp notifications." : "This application is unavailable.");
    }

    private IActionResult Settings(string page, EmployerSettings? submitted = null)
    {
        ViewData["Access"] = Access;
        ViewData["Team"] = employer.Team(Owner, Access.CompanyId);
        ViewData["TeamInvitation"] = employer.TeamInvitation(UserId);
        return PageView(page, submitted ?? employer.Settings(UserId));
    }

    [HttpPost("save-company")]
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
        return Done("company-profile", profiles.SaveCompany(Owner, company)
            ? "Company profile saved." : "Company access changed. Refresh the page and try again.");
    }

    [HttpPost("save-job")]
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
        return Done("manage-jobs", isDraft ? "Job saved as draft." : "Job published.");
    }

    [HttpPost("job-status")]
    public IActionResult JobStatus(int job, string status)
    {
        if (!Access.ManageJobs) return Forbid();
        if (status is not ("open" or "paused" or "closed")) return BadRequest();
        return Done("manage-jobs", jobs.SetStatus(Owner, job, status) ? "Job status updated." : "This job status could not be changed.");
    }

    [HttpPost("move-application")]
    public IActionResult MoveApplication(int application, string stage, bool shortlist, int? job)
    {
        if (!EmployerText.Stages.Any(item => item.Value == stage) || shortlist && stage != "screening") return BadRequest();
        TempData["PageMessage"] = employer.ChangeStage(Owner, UserId, application, stage, shortlist)
            ? (shortlist ? "Candidate shortlisted." : "Application stage updated.")
            : "This application stage could not be changed.";
        return shortlist ? EmployerPage("candidate-profile", application: application) : EmployerPage("recruitment-pipeline", job);
    }

    [HttpGet("resume")]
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

    [HttpPost("schedule-interview")]
    public IActionResult ScheduleInterview(HiringInvitation invitation)
    {
        if (!ModelState.IsValid || invitation is not { Date: not null, Time: not null } ||
            invitation.Format is not ("Video call" or "On-site" or "Phone") || string.IsNullOrWhiteSpace(invitation.Interviewer))
            return Done("interview-management", "Check the candidate, job, date and interviewer.");
        var zone = TimeZoneInfo.FindSystemTimeZoneById(employer.Settings(UserId).TimeZone);
        var local = invitation.Date.Value.ToDateTime(invitation.Time.Value);
        if (zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local))
            return Done("interview-management", "Choose another time because of the time zone change.");
        var starts = TimeZoneInfo.ConvertTimeToUtc(local, zone);
        var saved = employer.Invite(Owner, UserId, invitation, starts);
        return Done("interview-management", saved ? "Interview invitation sent." : "Choose a future time and an eligible application without a pending interview.");
    }

    [HttpPost("interview-status")]
    public IActionResult InterviewStatus(int interview, string status)
    {
        if (status is not ("cancelled" or "completed")) return BadRequest();
        return Done("interview-management", employer.ChangeInterview(Owner, interview, status, false)
            ? "Interview updated." : "This interview could not be updated.");
    }

    [HttpPost("save-settings")]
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
        return Done("employer-settings", "Settings saved.");
    }

    [HttpPost("invite-team")]
    public IActionResult InviteTeam(string? email, string? role)
    {
        if (!Access.ManageTeam || Access.Role != "owner" && role == "admin") return Forbid();
        if (email is not { Length: > 0 and <= 255 } || !new EmailAddressAttribute().IsValid(email) || !TeamRole(role))
            return Done("employer-settings", "Enter an employer account email and role.");
        return Done("employer-settings", Access.CompanyId is int company && employer.InviteTeamMember(company, email.Trim(), role!)
            ? "Team invitation sent." : "Use an active employer account that does not own or belong to a company.");
    }

    [HttpPost("respond-team")]
    public IActionResult RespondTeam(bool accept) => Done("employer-settings", employer.RespondToTeam(UserId, accept)
        ? (accept ? "You joined the hiring team." : "Team invitation declined.") : "This invitation is unavailable.");

    [HttpPost("update-team")]
    public IActionResult UpdateTeam(int member, string role)
    {
        if (!Access.ManageTeam || Access.Role != "owner" && role == "admin") return Forbid();
        if (role != "remove" && !TeamRole(role)) return BadRequest();
        return Done("employer-settings", Access.CompanyId is int company && employer.UpdateTeamMember(company, member, role, Access.Role == "owner")
            ? "Hiring team updated." : "This member could not be updated.");
    }

    private static bool TeamRole(string? role) => role is "recruiter" or "manager" or "admin";
    private IActionResult EmployerPage(string page, int? job = null, int? application = null) =>
        RedirectToAction(nameof(Page), new { page, job, application });

    private IActionResult Done(string page, string message)
    {
        TempData["PageMessage"] = message;
        return EmployerPage(page);
    }
}
