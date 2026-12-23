using System.ComponentModel.DataAnnotations;
using SpeakUp.Localization;

namespace SpeakUp.Models;

public class PracticeSetup
{
    [Required, StringLength(100)] public string JobTitle { get; set; } = "";
    [StringLength(60)] public string? TypeId { get; set; }
    [StringLength(60)] public string? LevelId { get; set; }
    [StringLength(60)] public string? DifficultyId { get; set; }
    [StringLength(20)] public string? LanguageId { get; set; }
    public int QuestionCount { get; set; } = 8;
    public int DurationMin { get; set; } = 15;
    [StringLength(500)] public string? Focus { get; set; }
    [StringLength(8000)] public string? JobDescription { get; set; }
    [StringLength(160)] public string? CompanyName { get; set; }
    [StringLength(500)] public string? CompanyWebsite { get; set; }
    [StringLength(1000)] public string? JobPostingUrl { get; set; }
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever] public EmployerResearch? EmployerResearch { get; set; }
    public int? CvId { get; set; }
    public int? ApplicationId { get; set; }
    public string Mode { get; set; } = "schedule";
    public DateTimeOffset? ScheduledUtc { get; set; }
    public DateTime? RealInterviewDate { get; set; }
    public int ReminderMin { get; set; }
}

public record PracticeRow(int Id, string Title, string Type, string Status, decimal? Score, DateTime Created,
    DateTime? Scheduled, DateTime? Completed, DateTime? Started, int? Duration, int? Seconds, bool HasReport)
{
    public DateTime Date => Completed ?? Scheduled ?? Created;
    public bool CanOpen => Status == "in_progress" || Status == "scheduled" && (Scheduled is null || Scheduled <= DateTime.UtcNow);
    public string Link => HasReport ? $"/JobSeeker/Report?interview={Id}" : CanOpen ? $"/JobSeeker/InterviewRoom?interview={Id}" : $"/JobSeeker/History#interview-{Id}";
}

public record PracticeRoom(PracticeRow Interview, PracticeSetup Settings, IReadOnlyList<PracticeQuestion> Questions,
    int Position, bool ReviewPending, string? QuestionModel);
public record PracticeQuestion(int Id, int? BankId, string Text, string? Hint, int Limit,
    string? SavedText = null, bool HasRecording = false, bool Adapted = false, string? SavedTranscript = null,
    string? ResumeAnchor = null);
public record PracticeAnswer(string? Text, byte[]? Audio, string? AudioType, bool Clear = false, string? Transcript = null,
    AnswerDelivery? Delivery = null, bool KeepRecording = false);
public record ReviewedAnswer(string? Transcript, decimal? Score, string? Feedback, string? Evidence = null,
    string? Situation = null, string? Task = null, string? Action = null, string? Result = null);
public record ReportCriterion(string Name, decimal Score);
public record TrainingExercise(string Title, string Description, int DaysUntilDue, string? VideoTopic = null,
    string Category = "Interview practice", int SourceQuestion = 0, string? Evidence = null, string? SuccessCriteria = null);

public record InterviewReview(string? AiModel, IReadOnlyList<ReviewedAnswer> Answers,
    IReadOnlyList<ReportCriterion> Criteria, string Summary, string[] Strengths, string[] Improvements,
    string[] NextSteps, IReadOnlyList<TrainingExercise> Training, InterviewCommunicationReview? Communication = null,
    decimal? RubricScore = null)
{
    public static InterviewReview WithoutEvaluation(PracticeRoom room, IReadOnlyList<PracticeAnswer> answers,
        IReadOnlyList<string?>? transcripts = null)
    {
        var arabic = UiLanguage.IsArabic(room.Settings.LanguageId);
        var reviewed = answers.Select((answer, index) => Unscored(answer, transcripts?[index], arabic)).ToArray();
        var summary = transcripts is null
            ? (arabic ? "حُفظت المقابلة. التقييم الذكي غير متاح في إعدادات الموقع." : "Your interview was saved. AI scoring is disabled in the site configuration.")
            : (arabic ? "حُفظت المقابلة. لم تتضمن إجابات نصية أو تسجيلات قابلة للنسخ." : "Your interview was saved. There were no typed or transcribable answers to score.");
        var next = arabic ? "أعد الإجابة مستخدماً مثالاً محدداً ونتيجة واضحة." : "Try answering again with a specific example and a clear outcome.";
        var title = arabic ? "تدرّب على إجابة واحدة" : "Practice one complete answer";
        return new(null, reviewed, [], summary, [], [next], [next], [new(title, next, 1)]);
    }

    public static ReviewedAnswer Unscored(PracticeAnswer answer, string? transcript, bool arabic)
    {
        var feedback = answer.Audio is not null
            ? (transcript is null
                ? (arabic ? "تعذّر تفريغ كلام واضح من التسجيل. يمكنك الاستماع إليه أدناه." : "No clear speech was transcribed. You can listen to the recording below.")
                : (arabic ? "التسجيل ونص الإجابة متاحان أدناه." : "The recording and transcript are available below."))
            : string.IsNullOrWhiteSpace(answer.Text)
                ? (arabic ? "تم تجاوز السؤال." : "Question skipped.")
                : (arabic ? "الإجابة محفوظة للمراجعة." : "Answer saved for your review.");
        return new(string.IsNullOrWhiteSpace(transcript) ? null : transcript, null, feedback);
    }
}
public record TrainingItem(int Id, int? InterviewId, string Title, string? Description, string? Category, DateTime? Due,
    string Status, string? VideoTopic, string? Language = null, string? InterviewType = null,
    IReadOnlyList<TrainingItem>? RelatedTasks = null)
{
    public int[] MemberIds => RelatedTasks is { Count: > 0 } ? RelatedTasks.Select(item => item.Id).Order().ToArray() : [Id];
    public string[] Objectives => (RelatedTasks ?? [this]).Select(item => $"{item.Title}: {item.Description?.Split('\n', 2)[0]}").ToArray();
}
public enum CandidateJourneyStep { Cv, Interview, Training, Apply }

