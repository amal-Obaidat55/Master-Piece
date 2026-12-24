using System.Collections.Concurrent;
using System.Buffers.Binary;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SpeakUp.Ai;
using SpeakUp.Localization;
using SpeakUp.Models;

namespace SpeakUp.Controllers;

public partial class JobSeekerController
{
    private static readonly ConcurrentDictionary<int, byte> RunningReviews = new();

    private IActionResult Setup(int? interview, int? analysis, int? application)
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
            previous = new PracticeSetup { JobTitle = result.Title is "CV review" ? "" : result.Title ?? "", JobDescription = result.Description, CvId = result.ResumeId,
                CompanyName = result.Review?.CompanyName, CompanyWebsite = result.Review?.CompanyWebsite, JobPostingUrl = result.Review?.JobPostingUrl };
            previous.EmployerResearch = result.Review?.EmployerResearch;
            previous.CompanyName ??= previous.EmployerResearch?.CompanyName;
        }
        if (application is int applicationId)
        {
            var target = jobs.CandidateApplicationDetails(UserId, applicationId);
            if (target is null) return NotFound();
            var appointment = employer.Interviews(UserId, forCandidate: true, applicationId)
                .FirstOrDefault(item => item.Status is "confirmed" or "pending" && item.Starts > DateTime.UtcNow);
            var description = ApplicationDescription(target, CvPolicy().DescriptionLimit);
            previous = new PracticeSetup
            {
                JobTitle = target.Title[..Math.Min(target.Title.Length, 100)], JobDescription = description, TypeId = "job_specific",
                CvId = seeker.ReviewedCv(UserId, target.ResumeId), ApplicationId = target.Id,
                CompanyName = target.Company[..Math.Min(target.Company.Length, 160)], JobPostingUrl = target.PostingUrl,
                EmployerResearch = target.Research,
                RealInterviewDate = appointment is null ? null : TrainingSchedule.CalendarDate(DateTime.SpecifyKind(appointment.Starts, DateTimeKind.Utc))
            };
        }
        if (previous is not null) previous.CvId ??= seeker.ReviewedCv(UserId);
        else ViewData["DefaultCvId"] = seeker.ReviewedCv(UserId);
        ViewData["Options"] = admin.Options().Where(PracticeDefaults.IsPracticeOption).ToArray();
        ViewData["Settings"] = admin.Settings("general");
        ViewData["Platform"] = admin.Settings("platform");
        ViewData["Schedule"] = admin.Settings("schedule");
        ViewData["Templates"] = admin.Content("job-description:").Where(item => item.Published).ToArray();
        ViewData["Resumes"] = seeker.Resumes(UserId);
        ViewData["Journey"] = seeker.Journey(UserId);
        ViewData["Profile"] = seeker.Profile(UserId);
        ViewData["AiEnabled"] = ai.Enabled;
        return PageView("interview-setup", previous);
    }

    private async Task<IActionResult> Room(int? id)
    {
        if (id is null)
        {
            var current = seeker.Interviews(UserId).FirstOrDefault(item => item.CanOpen);
            return current is null ? Go(nameof(InterviewSetup)) : Go(nameof(InterviewRoom), interview: current.Id);
        }
        var room = seeker.Room(UserId, id.Value);
        if (room is null) return NotFound();
        if (room.Interview.Status == "completed") return Go(nameof(Report), interview: id);
        if (!room.Interview.CanOpen) return Go(nameof(History), "This practice session is not ready to start.");
        UiLanguage.FollowInterview(HttpContext, room.Settings.LanguageId);
        if (room.Questions.Count == 0)
        {
            var (questions, model) = await GenerateQuestions(room.Settings);
            if (questions.Count != room.Settings.QuestionCount)
                return Go(nameof(History), "There aren’t enough questions in the selected language. Try a different language or a lower count.");
            seeker.EnsureQuestions(UserId, id.Value, questions, model);
            room = seeker.Room(UserId, id.Value);
        }
        if (room?.ReviewPending == true) return PageView("practice-review", room);
        if (room is not null) room = await FormalizeCurrentQuestion(room);
        ViewData["AiEnabled"] = ai.Enabled;
        ViewData["LocalVoice"] = ai.LocalVoice;
        return room is null ? NotFound() : room.Questions.Count == 0
            ? Go(nameof(History), "No practice questions are available in that language.") : PageView("interview-room", room);
    }

    private IActionResult PracticeReport(int? id)
    {
        id ??= seeker.Interviews(UserId).FirstOrDefault(item => item.HasReport)?.Id;
        if (!id.HasValue) return Go(nameof(History), "Complete a practice interview to open its report.");
        var report = admin.Report(id.Value, UserId);
        if (report is null) return NotFound();
        ViewData["Journey"] = seeker.Journey(UserId);
        UiLanguage.FollowInterview(HttpContext, report.LanguageId);
        return PageView("report", report);
    }

    private async Task<PracticeRoom> FormalizeCurrentQuestion(PracticeRoom room)
    {
        if (room.ReviewPending || room.Questions.ElementAtOrDefault(room.Position) is not { } current || current.HasRecording ||
            !string.IsNullOrWhiteSpace(current.SavedText) || !string.IsNullOrWhiteSpace(current.SavedTranscript)) return room;
        var invalid = !InterviewQuestionLogic.Natural(current.Text, current.ResumeAnchor) ||
            !InterviewQuestionLogic.GroundsPastWorkClaim(current.Text, current.ResumeAnchor) ||
            room.Settings.TypeId == "behavioral" && !InterviewQuestionLogic.IsHrQuestion(current.Text);
        if (invalid)
        {
            var cv = room.Settings.CvId is int cvId ? seeker.ResumeText(UserId, cvId) : null;
            var otherQuestions = room.Questions.Where((_, index) => index != room.Position).Select(item => item.Text).ToArray();
            var replacement = BankQuestions(room.Settings, cv, otherQuestions, prioritizeBank: true)
                .FirstOrDefault(item => !InterviewQuestionLogic.Repeats(item.Text, otherQuestions));
            if (replacement is not null)
            {
                seeker.RephrasePendingQuestion(UserId, room.Interview.Id, room.Position, current, replacement);
                return seeker.Room(UserId, room.Interview.Id) ?? room;
            }
        }
        if (!UiLanguage.IsArabic(room.Settings.LanguageId) ||
            ArabicInterviewText.IsFormal(current.Text) && (current.Hint is null || ArabicInterviewText.IsFormal(current.Hint))) return room;
        var formal = await ai.FormalArabicQuestion(current, HttpContext.RequestAborted);
        if (formal is null || formal.Text == current.Text && formal.Hint == current.Hint) return room;
        seeker.RephrasePendingQuestion(UserId, room.Interview.Id, room.Position, current, formal);
        return seeker.Room(UserId, room.Interview.Id) ?? room;
    }

    [Authorize(Roles = "job_seeker")]
    [HttpGet]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> QuestionSpeech(int interview, int question, [FromServices] EdgeTts speech)
    {
        if (!ModelState.IsValid || interview <= 0 || question <= 0) return BadRequest();
        var room = seeker.Room(UserId, interview);
        if (room is null || !room.Interview.CanOpen || room.ReviewPending ||
            room.Questions.ElementAtOrDefault(room.Position) is not { } current || current.Id != question)
            return NotFound();

        var audio = await speech.Synthesize(current.Text, room.Settings.LanguageId, HttpContext.RequestAborted);
        if (HttpContext.RequestAborted.IsCancellationRequested) return new EmptyResult();
        return audio is null ? StatusCode(StatusCodes.Status503ServiceUnavailable) : File(audio, "audio/mpeg", enableRangeProcessing: true);
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost]
    public async Task<IActionResult> SchedulePractice(PracticeSetup setup)
    {
        var journey = seeker.Journey(UserId);
        if (journey.Step == CandidateJourneyStep.Training)
            return Go(nameof(AiTrainingPlan), "Complete all training tasks before taking the follow-up interview.", journey.InterviewId);
        var general = admin.Settings("general");
        var schedule = admin.Settings("schedule");
        var limits = new PracticeDefaults(general, admin.Settings("platform"), schedule);
        IActionResult SetupError(string message)
        {
            if (setup.ApplicationId is not int application) return Go(nameof(InterviewSetup), message);
            TempData["PageMessage"] = message;
            return RedirectToAction(nameof(InterviewSetup), new { application });
        }
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(setup.JobTitle) || setup.Mode is not ("now" or "schedule") ||
            setup.DurationMin < limits.MinDuration || setup.DurationMin > limits.MaxDuration ||
            setup.QuestionCount < limits.MinQuestions || setup.QuestionCount > limits.MaxQuestions ||
            setup.JobDescription?.Length > new CvAnalysisPolicy(general, new()).DescriptionLimit ||
            setup.ReminderMin is not (0 or 15 or 60 or 1440) ||
            (setup.Mode == "schedule" && !IsFuture(setup.ScheduledUtc)))
            return SetupError("Check the interview title, limits and schedule.");

        var options = admin.Options().Where(PracticeDefaults.IsPracticeOption).ToArray();
        bool Available(string type, string? value) => options.Any(option => option.Type == type && option.Value == value);
        if (!Available("interview_type", setup.TypeId) ||
            (setup.LevelId is not null && !Available("level", setup.LevelId)) ||
            (setup.DifficultyId is not null && !Available("difficulty", setup.DifficultyId)))
            return SetupError("Choose an available interview type, experience level and difficulty.");
        if (string.IsNullOrWhiteSpace(setup.LanguageId))
        {
            var preferredLanguage = seeker.Profile(UserId).LanguageId;
            setup.LanguageId = string.IsNullOrWhiteSpace(preferredLanguage) ? limits.Language(UiLanguage.Preference(HttpContext)) : preferredLanguage;
        }
        if (!Available("language", setup.LanguageId))
            return SetupError("Choose an available interview language.");
        if (setup.Mode == "now") setup.ScheduledUtc = null;
        if (!schedule.On("reminder", true)) setup.ReminderMin = 0;
        var firstTrainingDay = setup.ScheduledUtc is { } scheduled ? TrainingSchedule.CalendarDate(scheduled) : TrainingSchedule.Today;
        if (setup.RealInterviewDate?.Date < firstTrainingDay)
            return SetupError("Choose a real interview date on or after the practice day.");
        setup.CvId = seeker.ReviewedCv(UserId, setup.CvId);
        if (setup.CvId is null) return Go(nameof(CvAnalyzer), "Analyze the selected CV before starting your practice.");
        if (setup.ApplicationId is int application)
        {
            var target = jobs.CandidateApplicationDetails(UserId, application);
            if (target is null) return NotFound();
            if (string.Equals(setup.JobPostingUrl, target.PostingUrl, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(setup.CompanyName, target.Company[..Math.Min(target.Company.Length, 160)], StringComparison.OrdinalIgnoreCase))
                setup.EmployerResearch = target.Research;
        }
        if (setup.EmployerResearch is null && (!string.IsNullOrWhiteSpace(setup.JobPostingUrl) ||
            (setup.ApplicationId is null && !string.IsNullOrWhiteSpace(setup.CompanyName))))
        {
            var researchRequest = new EmployerResearchRequest { CompanyName = setup.CompanyName, CompanyWebsite = setup.CompanyWebsite,
                JobPostingUrl = setup.JobPostingUrl, JobTitle = setup.JobTitle, Language = setup.LanguageId };
            if (!EmployerResearchService.Valid(researchRequest)) return SetupError("Check the company website and public LinkedIn URL.");
            setup.EmployerResearch = await employerResearch.Research(UserId, researchRequest, HttpContext.RequestAborted);
            if (setup.EmployerResearch is null) TempData["PageMessage"] = "Company research is unavailable. Practice uses your job description and CV.";
            if (string.IsNullOrWhiteSpace(setup.JobDescription) && setup.EmployerResearch?.PostingAccessible == true)
                setup.JobDescription = setup.EmployerResearch.JobDescription[..Math.Min(new CvAnalysisPolicy(general, new()).DescriptionLimit, setup.EmployerResearch.JobDescription.Length)];
            if (!string.IsNullOrWhiteSpace(setup.JobPostingUrl) && string.IsNullOrWhiteSpace(setup.JobDescription))
                return SetupError("The job post could not be read. Paste its text before starting the interview.");
        }
        if (setup.ScheduledUtc is not null)
            return SaveScheduledPractice(setup, nameof(InterviewSetup));

        var (questions, model) = await GenerateQuestions(setup);
        if (questions.Count != setup.QuestionCount)
            return SetupError("There aren’t enough questions in the selected language. Try a different language or a lower count.");
        var id = seeker.Start(UserId, setup, questions, DailyLimit(), model);
        if (id is null) return SetupError("Check the selected CV or your daily interview limit.");
        return Go(nameof(InterviewRoom), interview: id);
    }

    private IActionResult SaveScheduledPractice(PracticeSetup setup, string returnPage, int? previousInterview = null)
    {
        var id = seeker.Start(UserId, setup, [], DailyLimit(), questionModel: null);
        return id.HasValue
            ? Go(nameof(History), "Interview scheduled.")
            : Go(returnPage, "Check the selected CV or your daily interview limit.", previousInterview);
    }

    private async Task<(IReadOnlyList<PracticeQuestion> Questions, string? Model)> GenerateQuestions(PracticeSetup setup)
    {
        var cv = setup.CvId is int id ? seeker.ResumeText(UserId, id) : null;
        var recentQuestions = seeker.RecentPracticeQuestions(UserId, setup);
        var questionBank = admin.Questions().Where(item => item.Active && BankTypeMatches(setup.TypeId, item.Type) &&
                (item.Language == setup.LanguageId || (setup.LanguageId?.StartsWith("en", StringComparison.OrdinalIgnoreCase) == true && item.Language is null or "en") ||
                 (UiLanguage.IsArabic(setup.LanguageId) && item.Language == "ar")))
            .Where(item => !UiLanguage.IsArabic(setup.LanguageId) || ArabicInterviewText.IsFormal(item.Text))
            .Select(item => item.Text).Distinct(StringComparer.OrdinalIgnoreCase).Take(40).ToArray();
        var instructions = admin.Settings("prompt-live").Get("agent-prompt");
        if (await ai.Questions(setup, cv, HttpContext.RequestAborted, instructions, recentQuestions, questionBank) is { } generated)
            return (generated.Questions, generated.Model);
        return (BankQuestions(setup, cv, recentQuestions), null);
    }

    private IReadOnlyList<PracticeQuestion> BankQuestions(PracticeSetup setup, string? cv, IReadOnlyList<string>? recentQuestions = null,
        bool prioritizeBank = false)
    {
        var language = setup.LanguageId ?? "en";
        var fallback = PracticeDefaults.BankCategory(admin.Settings("platform"), admin.Options());
        var context = CvText.Terms($"{setup.Focus} {setup.JobDescription} {cv} {setup.JobTitle}");
        var arabic = UiLanguage.IsArabic(language);
        var english = language.Equals("en", StringComparison.OrdinalIgnoreCase) || language.StartsWith("en-", StringComparison.OrdinalIgnoreCase);
        var bank = admin.Questions().Where(item => item.Active && BankTypeMatches(setup.TypeId, item.Type) &&
                (item.Language == language || (english && item.Language is null or "en") || (arabic && item.Language == "ar")))
            .Where(item => !arabic || ArabicInterviewText.IsFormal(item.Text))
            .OrderByDescending(item => fallback.Length > 0 && item.Type == fallback)
            .ThenByDescending(item => item.Type == setup.TypeId)
            .ThenByDescending(item => context.Count(term => EmployerText.MentionsSkill($"{item.Text} {item.Tags}", term)))
            .ThenByDescending(item => item.Difficulty == setup.DifficultyId)
            .ThenByDescending(item => item.Seniority == setup.LevelId)
            .ThenBy(_ => Random.Shared.Next())
            .DistinctBy(item => item.Text.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(item => new PracticeQuestion(0, item.Id, item.Text,
                !arabic || ArabicInterviewText.IsFormal(item.Hint) ? item.Hint : null, Math.Clamp(item.Limit ?? 120, 15, 600)))
            .Where(item => setup.TypeId != "behavioral" || InterviewQuestionLogic.IsHrQuestion(item.Text))
            .Where(item => !InterviewQuestionLogic.Repeats(item.Text, recentQuestions ?? []));
        var resumePlan = PracticeAi.ResumeQuestionPlan(setup, cv).Where(item => !InterviewQuestionLogic.Repeats(item.Text, recentQuestions ?? []))
            .OrderBy(_ => Random.Shared.Next());
        var questions = (prioritizeBank ? bank.Concat(resumePlan) : resumePlan.Concat(bank))
            .DistinctBy(item => item.Text.Trim(), StringComparer.OrdinalIgnoreCase).ToList();
        var count = Math.Clamp(setup.QuestionCount, 1, 40);
        if (questions.Count < count && (arabic || english))
        {
            var seen = questions.Select(question => question.Text.Trim()).Concat(recentQuestions ?? [])
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var prompts = arabic ? ArabicPracticeQuestions.ForType(setup.TypeId) : EnglishPracticeQuestions.ForType(setup.TypeId);
            questions.AddRange(prompts.Where(text => (setup.TypeId != "behavioral" || InterviewQuestionLogic.IsHrQuestion(text)) &&
                    !InterviewQuestionLogic.Repeats(text, recentQuestions ?? []) && seen.Add(text))
                .Take(count - questions.Count)
                .Select(text => new PracticeQuestion(0, null, text, null, 120)));
        }
        return questions.Take(count).ToArray();
    }

    private static bool BankTypeMatches(string? selected, string? category) => selected switch
    {
        "general" => true,
        "technical" => category == "technical",
        "behavioral" => category == "behavioral",
        "job_specific" => category == "job_specific",
        _ => false
    };

    [Authorize(Roles = "job_seeker")]
    [HttpPost]
    [RequestSizeLimit(5_300_000)]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> TranscribePracticeAnswer(int interview, int question, IFormFile? audio, bool preview)
    {
        if (!ModelState.IsValid || interview <= 0 || question <= 0 || audio is null || !ValidAudioUpload(audio))
            return BadRequest();

        var room = seeker.Room(UserId, interview);
        if (room is null || !room.Interview.CanOpen || room.ReviewPending ||
            room.Questions.ElementAtOrDefault(room.Position) is not { } current || current.Id != question)
            return NotFound();

        var recording = await ReadUpload(audio, audio.ContentType.Split(';')[0]);
        if (!ValidRecording(recording) || (preview && (recording.Type != "audio/wav" || recording.Content.Length > 512_044)))
            return BadRequest();

        var transcript = await ai.Transcribe(recording.Content, recording.Type, room.Settings.LanguageId, HttpContext.RequestAborted,
            $"{current.Text} {current.ResumeAnchor}", preview);
        return string.IsNullOrWhiteSpace(transcript) ? NoContent() : Json(new { transcript });
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost]
    [RequestSizeLimit(5_300_000)]
    public async Task<IActionResult> AdvancePractice(int interview, int position, int question, int seconds, string? text, IFormFile? audio,
        bool skip, string? transcript, bool keepRecording, [FromForm] AnswerDelivery? delivery)
    {
        var room = seeker.Room(UserId, interview);
        if (room is null) return NotFound();
        var repeatOptions = admin.Options().Where(PracticeDefaults.IsPracticeOption).ToArray();
        if (!repeatOptions.Any(option => option.Type == "interview_type" && option.Value == room.Settings.TypeId) ||
            !repeatOptions.Any(option => option.Type == "language" && option.Value == room.Settings.LanguageId))
            return Go(nameof(InterviewSetup), "A saved interview option is no longer available. Choose a supported type and language before repeating.");
        if (!ModelState.IsValid || position < 0 || position >= room.Questions.Count - 1 || room.Questions[position].Id != question)
            return BadRequest();
        if (!room.Interview.CanOpen || room.ReviewPending) return Conflict();
        if (room.Position == position + 1) return Next(room.Questions[position + 1]);
        if (room.Position != position) return Conflict();
        text = string.IsNullOrWhiteSpace(text) || skip ? null : text.Trim();
        if (text?.Length > 12000 || transcript?.Length > 12000 || (skip && audio is not null)) return BadRequest();
        SeekerFile? recording = null;
        if (audio is not null)
        {
            if (!ValidAudioUpload(audio)) return BadRequest();
            recording = await ReadUpload(audio, audio.ContentType.Split(';')[0]);
            if (!ValidRecording(recording)) return BadRequest();
        }
        var current = room.Questions[position];
        var keep = keepRecording && !skip && recording is null && current.HasRecording && text is null;
        transcript = (recording is null && !keep) || string.IsNullOrWhiteSpace(transcript) ? null : transcript.Trim();
        if (recording is not null && transcript is null && text is null)
            transcript = await ai.Transcribe(recording.Content, recording.Type, room.Settings.LanguageId, HttpContext.RequestAborted,
                $"{current.Text} {current.ResumeAnchor}");
        var input = skip ? null : text ?? transcript ?? (recording is null ? current.SavedText ?? current.SavedTranscript : null);
        var cv = room.Settings.CvId is int cvId ? seeker.ResumeText(UserId, cvId) : null;
        var proposal = skip || string.IsNullOrWhiteSpace(input) ? null
            : await ai.GuideNextQuestion(room, position, input, cv, HttpContext.RequestAborted);
        var answer = new PracticeAnswer(text, recording?.Content, recording?.Type, skip, transcript,
            recording is not null && delivery?.IsUsable == true ? delivery : null, keep);
        seeker.AdvancePractice(UserId, room, position, answer, proposal, Math.Clamp(seconds, 0, room.Settings.DurationMin * 60));
        var latest = seeker.Room(UserId, interview);
        if (latest is not null) latest = await FormalizeCurrentQuestion(latest);
        return latest?.Position == position + 1 && latest.Questions.Count > position + 1 ? Next(latest.Questions[position + 1]) : Conflict();

        IActionResult Next(PracticeQuestion item) => Json(new { item.Text, item.Hint });
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost]
    [RequestSizeLimit(35_000_000)]
    public async Task<IActionResult> FinishPractice(int interview, int seconds, bool draft, int position)
    {
        var room = seeker.Room(UserId, interview);
        if (room is null) return NotFound();
        if (room.Interview.Status == "completed") return Go(nameof(Report), interview: interview);
        if (room.ReviewPending) return Go(nameof(InterviewRoom), interview: interview);
        if (!room.Interview.CanOpen || room.Questions.Count == 0) return Go(nameof(History), "This practice cannot be completed.");
        var form = await Request.ReadFormAsync(HttpContext.RequestAborted);
        var answers = new List<PracticeAnswer>();
        for (var index = 0; index < room.Questions.Count; index++)
        {
            var text = form[$"answer{index}"].ToString().Trim();
            var transcript = form[$"transcript{index}"].ToString().Trim();
            if (text.Length > 12000 || transcript.Length > 12000) return BadRequest("An answer is too long.");
            var audio = form.Files.GetFile($"audio{index}");
            SeekerFile? recording = null;
            if (audio is not null)
            {
                if (!ValidAudioUpload(audio))
                    return BadRequest("The audio format or size is unsupported.");
                recording = await ReadUpload(audio, audio.ContentType.Split(';')[0]);
                if (!ValidRecording(recording)) return BadRequest("Invalid recording.");
            }
            var clear = form[$"clear{index}"].ToString() == "true";
            if (clear && (text.Length > 0 || recording is not null)) return BadRequest("Conflicting answer changes.");
            var keep = !clear && recording is null && text.Length == 0 && room.Questions[index].HasRecording &&
                form[$"keepRecording{index}"].ToString() == "true";
            var delivery = recording is null ? null : AnswerDelivery.Read(form[$"delivery{index}"]);
            answers.Add(new PracticeAnswer(string.IsNullOrEmpty(text) ? null : text, recording?.Content, recording?.Type, clear,
                Transcript: (recording is null && !keep) || transcript.Length == 0 ? null : transcript,
                Delivery: delivery, KeepRecording: keep));
        }
        var saved = seeker.SaveProgress(UserId, room, answers, Math.Clamp(seconds, 0, room.Settings.DurationMin * 60),
            draft, Math.Clamp(position, 0, room.Questions.Count - 1));
        if (!saved) return Go(nameof(InterviewRoom), "This session changed. Check its current status.", interview);
        if (draft) return Go(nameof(Dashboard), "Your progress was saved.");
        return await CompletePracticeReview(room);
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost]
    public async Task<IActionResult> RetryPracticeReview(int interview)
    {
        var room = seeker.Room(UserId, interview);
        if (room is null) return NotFound();
        if (room.Interview.Status == "completed") return Go(nameof(Report), interview: interview);
        if (!room.ReviewPending || !room.Interview.CanOpen) return Go(nameof(InterviewRoom), interview: interview);
        return await CompletePracticeReview(room);
    }

    private async Task<IActionResult> CompletePracticeReview(PracticeRoom room)
    {
        var id = room.Interview.Id;
        if (!RunningReviews.TryAdd(id, 0))
            return Go(nameof(InterviewRoom), "Your report is already being generated.", id);
        try
        {
            var answers = seeker.AnswersForReview(UserId, id);
            if (answers.Count != room.Questions.Count)
                return Go(nameof(InterviewRoom), "This session changed. Check its current status.", id);
            var liveCriteria = admin.Criteria().Where(item => item.Active && item.Weight > 0).ToArray();
            var rubric = admin.Settings("rubric").On("applied") && liveCriteria.Sum(item => item.Weight) == 100
                ? liveCriteria : [];
            var previousTopics = seeker.PriorTrainingTopics(UserId, id);
            var bank = admin.Questions().ToDictionary(question => question.Id);
            var reviewerNotes = room.Questions.Select((question, index) => (question, index))
                .Select(pair => (number: pair.index + 1, note: PracticeAi.ReviewerReference(pair.question,
                    pair.question.BankId is int bankId ? bank.GetValueOrDefault(bankId) : null)))
                .Where(pair => pair.note is not null)
                .ToDictionary(pair => pair.number, pair => pair.note!);
            var review = await ai.Evaluate(room, answers, HttpContext.RequestAborted, rubric, previousTopics, reviewerNotes);
            if (review is null)
                return Go(nameof(InterviewRoom), "AI review is temporarily unavailable. Your answers are saved and you can retry.", id);
            var completed = seeker.CompleteReview(UserId, room, review);
            if (completed)
            {
                RecordSubscriptionUsage(SeekerAiFeature.Interview, $"interview:{id}");
                if (review.Training.Count > 0 || (review.RubricScore ?? review.Answers.Select(answer => answer.Score).Average()) >= 50)
                    RecordSubscriptionUsage(SeekerAiFeature.TrainingPlan, $"training:{id}");
            }
            return completed ? Go(nameof(Report), interview: id)
                : Go(nameof(InterviewRoom), "This session changed. Check its current status.", id);
        }
        finally { RunningReviews.TryRemove(id, out _); }
    }

    [Authorize(Roles = "job_seeker,admin")]
    [HttpGet]
    public IActionResult PracticeRecording(int answer)
    {
        var file = seeker.Recording(answer, User.IsInRole("admin") ? null : UserId);
        if (file is null) return NotFound();
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(file.Content, file.Type, enableRangeProcessing: true);
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost]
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
        return Go(page == "dashboard" ? nameof(Dashboard) : nameof(History), saved ? "Practice updated." : "This practice could not be updated.");
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost]
    public async Task<IActionResult> RepeatPractice(int interview, string when, DateTimeOffset? scheduledUtc, int reminderMin)
    {
        var journey = seeker.Journey(UserId);
        if (journey.Step == CandidateJourneyStep.Training)
            return Go(nameof(AiTrainingPlan), "Complete all training tasks before taking the follow-up interview.", journey.InterviewId);
        var room = seeker.Room(UserId, interview);
        if (room is null) return NotFound();
        if (when is not ("now" or "schedule") || (when == "schedule" && !IsFuture(scheduledUtc)))
            return Go(nameof(Report), "Choose a future date and time.", interview);
        room.Settings.ScheduledUtc = when == "schedule" ? scheduledUtc : null;
        var firstTrainingDay = room.Settings.ScheduledUtc is { } scheduled ? TrainingSchedule.CalendarDate(scheduled) : TrainingSchedule.Today;
        if (room.Settings.RealInterviewDate?.Date < firstTrainingDay) room.Settings.RealInterviewDate = null;
        room.Settings.CvId = seeker.ReviewedCv(UserId, room.Settings.CvId) ?? seeker.ReviewedCv(UserId);
        if (room.Settings.CvId is null) return Go(nameof(CvAnalyzer), "Analyze a CV before starting your practice.");
        room.Settings.ReminderMin = when == "schedule" && reminderMin is 15 or 60 or 1440 &&
            admin.Settings("schedule").On("reminder", true) ? reminderMin : 0;
        if (room.Settings.ScheduledUtc is not null)
            return SaveScheduledPractice(room.Settings, nameof(Report), interview);

        var (questions, model) = await GenerateQuestions(room.Settings);
        if (questions.Count != room.Settings.QuestionCount)
            return Go(nameof(Report), "There aren’t enough questions in the selected language.", interview);
        var id = seeker.Start(UserId, room.Settings, questions, DailyLimit(), model);
        if (!id.HasValue) return Go(nameof(Report), "Check your daily interview limit or the attached CV.", interview);
        return Go(nameof(InterviewRoom), interview: id);
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost]
    public IActionResult TrainingStatus(int item, string status, int? interview, bool independent = false)
    {
        if (!ModelState.IsValid || item <= 0 || status is not ("not_started" or "in_progress")) return BadRequest();
        var message = seeker.SetTraining(UserId, item, status) ? "Training progress updated." : "This task is unavailable.";
        if (!independent) return Go(nameof(AiTrainingPlan), message, interview);
        TempData["PageMessage"] = message;
        return RedirectToAction(nameof(AiTrainingPlan), new { scope = "independent" });
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost]
    public async Task<IActionResult> PrepareTrainingQuiz([FromForm] int item, [FromServices] TrainingQuizService quizzes, CancellationToken token)
    {
        if (!ModelState.IsValid || item <= 0) return BadRequest();
        var task = seeker.Training(UserId, item: item).SingleOrDefault();
        if (task is null) return NotFound();
        if (LearningResources.IsInterviewTraining(task)) return BadRequest(new { error = "practice-required" });
        Response.Headers.CacheControl = "private, no-store";
        var attempt = await quizzes.Create(UserId, task, UiLanguage.Preference(HttpContext), token);
        if (token.IsCancellationRequested) return new EmptyResult();
        if (attempt is null) return StatusCode(503, new { error = quizzes.Failure });
        return Json(new { attemptId = attempt.Value.Id, attempt.Value.Quiz.Language, source = attempt.Value.Quiz.Resource,
            additionalSources = attempt.Value.Quiz.AdditionalResources,
            questions = attempt.Value.Quiz.Questions.Select(question => new { question.Text, question.Choices }) });
    }

    [Authorize(Roles = "job_seeker")]
    [HttpPost]
    public IActionResult SubmitTrainingQuiz([FromForm] int item, [FromForm] string? attemptId, [FromForm] int[] answers,
        [FromServices] TrainingQuizService quizzes)
    {
        if (!ModelState.IsValid || item <= 0 || answers is not { Length: >= 3 and <= 12 }) return BadRequest();
        var task = seeker.Training(UserId, item: item).SingleOrDefault();
        if (task is null) return NotFound();
        if (LearningResources.IsInterviewTraining(task)) return BadRequest(new { error = "practice-required" });
        var attempt = quizzes.Find(attemptId, UserId, task.Id);
        if (attempt is null || attempt.TaskHash != TrainingQuizService.Fingerprint(task)) return Conflict();
        var quiz = attempt.Quiz;
        if (quiz.Grade(answers) is not int score) return BadRequest();
        if (!attempt.Consume()) return Conflict();
        var passed = score >= TrainingQuiz.PassingScore;
        if (passed && !seeker.CompleteTraining(UserId, task.Id, score, attempt.Members)) return Conflict();
        var plan = passed ? seeker.TrainingHistory(UserId).FirstOrDefault(entry => entry.InterviewId == task.InterviewId) : null;
        Response.Headers.CacheControl = "private, no-store";
        return Json(new { score, passed, feedback = quiz.Questions.Select((question, index) => new {
            question.Text, correct = question.CorrectChoice == answers[index], answer = question.Choices[question.CorrectChoice],
            question.CorrectChoice, question.Explanation, question.SourceQuote, sourceUrl = question.SourceUrl ?? quiz.SourceUrl }),
            progress = plan is null ? null : new { plan.Completed, plan.Tasks, plan.CompletionPercent } });
    }

    private IActionResult TrainingPage(int? interview, bool independent)
    {
        if (interview is int selectedInterview) seeker.EnsureDevelopmentPlan(UserId, selectedInterview);
        var journey = seeker.Journey(UserId);
        var history = seeker.TrainingHistory(UserId);
        var selected = interview.HasValue || independent
            ? history.FirstOrDefault(plan => plan.InterviewId == interview)
            : null;
        if (selected is null && (interview.HasValue || independent)) return NotFound();
        var current = selected is null ? [] : seeker.Training(UserId, selected.InterviewId, independent: selected.InterviewId is null);
        var language = selected?.InterviewId is int session ? seeker.PracticeLanguage(UserId, session) : null;
        UiLanguage.FollowInterview(HttpContext, language);
        return PageView("ai-training-plan", new TrainingDashboard(history, selected, current, journey));
    }

    private int DailyLimit() => Limit(admin.Settings("schedule"), "max-sessions", 3);
    private static int Limit(AdminSettings settings, string name, int fallback) =>
        int.TryParse(settings.Get(name).Split(' ')[0], out var value) && value > 0 ? value : fallback;
    private static bool IsFuture(DateTimeOffset? date) => date > DateTimeOffset.UtcNow.AddMinutes(4);
    private static bool ValidAudioUpload(IFormFile audio) => audio.Length is > 0 and <= 5_000_000 &&
        audio.ContentType.Split(';')[0] is "audio/webm" or "audio/ogg" or "audio/mp4" or "audio/wav";
    private static bool ValidRecording(SeekerFile file) => file.Type switch
    {
        "audio/webm" => file.Content.AsSpan().StartsWith(new byte[] { 0x1a,0x45,0xdf,0xa3 }),
        "audio/ogg" => file.Content.AsSpan().StartsWith("OggS"u8),
        "audio/mp4" => file.Content.Length > 8 && file.Content.AsSpan(4).StartsWith("ftyp"u8),
        "audio/wav" => ValidWave(file.Content),
        _ => false
    };

    private static bool ValidWave(ReadOnlySpan<byte> audio) => audio.Length > 44 && audio.Length % 2 == 0 &&
        audio.StartsWith("RIFF"u8) && audio[8..].StartsWith("WAVEfmt "u8) &&
        BinaryPrimitives.ReadInt32LittleEndian(audio[4..]) == audio.Length - 8 &&
        BinaryPrimitives.ReadInt32LittleEndian(audio[16..]) == 16 &&
        BinaryPrimitives.ReadInt32LittleEndian(audio[20..]) == 0x00010001 &&
        BinaryPrimitives.ReadInt32LittleEndian(audio[24..]) == 16000 &&
        BinaryPrimitives.ReadInt16LittleEndian(audio[34..]) == 16 && audio[36..].StartsWith("data"u8) &&
        BinaryPrimitives.ReadInt32LittleEndian(audio[40..]) == audio.Length - 44;
}
