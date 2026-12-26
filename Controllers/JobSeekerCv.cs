using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SpeakUp.Ai;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

public partial class JobSeekerController
{
    private CvAnalysisPolicy CvPolicy() => new(admin.Settings("general"), admin.Settings("cv"));

    private IActionResult CvPage(int? analysis, string? job, int? application)
    {
        var policy = CvPolicy();
        ViewData["CvPolicy"] = policy;
        var selected = analysis is int analysisId ? seeker.Analyses(UserId, analysisId).SingleOrDefault() : null;
        if (analysis.HasValue && selected is null) return NotFound();
        var target = application is int applicationId ? jobs.CandidateApplicationDetails(UserId, applicationId) : null;
        if (application.HasValue && target is null) return NotFound();
        ViewData["CvApplication"] = target;
        var listing = int.TryParse(job, out var id) ? jobs.FindJob(UserId, id) : null;
        if (selected?.ResumeId is int savedResume && DraftSource(savedResume, selected.Resume) is { } source)
        {
            ViewData["Draft"] = CvDraft.Create(source, selected.Review?.Rewrites ?? [], IsPdf(selected.Resume), selected.Review?.OptimizedSummary);
            ViewData["CompanyKeywords"] = selected.Review?.EmployerResearch?.Keywords
                .Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(keyword => keyword, keyword => EmployerText.MentionsSkill(source, keyword), StringComparer.OrdinalIgnoreCase);
        }
        return PageView("cv-analyzer", new CvWorkspace(seeker.Resumes(UserId), seeker.Descriptions(UserId),
            selected, target?.JobId ?? listing?.Id, selected?.Title ?? target?.Title[..Math.Min(100, target.Title.Length)] ?? listing?.Title,
            selected?.Description ?? (target is not null ? ApplicationDescription(target, policy.DescriptionLimit)
                : listing is null ? null : (listing.Description + "\n" + listing.Requirements).Trim()),
            selected?.ResumeId ?? target?.ResumeId));
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost]
    public IActionResult SaveDescription(string? jobTitle, string? jobDescription)
    {
        jobTitle = string.IsNullOrWhiteSpace(jobTitle) ? "Job description" : jobTitle.Trim();
        if (jobTitle.Length > 100 || string.IsNullOrWhiteSpace(jobDescription) || jobDescription.Length > CvPolicy().DescriptionLimit)
            return Go(nameof(CvAnalyzer), "Check the title and job description.");
        seeker.SaveDescription(UserId, jobTitle, jobDescription.Trim());
        return Go(nameof(CvAnalyzer), "Job description saved.");
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost]
    [RequestSizeLimit(CvAnalysisPolicy.RequestLimit)]
    public async Task<IActionResult> AnalyzeCv(IFormFile? resume, int? savedCv, int? targetJob, int? application, string? jobTitle, string? jobDescription,
        EmployerResearchRequest researchRequest, [FromServices] CvEmployerResearchService cvResearch)
    {
        var policy = CvPolicy();
        var target = application is int applicationId ? jobs.CandidateApplicationDetails(UserId, applicationId) : null;
        if (application.HasValue && target is null) return NotFound();
        IActionResult CvError(string message)
        {
            if (target is null) return Go(nameof(CvAnalyzer), message);
            TempData["PageMessage"] = message;
            return RedirectToAction(nameof(CvAnalyzer), new { application = target.Id });
        }
        if (!ModelState.IsValid || jobTitle?.Length > 100 || jobDescription?.Length > policy.DescriptionLimit)
            return CvError("Check the job title and description.");
        var description = jobDescription?.Trim() ?? "";
        EmployerResearch? research = null;
        if (!string.IsNullOrWhiteSpace(researchRequest.CompanyName) || !string.IsNullOrWhiteSpace(researchRequest.JobPostingUrl))
        {
            if (!EmployerResearchService.Valid(researchRequest)) return CvError("Check the company website and public LinkedIn URL.");
            researchRequest.JobTitle = jobTitle;
            researchRequest.Purpose = "cv";
            research = target is { Research: not null } && target.Research.InterviewResearchVersion >= EmployerInterviewResearch.Version &&
                string.Equals(researchRequest.JobPostingUrl, target.PostingUrl, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(researchRequest.CompanyName, target.Company[..Math.Min(160, target.Company.Length)], StringComparison.OrdinalIgnoreCase)
                ? target.Research : await cvResearch.Research(UserId, researchRequest, HttpContext.RequestAborted);
            if (HttpContext.RequestAborted.IsCancellationRequested) return new EmptyResult();
            if (research is null) TempData["PageMessage"] = "Company research is unavailable. The CV analysis uses your pasted job description.";
            if (string.IsNullOrWhiteSpace(description) && research?.PostingAccessible == true)
                description = research.JobDescription[..Math.Min(policy.DescriptionLimit, research.JobDescription.Length)];
            if (!string.IsNullOrWhiteSpace(researchRequest.JobPostingUrl) && string.IsNullOrWhiteSpace(description))
                return CvError("The job post could not be read. Paste its text, then analyze your CV.");
        }
        CvDocument? document;
        int resumeId;
        if (resume is not null)
        {
            var extension = Path.GetExtension(resume.FileName).ToLowerInvariant();
            var mime = extension switch
            {
                ".pdf" => "application/pdf",
                ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                ".txt" => "text/plain",
                _ => null
            };
            if (mime is null || !policy.Extensions.Contains(extension) || resume.Length <= 0 ||
                resume.Length > policy.MaxFileBytes || Path.GetFileName(resume.FileName).Length > 260)
                return CvError($"Choose an allowed CV file up to {policy.MaxMegabytes} MB.");
            var file = await ReadUpload(resume, mime);
            document = CvText.Inspect(file.Content, extension);
            if (string.IsNullOrWhiteSpace(document?.Text))
                return CvError("No readable text was found. Try a text-based PDF, DOCX or TXT.");
            resumeId = seeker.SaveResume(UserId, file, document.Text);
            if (resumeId > 0 && policy.RequireReview)
                return CvError("Your CV was uploaded for admin review. Select it again after it is marked reviewed.");
        }
        else if (savedCv is int saved)
        {
            resumeId = saved;
            if (policy.RequireReview && !seeker.IsResumeApproved(UserId, saved))
                return CvError("This CV must be marked reviewed by an admin before analysis.");
            document = seeker.ResumeDocument(UserId, saved);
        }
        else return CvError("Upload a CV or choose a saved CV with readable text.");
        if (resumeId == 0 || string.IsNullOrWhiteSpace(document?.Text))
            return CvError("This CV has no readable text or is unavailable.");
        int? job = target?.JobId ?? (targetJob is int id && jobs.FindJob(UserId, id) is not null ? id : null);
        var title = string.IsNullOrWhiteSpace(jobTitle) ? (description.Length == 0 ? "CV review" : "Job description") : jobTitle.Trim();
        var result = await ai.AnalyzeCv(title, description, document, HttpContext.RequestAborted, policy.Tone);
        result.Review = result.Review with
        {
            EmployerResearch = research,
            CompanyName = researchRequest.CompanyName,
            CompanyWebsite = researchRequest.CompanyWebsite,
            JobPostingUrl = researchRequest.JobPostingUrl
        };
        var analysis = seeker.SaveAnalysis(UserId, resumeId, job, title, description, result.Review, result.Model);
        if (analysis > 0)
            RecordSubscriptionUsage(SeekerAiFeature.CvAnalysis, $"cv:{analysis}");
        return analysis == 0 ? CvError("This CV is unavailable.")
            : RedirectToAction(nameof(CvAnalyzer), new { analysis, application });
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost]
    public IActionResult DeleteCv(int resume)
    {
        var name = seeker.Resumes(UserId).Find(item => item.Id == resume)?.Name;
        return Deleted(nameof(CvAnalyzer), seeker.DeleteResume(UserId, resume), "CV deleted. Its reports are in CV history.", "This CV is unavailable.", name);
    }

    private IActionResult Deleted(string page, bool deleted, string done, string unavailable, string? name = null)
    {
        if (deleted) new PaperScene("crumple", done, name).Show(TempData);
        return Go(page, deleted ? done : unavailable);
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost]
    public IActionResult DeleteCvAnalysis(int analysis) => !ModelState.IsValid || analysis <= 0
        ? BadRequest()
        : Deleted(nameof(CvHistory), seeker.DeleteAnalysis(UserId, analysis), "Analysis deleted.", "This analysis is unavailable.");

    [Authorize(Roles = "job_seeker")]
    [HttpGet]
    public IActionResult OptimizedCv(int analysis) => ExportCv(analysis, null);

    [Authorize(Roles = "job_seeker")]
    [HttpPost]
    [RequestSizeLimit(2_000_000)]
    public IActionResult DownloadOptimizedCv([FromForm] int analysis, [FromForm] string? text)
    {
        if (!ModelState.IsValid || text is null || text.Length > CvDraft.ExportTextLimit ||
            string.IsNullOrWhiteSpace(CvDraft.CleanXml(text)))
            return BadRequest("Enter CV text before downloading the Word file.");
        return ExportCv(analysis, text);
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost]
    [RequestSizeLimit(2_000_000)]
    public IActionResult RecheckOptimizedCv([FromForm] int analysis, [FromForm] string? text)
    {
        var policy = CvPolicy();
        if (!policy.ShowSkills) return NotFound();
        if (!ModelState.IsValid || analysis <= 0 || text is null || text.Length > CvDraft.ExportTextLimit ||
            string.IsNullOrWhiteSpace(CvDraft.CleanXml(text)))
            return BadRequest("Enter CV text before checking the match.");

        var result = seeker.Analyses(UserId, analysis).SingleOrDefault();
        if (result is null) return NotFound();
        var requirements = PracticeAi.RecheckOptimizedText(result.Description ?? "", text);
        var review = new CvReview(null, requirements, [], new CvReadability(null, null, null, null,
            false, false, false, false, []), EvidenceVersion: 1);
        return Json(new
        {
            score = review.Score,
            demonstrated = requirements.Count(item => item.Coverage == "demonstrated"),
            total = requirements.Length,
            matches = requirements.Where(item => item.Coverage != "missing").Select(item => new { item.Name, item.CoverageLabel }),
            gaps = policy.ShowGaps ? requirements.Where(item => item.Coverage == "missing").Select(item => item.Name) : []
        });
    }

    // Redraws the page after the text is edited or a suggestion is undone.
    [Authorize(Roles = "job_seeker")]
    [HttpPost]
    [RequestSizeLimit(2_000_000)]
    public IActionResult PreviewOptimizedCv([FromForm] string? text) =>
        !ModelState.IsValid || text is null || text.Length > CvDraft.ExportTextLimit
            ? BadRequest()
            : PartialView("_CvPaper", CvWordExport.Layout(text));

    private IActionResult ExportCv(int analysis, string? text)
    {
        var result = seeker.Analyses(UserId, analysis).SingleOrDefault();
        if (result?.ResumeId is not int resumeId || DraftSource(resumeId, result.Resume) is not { } originalText ||
            string.IsNullOrWhiteSpace(originalText)) return NotFound();
        text ??= CvDraft.Create(originalText, result.Review?.Rewrites ?? [], IsPdf(result.Resume), result.Review?.OptimizedSummary).Text;
        Response.Headers.CacheControl = "private, no-store";
        var name = Path.GetFileNameWithoutExtension(result.Resume);
        return File(CvWordExport.Create(text, originalText), CvWordExport.ContentType,
            (string.IsNullOrWhiteSpace(name) ? "resume" : name) + "-optimized.docx");
    }

    private static bool IsPdf(string name) => Path.GetExtension(name).Equals(".pdf", StringComparison.OrdinalIgnoreCase);

    private string? DraftSource(int resumeId, string name) =>
        Path.GetExtension(name).Equals(".docx", StringComparison.OrdinalIgnoreCase)
            ? seeker.ResumeDocument(UserId, resumeId)?.Text
            : seeker.ResumeText(UserId, resumeId);
}
