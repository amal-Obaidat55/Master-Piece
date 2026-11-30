using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

public partial class JobSeekerController
{
    private IActionResult Setup(int? interview, int? analysis)
    {
        PracticeSetup? previous = null;
        if (interview.HasValue)
        {
            var saved = seeker.Room(UserId, interview.Value);
            if (saved is null) return NotFound();
            previous = saved.Settings;
        }
        if (analysis.HasValue)
        {
            var result = seeker.Analyses(UserId, analysis).SingleOrDefault();
            if (result is null) return NotFound();
            previous = new PracticeSetup { JobTitle = result.Title ?? "", JobDescription = result.Description, CvId = result.ResumeId };
        }
        ViewData["Options"] = admin.Options().Where(item => item.Active).ToArray();
        ViewData["Settings"] = admin.Settings("general");
        ViewData["Platform"] = admin.Settings("platform");
        ViewData["Schedule"] = admin.Settings("schedule");
        ViewData["Templates"] = admin.Content("job-description:").Where(item => item.Published).ToArray();
        ViewData["Resumes"] = seeker.Resumes(UserId);
        ViewData["Profile"] = seeker.Profile(UserId);
        return PageView("interview-setup", previous);
    }

    private IActionResult Room(int? id)
    {
        if (id is null)
        {
            var current = seeker.Interviews(UserId).FirstOrDefault(item => item.CanOpen);
            return current is null ? Go("interview-setup") : Go("interview-room", interview: current.Id);
        }
        var room = seeker.Room(UserId, id.Value);
        if (room is null) return NotFound();
        if (room.Interview.Status == "completed") return Go("report", interview: id);
        if (!room.Interview.CanOpen) return Go("history", "This practice session is not ready to start.");
        if (room.Questions.Count == 0)
        {
            seeker.EnsureQuestions(UserId, id.Value, Questions(room.Settings));
            room = seeker.Room(UserId, id.Value);
        }
        return room is null ? NotFound() : room.Questions.Count == 0
            ? Go("history", "No practice questions are available in that language.") : PageView("interview-room", room);
    }

    private IActionResult Report(int? id)
    {
        id ??= seeker.Interviews(UserId).FirstOrDefault(item => item.HasReport)?.Id;
        if (!id.HasValue) return Go("history", "Complete a practice interview to open its report.");
        var report = admin.Report(id.Value, UserId);
        return report is null ? NotFound() : PageView("report", report);
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost("schedule-practice")]
    public IActionResult SchedulePractice(PracticeSetup setup)
    {
        var limits = admin.Settings("general");
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(setup.JobTitle) || setup.Mode is not ("now" or "schedule") ||
            setup.DurationMin < Limit(limits, "durationMin2", 5) || setup.DurationMin > Limit(limits, "durationMax", 60) ||
            setup.QuestionCount < Limit(limits, "questionsMin", 3) || setup.QuestionCount > Math.Min(40, Limit(limits, "questionsMax", 20)) ||
            setup.ReminderMin is not (0 or 15 or 60 or 1440) ||
            (setup.Mode == "schedule" && !IsFuture(setup.ScheduledUtc)))
            return Go("interview-setup", "Check the interview title, limits and schedule.");

