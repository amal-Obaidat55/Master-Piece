using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http.Features;
using System.Text.Json;
using SpeakUp.Ai;
using SpeakUp.Localization;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

public partial class JobSeekerController
{
    [Authorize(Roles = "job_seeker")]
    [HttpPost("prepare-training-lesson")]
    public async Task<IActionResult> PrepareTrainingLesson([FromForm] int item, [FromServices] TrainingTutorService tutor,
        CancellationToken token)
    {
        if (!ModelState.IsValid || item <= 0) return BadRequest();
        var task = seeker.Training(UserId, item: item).SingleOrDefault();
        if (task is null) return NotFound();
        var settings = task.InterviewId is int interview ? seeker.Room(UserId, interview)?.Settings : null;
        var candidate = seeker.CoachProfile(UserId);
        static string? Clip(string? text, int limit) => text is null ? null : text[..Math.Min(text.Length, limit)];
        var context = new TrainingTutorContext(settings?.JobTitle ?? candidate?.TargetRole, settings?.LevelId,
            settings?.DifficultyId, settings?.TypeId ?? task.InterviewType, Clip(settings?.JobDescription, 2500),
            Clip(candidate?.ProfileSummary, 1400), settings?.CvId is int cv ? Clip(seeker.ResumeText(UserId, cv), 2000) : null,
            Clip(settings?.EmployerResearch?.InterviewContext, 2000));
        return await PrepareTrainingResponse(task, context, tutor, token);
    }

    private async Task<IActionResult> PrepareTrainingResponse(TrainingItem task, TrainingTutorContext context,
        TrainingTutorService tutor, CancellationToken token)
    {
        Response.Headers.CacheControl = "private, no-store";
        var stream = Request.GetTypedHeaders().Accept?.Any(type =>
            type.MediaType.Equals(CoachStreamType, StringComparison.OrdinalIgnoreCase)) == true;
        if (stream) HttpContext.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
        var prepared = await tutor.Prepare(UserId, task, context, UiLanguage.Preference(HttpContext), token,
            stream ? progress => Send(new { type = "progress", progress }) : null);
        if (token.IsCancellationRequested) return new EmptyResult();
        if (prepared is not { } ready)
        {
            if (!stream) return StatusCode(503, new { error = tutor.Failure });
            await Send(new { type = "error", error = tutor.Failure });
            return new EmptyResult();
        }
        var session = ready.Session;
        if (task.Status == "not_started") seeker.SetTraining(UserId, task.Id, "in_progress");
        var payload = new { sessionId = ready.Id, session.Language, session.InterviewSkill, session.NeedsVoicePractice, session.Round, session.Question,
            session.Completed, lesson = new { session.Lesson.Analysis, session.Lesson.Explanation, session.Lesson.Steps,
                session.Lesson.Example, session.Lesson.Scenario, criteria = session.Lesson.Criteria.Select(criterion => criterion.Description) },
            sources = session.Sources.Select(source => LearningResources.Resource(source.Topic, session.Language)),
            lastFeedback = session.Feedback.LastOrDefault() };
        if (!stream) return Json(payload);
        await Send(new { type = "done", lesson = payload });
        return new EmptyResult();

        async Task Send<T>(T value)
        {
            if (!Response.HasStarted) Response.ContentType = CoachStreamType + "; charset=utf-8";
            await Response.WriteAsync(JsonSerializer.Serialize(value, CoachStreamJson) + "\n", token);
            await Response.Body.FlushAsync(token);
        }
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost("training-practice")]
    [RequestSizeLimit(4_300_000)]
    public async Task<IActionResult> TrainingPractice([FromForm] int item, [FromForm] string? sessionId,
        [FromForm] int round, [FromForm] string? answer, IFormFile? audio, [FromServices] TrainingTutorService tutor, CancellationToken token)
    {
        if (!ModelState.IsValid || item <= 0 || round <= 0 || answer?.Length > 6000 ||
            (audio is null && answer?.Trim().Length is not (>= 20 and <= 6000))) return BadRequest();
        var task = seeker.Training(UserId, item: item).SingleOrDefault();
        if (task is null) return NotFound();
        var session = tutor.Find(sessionId, UserId, task);
        if (session is null) return Conflict(new { error = "session-expired" });
        return await ReviewTrainingResponse(task, session, round, answer, audio, tutor, token);
    }

