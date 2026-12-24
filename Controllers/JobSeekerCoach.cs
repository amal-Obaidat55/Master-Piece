using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http.Features;
using System.Text.Json;
using SpeakUp.Ai;
using SpeakUp.Localization;

namespace SpeakUp.Controllers;

public partial class JobSeekerController
{
    private const string CoachStreamType = "application/x-ndjson";
    private static readonly JsonSerializerOptions CoachStreamJson = new(JsonSerializerDefaults.Web);
    [Authorize(Roles = "job_seeker")]
    [HttpGet]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult InterviewCoach() => UserId > 0 ? PageView("interview-coach") : Challenge();

    [Authorize(Roles = "job_seeker")]
    [HttpPost]
    [RequestSizeLimit(200_000)]
    public async Task<IActionResult> AskInterviewCoach([FromBody] CoachRequest? request,
        [FromServices] CoachVideoSearch videoSearch, [FromServices] OfficialResourceService officialResources,
        [FromServices] TrainingResearchService research, CancellationToken token)
    {
        if (UserId <= 0) return Challenge();
        if (!ModelState.IsValid || request is null || request.Language is not ("auto" or "ar" or "en") ||
            request.Question is not { Length: > 0 and <= 5_000 } question || string.IsNullOrWhiteSpace(question))
            return BadRequest();
        var history = (request.History ?? []).TakeLast(6).Where(turn =>
            turn is { Question.Length: > 0 and <= 5_000, Answer.Length: > 0 and <= 12_000 }).ToArray();
        Response.Headers.CacheControl = "private, no-store";
        var candidate = seeker.CoachProfile(UserId);
        if (candidate is null) return Forbid();
        var preference = UiLanguage.Preference(HttpContext);
        var wantsVideo = PracticeAi.WantsCoachVideo(question, history);
        var planUrls = wantsVideo ? seeker.CoachTrainingVideoUrls(UserId, preference) : [];
        var stream = Request.GetTypedHeaders().Accept?.Any(type => type.MediaType.Equals(CoachStreamType, StringComparison.OrdinalIgnoreCase)) == true;
        if (stream) HttpContext.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
        var reply = await ai.Coach(question.Trim(), request.Language, preference, history, candidate, wantsVideo, planUrls, videoSearch, officialResources, token,
            stream ? (section, language) => Send(new { type = "section", section, language }) : null, research,
            new CoachSession((request.Asked ?? []).TakeLast(60).Where(item => item is { Length: <= 700 }).ToArray(), request.Mock));
        if (reply is null && !Response.HasStarted) return StatusCode(StatusCodes.Status503ServiceUnavailable);
        if (!stream) return Json(reply);
        if (reply is null) await Send(new { type = "unavailable" });
        else await Send(new { type = "done", reply });
        return new EmptyResult();

        async Task Send<T>(T value)
        {
            if (!Response.HasStarted) Response.ContentType = CoachStreamType + "; charset=utf-8";
            await Response.WriteAsync(JsonSerializer.Serialize(value, CoachStreamJson) + "\n", token);
            await Response.Body.FlushAsync(token);
        }
    }

    public sealed record CoachRequest(string? Question, string? Language, CoachTurn[]? History,
        string[]? Asked = null, CoachMock? Mock = null);
}