        setup.TypeId = setup.TypeId is "technical" or "behavioral" or "job_specific" ? setup.TypeId : "general";
        setup.LanguageId ??= seeker.Profile(UserId).LanguageId;
        if (setup.LanguageId == "") setup.LanguageId = "en";
        var options = admin.Options();
        if (!options.Any(option => option.Type == "language" && option.Active && option.Value == setup.LanguageId))
            return Go("interview-setup", "Choose an available interview language.");
        if (setup.Mode == "now") setup.ScheduledUtc = null;
        if (!admin.Settings("schedule").On("reminder", true)) setup.ReminderMin = 0;
        var questions = Questions(setup);
        if (questions.Count == 0) return Go("interview-setup", "No practice questions are available in that language.");
        var id = seeker.Start(UserId, setup, questions, DailyLimit());
        if (id is null) return Go("interview-setup", "Check the selected CV or your daily interview limit.");
        return setup.Mode == "schedule"
            ? Go("history", "Interview scheduled.")
            : Go("interview-room", interview: id);
    }

    private IReadOnlyList<PracticeQuestion> Questions(PracticeSetup setup)
    {
        var language = setup.LanguageId ?? "en";
        var fallback = admin.Settings("platform").Get("fallback-bank", "General interview").Split(' ')[0].ToLowerInvariant();
        var cv = setup.CvId is int id ? seeker.ResumeText(UserId, id) : null;
        var context = CvText.Terms($"{setup.Focus} {setup.JobDescription} {cv} {setup.JobTitle}");
        var questions = admin.Questions().Where(item => item.Active && (item.Language == language || item.Language is null && language == "en"))
            .OrderByDescending(item => item.Type == setup.TypeId)
            .ThenByDescending(item => context.Count(term => EmployerText.MentionsSkill($"{item.Text} {item.Tags}", term)))
            .ThenByDescending(item => item.Type == fallback)
            .ThenByDescending(item => item.Difficulty == setup.DifficultyId)
            .ThenByDescending(item => item.Seniority == setup.LevelId)
            .Select(item => new PracticeQuestion(0, item.Id, item.Text, item.Hint, Math.Clamp(item.Limit ?? 120, 15, 600)))
            .ToList();
        if (questions.Count == 0 && language is "en" or "ar")
        {
            var prompts = language == "ar"
                ? new[] { "عرّف عن نفسك وخبرتك المرتبطة بالدور.", "احكِ عن تحدٍ واجهته وكيف تعاملت معه.", "اذكر مثالًا على تعاونك مع فريق وما كانت النتيجة.", "ما المهارة التي تريد تطويرها ولماذا؟" }
                : new[] { "Introduce yourself and connect your experience to this role.", "Describe a challenge and how you approached it.", "Share an example of teamwork and explain the outcome.", "What skill would you like to develop and why?" };
            questions.AddRange(prompts.Select(text => new PracticeQuestion(0, null, text, null, 120)));
        }
        return questions.Take(Math.Clamp(setup.QuestionCount, 1, 40)).ToArray();
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost("finish-practice")]
    [RequestSizeLimit(35_000_000)]
    public async Task<IActionResult> FinishPractice(int interview, int seconds, bool draft, int position)
    {
        var room = seeker.Room(UserId, interview);
        if (room is null) return NotFound();
        if (room.Interview.Status == "completed") return Go("report", interview: interview);
        if (!room.Interview.CanOpen || room.Questions.Count == 0) return Go("history", "This practice cannot be completed.");
        var form = await Request.ReadFormAsync();
        var answers = new List<PracticeAnswer>();
        for (var index = 0; index < room.Questions.Count; index++)
        {
            var text = form[$"answer{index}"].ToString().Trim();
            if (text.Length > 12000) return BadRequest("An answer is too long.");
            var audio = form.Files.GetFile($"audio{index}");
            SeekerFile? recording = null;
            if (audio is not null)
            {
                if (audio.Length is <= 0 or > 5_000_000 ||
                    audio.ContentType.Split(';')[0] is not ("audio/webm" or "audio/ogg" or "audio/mp4"))
                    return BadRequest("The audio format or size is unsupported.");
                recording = await ReadUpload(audio, audio.ContentType.Split(';')[0]);
                if (!ValidRecording(recording)) return BadRequest("Invalid recording.");
            }
            answers.Add(new PracticeAnswer(string.IsNullOrEmpty(text) ? null : text, recording?.Content, recording?.Type));
        }
        var finished = seeker.Finish(UserId, room, answers, Math.Clamp(seconds, 0, room.Settings.DurationMin * 60),
            draft, Math.Clamp(position, 0, room.Questions.Count - 1));
        if (draft && finished) return Go("dashboard", "Your progress was saved.");
        if (!finished && seeker.Room(UserId, interview)?.Interview.Status != "completed")
            return Go("history", "This practice could not be completed.");
        return Go("report", interview: interview);
    }

    [Authorize(Roles = "job_seeker,admin")]
    [HttpGet("practice-recording")]
    public IActionResult PracticeRecording(int answer)
    {
        var file = seeker.Recording(answer, User.IsInRole("admin") ? null : UserId);
        if (file is null) return NotFound();
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(file.Content, file.Type, enableRangeProcessing: true);
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost("practice-action")]
    public IActionResult PracticeAction(int interview, string action, DateTimeOffset? scheduledUtc, string? page)
    {
        var saved = action switch
        {
            "cancel" => seeker.Cancel(UserId, interview),
            "delete" => seeker.DeletePractice(UserId, interview),
            "reschedule" when IsFuture(scheduledUtc) && admin.Settings("schedule").On("allow-reschedule", true) =>
                seeker.Reschedule(UserId, interview, scheduledUtc!.Value.UtcDateTime, DailyLimit()),
            _ => false
        };
        return Go(page == "dashboard" ? "dashboard" : "history", saved ? "Practice updated." : "This practice could not be updated.");
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost("repeat-practice")]
    public IActionResult RepeatPractice(int interview, string when, DateTimeOffset? scheduledUtc, int reminderMin)
    {
        var room = seeker.Room(UserId, interview);
        if (room is null) return NotFound();
        if (when is not ("now" or "schedule") || (when == "schedule" && !IsFuture(scheduledUtc)))
            return Go("report", "Choose a future date and time.", interview);
        room.Settings.ScheduledUtc = when == "schedule" ? scheduledUtc : null;
        room.Settings.ReminderMin = when == "schedule" && reminderMin is 15 or 60 or 1440 &&
            admin.Settings("schedule").On("reminder", true) ? reminderMin : 0;
        var questions = room.Questions.Count > 0 ? room.Questions : Questions(room.Settings);
        if (questions.Count == 0) return Go("report", "No practice questions are available in that language.", interview);
        var id = seeker.Start(UserId, room.Settings, questions, DailyLimit());
        if (!id.HasValue) return Go("report", "Check your daily interview limit or the attached CV.", interview);
        return when == "schedule" ? Go("history", "Interview scheduled.") : Go("interview-room", interview: id);
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost("training-status")]
    public IActionResult TrainingStatus(int item, string status)
    {
        if (status is not ("not_started" or "in_progress" or "completed")) return BadRequest();
        return Go("ai-training-plan", seeker.SetTraining(UserId, item, status) ? "Training progress updated." : "This task is unavailable.");
    }

    private int DailyLimit() => Limit(admin.Settings("schedule"), "max-sessions", int.MaxValue);
    private static int Limit(AdminSettings settings, string name, int fallback) =>
        int.TryParse(settings.Get(name).Split(' ')[0], out var value) && value > 0 ? value : fallback;
    private static bool IsFuture(DateTimeOffset? date) => date > DateTimeOffset.UtcNow.AddMinutes(4);
    private static bool ValidRecording(SeekerFile file) => file.Type switch
    {
        "audio/webm" => file.Content.AsSpan().StartsWith(new byte[] { 0x1a,0x45,0xdf,0xa3 }),
        "audio/ogg" => file.Content.AsSpan().StartsWith("OggS"u8),
        "audio/mp4" => file.Content.Length > 8 && file.Content.AsSpan(4).StartsWith("ftyp"u8),
        _ => false
    };
}