    private async Task<IActionResult> ReviewTrainingResponse(TrainingItem task, TrainingTutorSession session, int round,
        string? answer, IFormFile? audio, TrainingTutorService tutor, CancellationToken token)
    {
        Response.Headers.CacheControl = "private, no-store";
        var stream = Request.GetTypedHeaders().Accept?.Any(type =>
            type.MediaType.Equals(CoachStreamType, StringComparison.OrdinalIgnoreCase)) == true;
        if (stream) HttpContext.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(240));
        async Task Send<T>(T value)
        {
            if (!Response.HasStarted) Response.ContentType = CoachStreamType + "; charset=utf-8";
            await Response.WriteAsync(JsonSerializer.Serialize(value, CoachStreamJson) + "\n", token);
            await Response.Body.FlushAsync(token);
        }
        Task Progress(string stage, int percent, int remaining) => stream ? Send(new { type = "progress",
            progress = new TrainingPreparationProgress(stage, percent, (int)watch.Elapsed.TotalSeconds,
                (int)watch.Elapsed.TotalSeconds + remaining) }) : Task.CompletedTask;
        async Task<IActionResult> Failed(string error, int status = 503)
        {
            if (token.IsCancellationRequested) return new EmptyResult();
            HttpContext.RequestServices.GetService<ILogger<JobSeekerController>>()?.LogWarning(
                "Training answer review stopped ({Reason}) for task {Task}, round {Round}, audio={Audio}, after {Seconds}s.",
                error, task.Id, round, audio is not null, (int)watch.Elapsed.TotalSeconds);
            var transcript = audio is not null ? answer : null;
            if (!stream) return StatusCode(status, new { error, transcript });
            await Send(new { type = "error", error, transcript });
            return new EmptyResult();
        }
        await Progress("checking-answer", 5, audio is null ? 75 : 120);
        TrainingVoiceFeedback? voice = null;
        if (audio is not null)
        {
            if (audio.Length is < 44 or > 4_000_000 || audio.ContentType != "audio/wav") return await Failed("recording-format", 400);
            var recording = await ReadUpload(audio, "audio/wav");
            if (!ValidWave(recording.Content)) return await Failed("recording-format", 400);
            await Progress("transcribing-answer", 15, 120);
            answer = await ai.Transcribe(recording.Content, "audio/wav", session.Language, deadline.Token, session.Question);
            if (deadline.IsCancellationRequested) return await Failed("timeout");
            if (string.IsNullOrWhiteSpace(answer) || answer.Count(char.IsLetterOrDigit) < 2)
                return await Failed("transcription");
            if (answer.Length > 6000) return await Failed("answer-length", 400);
            voice = TrainingVoiceFeedback.Measure(recording.Content, answer, session.NeedsVoicePractice);
        }
        var feedback = await tutor.Assess(session, round, answer!, deadline.Token, voice,
            stream ? progress => Progress(progress.Stage, progress.Percent,
                Math.Max(10, progress.EstimatedTotalSeconds - progress.ElapsedSeconds)) : null);
        if (token.IsCancellationRequested) return new EmptyResult();
        if (feedback is null) return await Failed(deadline.IsCancellationRequested ? "timeout" : tutor.Failure,
            tutor.Failure is "busy" or "stale-round" ? 409 : 503);
        if (feedback.Complete)
        {
            if (!seeker.CompleteTraining(UserId, task.Id, feedback.Score, session.Task.MemberIds))
                return await Failed("session-expired", 409);
            session.Completed = true;
        }
        var result = new { feedback, session.Round, session.Question };
        if (!stream) return Json(result);
        await Progress("answer-ready", 100, 0);
        await Send(new { type = "done", result });
        return new EmptyResult();
    }
}