public record CandidateJourney(bool HasCv, int? InterviewId, int TotalTasks, int CompletedTasks, bool Unlocked,
    int? NextTaskId = null, string? NextTaskTitle = null, decimal? LatestScore = null,
    decimal? PreviousScore = null, int? PreviousInterviewId = null)
{
    public bool TrainingComplete => TotalTasks > 0 && CompletedTasks >= TotalTasks;
    public CandidateJourneyStep Step => !HasCv ? CandidateJourneyStep.Cv
        : Unlocked ? CandidateJourneyStep.Apply
        : InterviewId is null || TotalTasks == 0 || TrainingComplete ? CandidateJourneyStep.Interview
        : CandidateJourneyStep.Training;

    public string NextPage => Step switch
    {
        CandidateJourneyStep.Cv => "/JobSeeker/CvAnalyzer",
        CandidateJourneyStep.Interview when TrainingComplete && InterviewId is int interview => $"/JobSeeker/InterviewSetup?interview={interview}",
        CandidateJourneyStep.Interview => "/JobSeeker/InterviewSetup",
        CandidateJourneyStep.Apply => $"/JobSeeker/AiTrainingPlan?interview={InterviewId}",
        _ when NextTaskId is int task => $"/JobSeeker/AiTrainingPlan?interview={InterviewId}#training-task-{task}",
        _ => "/JobSeeker/AiTrainingPlan"
    };

    public string NextAction => Step switch
    {
        CandidateJourneyStep.Cv => "Analyze your CV",
        CandidateJourneyStep.Interview when TrainingComplete => "Take follow-up interview",
        CandidateJourneyStep.Interview => "Start mock interview",
        CandidateJourneyStep.Apply => "Choose your next step",
        _ => "Open next training task"
    };

    public string NextMessage => Step switch
    {
        CandidateJourneyStep.Cv => "Analyze a saved CV to start your preparation.",
        CandidateJourneyStep.Interview when TrainingComplete => "You completed 100% of your training. Take another interview to compare your results.",
        CandidateJourneyStep.Interview => "Complete a practice interview with your analyzed CV.",
        CandidateJourneyStep.Apply => "Your score is at least 50%. Choose to continue training, find jobs, or book an expert. Your training plan stays available and is optional.",
        CandidateJourneyStep.Training when PreviousScore is decimal before && LatestScore is decimal latest && latest < 50 =>
            $"Your follow-up score was {latest:0.#}%, below the 50% goal. Complete this new plan with different topics, then try again.",
        _ => "Complete every task in your current training plan."
    };

    public bool AdvancedFrom(CandidateJourney before) =>
        HasCv && (!before.HasCv || InterviewId.HasValue && InterviewId != before.InterviewId ||
            InterviewId == before.InterviewId && CompletedTasks > before.CompletedTasks);
}
public record SeekerSkill(string Name, decimal Score, string? Description);
public record SeekerDashboard(SeekerProfile Profile, IReadOnlyList<PracticeRow> Interviews,
    IReadOnlyList<SeekerSkill> Scores, CvAnalysis? Cv, decimal? CompleteStarCoverage, string? LanguageLevel);
public record SeekerFile(string Name, byte[] Content, string Type);

public class SeekerProfile
{
    [Required, StringLength(80, MinimumLength = 2)] public string Name { get; set; } = "";
    [Required, EmailAddress, StringLength(255)] public string Email { get; set; } = "";
    [StringLength(30)] public string? Phone { get; set; }
    [StringLength(100)] public string? TargetRole { get; set; }
    [StringLength(300)] public string? Headline { get; set; }
    public bool HasAvatar { get; set; }
    public DateTime Created { get; set; }
    public string Theme { get; set; } = "light";
    public string LanguageId { get; set; } = "";
    public bool EmailReminders { get; set; }
    public bool ReportEmails { get; set; }
    public bool ProductEmails { get; set; }
}

public record SavedCv(int Id, string Name, DateTime Created, bool Primary, string ReviewStatus = "Pending");
public record SavedDescription(int Id, string Title, string Body);
public record CvMatch(string Skill, string Evidence, string Explanation);
public record CvAnalysis(int Id, int? ResumeId, string Resume, string? Title, DateTime Created,
    decimal? Score, string? Description, string[] Matched, string[] Missing, string[] Suggestions,
    string? AiModel, CvMatch[] Evidence, CvReview? Review);
public record CvWorkspace(IReadOnlyList<SavedCv> Resumes, IReadOnlyList<SavedDescription> Descriptions,
    CvAnalysis? Selected, int? JobId, string? Title, string? Description, int? SelectedResumeId = null);
