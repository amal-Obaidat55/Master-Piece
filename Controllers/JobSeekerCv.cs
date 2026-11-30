using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

public partial class JobSeekerController
{
    private IActionResult CvPage(int? analysis, string? job)
    {
        var history = seeker.Analyses(UserId);
        var selected = history.FirstOrDefault(item => item.Id == analysis);
        if (analysis.HasValue && selected is null) return NotFound();
        var listing = int.TryParse(job, out var id) ? jobs.FindJob(UserId, id) : null;
        ViewData["Optimized"] = selected is null ? null : CleanCv(seeker.ResumeText(UserId, selected.ResumeId));
        return PageView("cv-analyzer", new CvWorkspace(seeker.Resumes(UserId), seeker.Descriptions(UserId),
            history, selected, listing?.Id, selected?.Title ?? listing?.Title,
            selected?.Description ?? (listing is null ? null : (listing.Description + "\n" + listing.Requirements).Trim())));
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost("save-description")]
    public IActionResult SaveDescription(string? jobTitle, string? jobDescription)
    {
        jobTitle = string.IsNullOrWhiteSpace(jobTitle) ? "Job description" : jobTitle.Trim();
        if (jobTitle.Length > 100 || string.IsNullOrWhiteSpace(jobDescription) || jobDescription.Length > 8000)
            return Go("cv-analyzer", "Check the title and job description.");
        seeker.SaveDescription(UserId, jobTitle, jobDescription.Trim());
        return Go("cv-analyzer", "Job description saved.");
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost("analyze-cv")]
    [RequestSizeLimit(5_300_000)]
    public async Task<IActionResult> AnalyzeCv(IFormFile? resume, int? savedCv, int? targetJob, string? jobTitle, string? jobDescription)
    {
        if (!ModelState.IsValid || jobTitle?.Length > 100 || string.IsNullOrWhiteSpace(jobDescription) || jobDescription.Length > 8000)
            return Go("cv-analyzer", "Check the job title and description.");
        var description = jobDescription.Trim();
        string? text;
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
            if (mime is null || resume.Length is <= 0 or > 5_000_000 || Path.GetFileName(resume.FileName).Length > 260)
                return Go("cv-analyzer", "Choose a PDF, DOCX or TXT up to 5 MB.");
            var file = await ReadUpload(resume, mime);
            try { text = CvText.Extract(file.Content, extension)?.Trim(); }
            catch (Exception error) when (error is not OutOfMemoryException and not OperationCanceledException) { text = null; }
            if (string.IsNullOrWhiteSpace(text)) return Go("cv-analyzer", "No readable text was found. Try a text-based PDF, DOCX or TXT.");
            if (text.Length > 100000) text = text[..100000];
            resumeId = seeker.SaveResume(UserId, file, text);
        }
        else if (savedCv is int saved)
        {
            resumeId = saved;
            text = seeker.ResumeText(UserId, saved);
        }
        else return Go("cv-analyzer", "Upload a CV or choose a saved CV with readable text.");
        if (string.IsNullOrWhiteSpace(text)) return Go("cv-analyzer", "This CV has no readable text or is unavailable.");
        int? job = targetJob is int id && jobs.FindJob(UserId, id) is not null ? id : null;
        var analysis = seeker.Analyze(UserId, resumeId, job, jobTitle?.Trim() ?? "Job description", description, text);
        return analysis == 0 ? Go("cv-analyzer", "This CV is unavailable.")
            : RedirectToAction(nameof(Page), null, new { page = "cv-analyzer", analysis }, "results");
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost("delete-cv")]
    public IActionResult DeleteCv(int resume) =>
        Go("cv-analyzer", seeker.DeleteResume(UserId, resume) ? "CV deleted." : "This CV is unavailable.");

    [Authorize(Roles = "job_seeker")]
    [HttpGet("optimized-cv")]
    public IActionResult OptimizedCv(int analysis)
    {
        var result = seeker.Analyses(UserId, analysis).SingleOrDefault();
        var text = result is null ? null : CleanCv(seeker.ResumeText(UserId, result.ResumeId));
        if (text is null) return NotFound();
        Response.Headers.CacheControl = "private, no-store";
        return File(System.Text.Encoding.UTF8.GetBytes(text), "text/plain; charset=utf-8", "resume-formatted.txt");
    }

    private static string? CleanCv(string? text) => text is null ? null : string.Join("\n", text.Replace("\r", "")
        .Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0));
}
