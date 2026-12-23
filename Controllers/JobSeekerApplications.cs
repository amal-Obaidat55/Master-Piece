using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SpeakUp.Ai;
using SpeakUp.Localization;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

public partial class JobSeekerController
{
    private static string ApplicationDescription(CandidateApplication application, int limit)
    {
        var combined = string.IsNullOrWhiteSpace(application.Requirements) ? application.Description :
            application.Requirements + "\n\n" + application.Description;
        return combined[..Math.Min(limit, combined.Length)];
    }
    [HttpGet, Authorize(Roles = "job_seeker")]
    public IActionResult ApplicationDetails([FromQuery(Name = "application")] int? id)
    {
        if (id is not int applicationId) return Go(nameof(MyApplications));
        var application = jobs.CandidateApplicationDetails(UserId, applicationId);
        if (application is null) return NotFound();
        Response.Headers.CacheControl = "private, no-store";
        var analyses = seeker.Analyses(UserId, job: application.JobId);
        var analysis = analyses.FirstOrDefault(item => application.ResumeId is int resume && item.ResumeId == resume) ?? analyses.FirstOrDefault();
        return PageView("application-details", new CandidateApplicationView(application,
            employer.Interviews(UserId, forCandidate: true, application.Id), seeker.ApplicationPractice(UserId, application.Id), analysis));
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost]
    public async Task<IActionResult> SaveApplicationPreparation(int application, string? postingUrl, string? action,
        [FromServices] CvEmployerResearchService researchService)
    {
        if (!ModelState.IsValid || postingUrl?.Length > 1000 || action is not ("save" or "research")) return BadRequest();
        var target = jobs.CandidateApplicationDetails(UserId, application);
        if (target is null) return NotFound();
        var request = new EmployerResearchRequest { CompanyName = target.Company[..Math.Min(160, target.Company.Length)],
            JobTitle = target.Title[..Math.Min(100, target.Title.Length)], JobPostingUrl = postingUrl, Language = UiLanguage.Current(HttpContext), Purpose = "cv" };
        if (!EmployerResearchService.Valid(request)) return BackToPreparation("Enter a valid public LinkedIn job or post URL.");
        EmployerResearch? research = null;
        if (action == "research" && admin.Settings("platform").On("seeker-cv", true) && admin.DisabledPage("/job seeker/cv-analyzer.html") is null)
            research = await researchService.Research(UserId, request, HttpContext.RequestAborted);
        if (HttpContext.RequestAborted.IsCancellationRequested) return new EmptyResult();
        if (!jobs.SaveCandidateResearch(UserId, application, request.JobPostingUrl, research)) return NotFound();
        return BackToPreparation(action == "save" ? "Job posting link saved." : research is null
            ? "The link was saved. Company research is currently unavailable." : "Company research saved to the application.");

        IActionResult BackToPreparation(string message)
        {
            TempData["PageMessage"] = message;
            return LocalRedirect(CandidateApplication.Link(application) + "#application-preparation");
        }
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost]
    public IActionResult SaveApplicationFollowUp(int application, DateOnly? due, string? notes, string? action)
    {
        if (!ModelState.IsValid || application <= 0 || notes?.Length > 2000 || action is not ("save" or "complete"))
            return BadRequest();
        if (!jobs.SaveCandidateFollowUp(UserId, application, action == "complete" ? null : due,
                string.IsNullOrWhiteSpace(notes) ? null : notes.Trim())) return NotFound();
        TempData["PageMessage"] = action == "complete" ? "Follow-up completed."
            : due is null ? "Application notes saved." : "Application notes and reminder saved.";
        return LocalRedirect(CandidateApplication.Link(application) + "#follow-up");
    }

    [Authorize(Roles = "job_seeker")]
    [HttpGet]
    public IActionResult ApplicationResume(int application)
    {
        var file = jobs.CandidateApplicationResume(UserId, application);
        if (file is null) return NotFound();
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(file.Content, file.Type, file.Name);
    }
}
