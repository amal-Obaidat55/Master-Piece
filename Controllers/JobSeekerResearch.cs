using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SpeakUp.Ai;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

public partial class JobSeekerController
{
    [Authorize(Roles = "job_seeker")]
    [HttpPost("research-employer")]
    public async Task<IActionResult> ResearchEmployer(EmployerResearchRequest request, int? cvId,
        [FromServices] CvEmployerResearchService cvResearch)
    {
        Response.Headers.CacheControl = "private, no-store";
        var arabic = SpeakUp.Localization.UiLanguage.IsArabic(request.Language ?? SpeakUp.Localization.UiLanguage.Current(HttpContext));
        if (!ModelState.IsValid)
        {
            var field = ModelState.First(item => item.Value?.Errors.Count > 0).Key.Split('.').Last();
            return BadRequest(new { field, message = arabic ? $"تحقق من حقل {field}: القيمة طويلة أو غير صالحة." : $"Check {field}: the value is too long or invalid." });
        }
        if (EmployerResearchService.Validate(request) is { } error)
            return BadRequest(new { field = error.Field, message = arabic ? error.Arabic : error.English });
        var cvOnly = request.Purpose == "cv";
        var page = cvOnly ? "/job seeker/cv-analyzer.html" : "/job seeker/interview-setup.html";
        var reason = admin.DisabledPage(page);
        if (reason is not null || !admin.Settings("platform").On(cvOnly ? "seeker-cv" : "seeker-practice", true))
            return StatusCode(503, new { message = reason ?? "This feature is disabled by the administrator." });
        var research = cvOnly
            ? await cvResearch.Research(UserId, request, HttpContext.RequestAborted)
            : employerResearch.Enabled
                ? await employerResearch.Research(UserId, request, HttpContext.RequestAborted)
                : null;
        // Company name research should still work when the sourced OpenAI path is not
        // configured or temporarily unavailable. Fall back to public web sources + Ollama.
        if (!cvOnly && research is null && !HttpContext.RequestAborted.IsCancellationRequested)
            research = await cvResearch.Research(UserId, request, HttpContext.RequestAborted);
        if (cvOnly && HttpContext.RequestAborted.IsCancellationRequested) return new EmptyResult();
        if (research is null)
            return StatusCode(503, new { message = cvOnly
                ? arabic ? "تعذر إكمال البحث. تأكد أن Ollama يعمل، وأضف موقع الشركة أو الصق نص الإعلان إذا كان الرابط مغلقًا." : "Could not complete research. Check Ollama is running, add the company website, or paste the posting text if the link is private."
                : arabic ? "تعذر إكمال تحليل الشركة. تأكد أن Ollama يعمل، وأضف موقع الشركة أو الصق وصف الوظيفة." : "Could not complete company research. Check Ollama is running, add the company website, or paste the job description." });
        var cv = cvId is int id ? seeker.ResumeText(UserId, id) ?? "" : "";
        var keywords = research.Keywords.Select(keyword => new
        {
            keyword, found = !string.IsNullOrWhiteSpace(cv) && EmployerText.MentionsSkill(cv, keyword)
        });
        return Json(new { research, keywords, cvChecked = !string.IsNullOrWhiteSpace(cv) });
    }
}
