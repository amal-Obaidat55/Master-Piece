using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

[Authorize(Roles = "employer")]
[Route("Employer")]
public class EmployerController(JobStore jobs, Profiles profiles, AdminStore admin, EmployerStore employer) : SiteController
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
    public IActionResult Page(string page, int? job, int? application, string? interviewer)
    {
        if (!ModelState.IsValid) return BadRequest();
        ViewData["Access"] = Access;
        return page switch
        {
            "employer-dashboard" => Dashboard(page),
            "manage-jobs" => PageView(page, jobs.EmployerJobs(Owner)),
            "create-edit-job" => Edit(page, job),
            "applicants" or "recruitment-pipeline" or "ai-candidate-matching" => Applications(page, job),
            "candidate-profile" => Candidate(page, application),
            "interview-management" => Interviews(page, job, application, interviewer),
            "company-profile" => PageView(page, profiles.Company(Owner)),
            "employer-settings" => Settings(page),
            "employer-notifications" => PageView(page, admin.Notifications(UserId, int.MaxValue)),
            _ => NotFound()
        };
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

    private IActionResult Applications(string page, int? job)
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
        return details is null ? NotFound() : PageView(page, details);
    }

    private IActionResult Interviews(string page, int? job, int? application, string? interviewer)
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
        return PageView(page, allInterviews);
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
