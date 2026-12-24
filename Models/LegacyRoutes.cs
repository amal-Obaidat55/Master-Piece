namespace SpeakUp.Models;

// Accept links from older emails, bookmarks and forms. Only known actions can be targeted.
public static class LegacyRoutes
{
    private static readonly Dictionary<string, string> Get = new(StringComparer.OrdinalIgnoreCase)
    {
        ["/Admin/admin-content.html"] = "/Admin/SiteContent",
        ["/Admin/admin-payments.html"] = "/Admin/SandboxPayments",
        ["/Admin/admin-audit.html"] = "/Admin/AuditLog",
        ["/Admin/admin-cv.html"] = "/Admin/Cv",
        ["/Admin/admin-interviews.html"] = "/Admin/Interviews",
        ["/Admin/admin-options.html"] = "/Admin/Options",
        ["/Admin/admin-questions.html"] = "/Admin/Questions",
        ["/Admin/admin-report.html"] = "/Admin/InterviewReport",
        ["/Admin/admin-schedules.html"] = "/Admin/Schedules",
        ["/Admin/admin-score.html"] = "/Admin/Score",
        ["/Admin/admin-settings.html"] = "/Admin/Settings",
        ["/Admin/admin-users.html"] = "/Admin/Users",
        ["/Admin/admin.html"] = "/Admin/Dashboard",
        ["/Admin/document"] = "/Admin/DownloadDocument",
        ["/Admin/export-dashboard"] = "/Admin/ExportDashboard",
        ["/Admin/export-review"] = "/Admin/ExportReview",
        ["/Admin/interview-recording"] = "/Admin/InterviewRecording",
        ["/Employer/ai-candidate-matching.html"] = "/Employer/AiCandidateMatching",
        ["/Employer/applicants.html"] = "/Employer/Applicants",
        ["/Employer/candidate-profile.html"] = "/Employer/CandidateProfile",
        ["/Employer/company-profile.html"] = "/Employer/CompanyProfile",
        ["/Employer/create-edit-job.html"] = "/Employer/CreateEditJob",
        ["/Employer/employer-dashboard.html"] = "/Employer/Dashboard",
        ["/Employer/employer-messages.html"] = "/Employer/Messages",
        ["/Employer/employer-notifications.html"] = "/Employer/Notifications",
        ["/Employer/employer-settings.html"] = "/Employer/Settings",
        ["/Employer/hiring-insights.html"] = "/Employer/HiringInsights",
        ["/Employer/interview-calendar.html"] = "/Employer/InterviewCalendar",
        ["/Employer/interview-management.html"] = "/Employer/InterviewManagement",
        ["/Employer/job-preview.html"] = "/Employer/JobPreview",
        ["/Employer/manage-jobs.html"] = "/Employer/ManageJobs",
        ["/Employer/recruitment-pipeline.html"] = "/Employer/RecruitmentPipeline",
        ["/Employer/resume"] = "/Employer/Resume",
        ["/Expert/book-a-session.html"] = "/Expert/BookASession",
        ["/Expert/expert-account.html"] = "/Expert/Account",
        ["/Expert/expert-availability.html"] = "/Expert/Availability",
        ["/Expert/expert-dashboard.html"] = "/Expert/Dashboard",
        ["/Expert/expert-profile.html"] = "/Expert/Profile",
        ["/Expert/expert-reviews.html"] = "/Expert/Reviews",
        ["/Expert/expert-session-details.html"] = "/Expert/SessionDetails",
        ["/Expert/expert-sessions.html"] = "/Expert/Sessions",
        ["/Expert/find-experts.html"] = "/Expert/FindExperts",
        ["/Expert/manage-sessions.html"] = "/Expert/ManageSessions",
        ["/Job seeker/404.html"] = "/JobSeeker/NotFoundPage",
        ["/Job seeker/ai-training-plan.html"] = "/JobSeeker/AiTrainingPlan",
        ["/Job seeker/application-details.html"] = "/JobSeeker/ApplicationDetails",
        ["/Job seeker/application-resume"] = "/JobSeeker/ApplicationResume",
        ["/Job seeker/auth.html"] = "/Account/Login",
        ["/Job seeker/avatar"] = "/JobSeeker/Avatar",
        ["/Job seeker/booking-confirmation.html"] = "/Coaching/ConfirmPage",
        ["/Job seeker/confirm-email"] = "/Account/ConfirmEmail",
        ["/Job seeker/cv-analyzer.html"] = "/JobSeeker/CvAnalyzer",
        ["/Job seeker/cv-history.html"] = "/JobSeeker/CvHistory",
        ["/Job seeker/dashboard.html"] = "/JobSeeker/Dashboard",
        ["/Job seeker/expert-notes.html"] = "/Coaching/Notes",
        ["/Job seeker/export-profile"] = "/JobSeeker/ExportProfile",
        ["/Job seeker/find-jobs.html"] = "/JobSeeker/FindJobs",
        ["/Job seeker/history.html"] = "/JobSeeker/History",
        ["/Job seeker/interview-coach.html"] = "/JobSeeker/InterviewCoach",
        ["/Job seeker/interview-management.html"] = "/JobSeeker/InterviewManagement",
        ["/Job seeker/interview-room.html"] = "/JobSeeker/InterviewRoom",
        ["/Job seeker/interview-setup.html"] = "/JobSeeker/InterviewSetup",
        ["/Job seeker/job-details.html"] = "/JobSeeker/JobDetails",
        ["/Job seeker/job-history.html"] = "/JobSeeker/JobHistory",
        ["/Job seeker/join-session"] = "/Coaching/Join",
        ["/Job seeker/my-applications.html"] = "/JobSeeker/MyApplications",
        ["/Job seeker/my-sessions.html"] = "/Coaching/Sessions",
        ["/Job seeker/notifications.html"] = "/JobSeeker/Notifications",
        ["/Job seeker/optimized-cv"] = "/JobSeeker/OptimizedCv",
        ["/Job seeker/practice-question-speech"] = "/JobSeeker/QuestionSpeech",
        ["/Job seeker/practice-recording"] = "/JobSeeker/PracticeRecording",
        ["/Job seeker/profile.html"] = "/JobSeeker/Profile",
        ["/Job seeker/report.html"] = "/JobSeeker/Report",
        ["/Job seeker/reset-password"] = "/Account/ResetPassword",
        ["/Job seeker/reset-password/complete"] = "/Account/PasswordResetComplete",
        ["/Job seeker/saved-jobs.html"] = "/JobSeeker/SavedJobs",
        ["/Job seeker/session-details.html"] = "/Coaching/Details",
        ["/language"] = "/Language/Change",
    };

    private static readonly Dictionary<string, string> Post = new(StringComparer.OrdinalIgnoreCase)
    {
        ["/Admin/broadcast"] = "/Admin/Broadcast",
        ["/Admin/cancel-schedule"] = "/Admin/CancelSchedule",
        ["/Admin/change-user-status"] = "/Admin/ChangeStatus",
        ["/Admin/delete-user"] = "/Admin/Delete",
        ["/Admin/page-access"] = "/Admin/PageAccess",
        ["/Admin/prompt"] = "/Admin/SavePrompt",
        ["/Admin/read-notifications"] = "/Admin/ReadNotifications",
        ["/Admin/regenerate-report"] = "/Admin/Regenerate",
        ["/Admin/remove-item"] = "/Admin/RemoveItem",
        ["/Admin/retry-user-email"] = "/Admin/RetryUserEmail",
        ["/Admin/review-document"] = "/Admin/ReviewDocument",
        ["/Admin/rubric"] = "/Admin/Rubric",
        ["/Admin/save-content"] = "/Admin/SaveContent",
        ["/Admin/save-criterion"] = "/Admin/SaveCriterion",
        ["/Admin/save-email-delivery"] = "/Admin/SaveEmailDelivery",
        ["/Admin/save-interview"] = "/Admin/SaveInterview",
        ["/Admin/save-option"] = "/Admin/SaveOption",
        ["/Admin/save-question"] = "/Admin/SaveQuestion",
        ["/Admin/save-settings"] = "/Admin/SaveSettings",
        ["/Admin/save-user"] = "/Admin/SaveUser",
        ["/Admin/send-user-email"] = "/Admin/SendUserEmail",
        ["/Admin/set-email-delivery"] = "/Admin/SetEmailDelivery",
        ["/Admin/test-email-delivery"] = "/Admin/TestEmailDelivery",
        ["/Admin/workspace-copy"] = "/Admin/WorkspaceCopy",
        ["/Employer/ai-candidate"] = "/Employer/AiCandidate",
        ["/Employer/ai-copilot"] = "/Employer/AiCopilot",
        ["/Employer/ai-interview"] = "/Employer/AiInterview",
        ["/Employer/ai-job"] = "/Employer/AiJob",
        ["/Employer/ai-message"] = "/Employer/AiMessage",
        ["/Employer/interview-status"] = "/Employer/InterviewStatus",
        ["/Employer/invite-team"] = "/Employer/InviteTeam",
        ["/Employer/job-status"] = "/Employer/JobStatus",
        ["/Employer/move-application"] = "/Employer/MoveApplication",
        ["/Employer/respond-team"] = "/Employer/RespondTeam",
        ["/Employer/save-company"] = "/Employer/SaveCompany",
        ["/Employer/save-job"] = "/Employer/SaveJob",
        ["/Employer/save-scorecard"] = "/Employer/SaveScorecard",
        ["/Employer/save-settings"] = "/Employer/SaveSettings",
        ["/Employer/schedule-interview"] = "/Employer/ScheduleInterview",
        ["/Employer/send-message"] = "/Employer/SendMessage",
        ["/Employer/update-team"] = "/Employer/UpdateTeam",
        ["/Expert/respond-to-session"] = "/Expert/Respond",
        ["/Expert/save-availability"] = "/Expert/SaveAvailability",
        ["/Expert/save-profile"] = "/Expert/SaveProfile",
        ["/Job seeker/advance-practice"] = "/JobSeeker/AdvancePractice",
        ["/Job seeker/analyze-cv"] = "/JobSeeker/AnalyzeCv",
        ["/Job seeker/apply-job"] = "/JobSeeker/Apply",
        ["/Job seeker/cancel-coaching"] = "/Coaching/Cancel",
        ["/Job seeker/change-password"] = "/JobSeeker/ChangePassword",
        ["/Job seeker/confirm-coaching"] = "/Coaching/Confirm",
        ["/Job seeker/confirm-email"] = "/Account/ApplyEmailConfirmation",
        ["/Job seeker/confirm-email-code"] = "/Account/ApplyEmailConfirmationCode",
        ["/Job seeker/delete-account"] = "/JobSeeker/DeleteAccount",
        ["/Job seeker/delete-cv"] = "/JobSeeker/DeleteCv",
        ["/Job seeker/delete-cv-analysis"] = "/JobSeeker/DeleteCvAnalysis",
        ["/Job seeker/finish-practice"] = "/JobSeeker/FinishPractice",
        ["/Job seeker/forgot-password"] = "/Account/ForgotPassword",
        ["/Job seeker/interview-coach"] = "/JobSeeker/AskInterviewCoach",
        ["/Job seeker/login"] = "/Account/Login",
        ["/Job seeker/optimized-cv"] = "/JobSeeker/DownloadOptimizedCv",
        ["/Job seeker/optimized-cv-match"] = "/JobSeeker/RecheckOptimizedCv",
        ["/Job seeker/practice-action"] = "/JobSeeker/PracticeAction",
        ["/Job seeker/prepare-training-lesson"] = "/JobSeeker/PrepareTrainingLesson",
        ["/Job seeker/prepare-training-quiz"] = "/JobSeeker/PrepareTrainingQuiz",
        ["/Job seeker/repeat-practice"] = "/JobSeeker/RepeatPractice",
        ["/Job seeker/research-employer"] = "/JobSeeker/ResearchEmployer",
        ["/Job seeker/reset-password"] = "/Account/ApplyPasswordReset",
        ["/Job seeker/respond-hiring-interview"] = "/JobSeeker/RespondHiringInterview",
        ["/Job seeker/retry-practice-review"] = "/JobSeeker/RetryPracticeReview",
        ["/Job seeker/review-coaching"] = "/Coaching/Review",
        ["/Job seeker/save-application-follow-up"] = "/JobSeeker/SaveApplicationFollowUp",
        ["/Job seeker/save-application-preparation"] = "/JobSeeker/SaveApplicationPreparation",
        ["/Job seeker/save-avatar"] = "/JobSeeker/SaveAvatar",
        ["/Job seeker/save-description"] = "/JobSeeker/SaveDescription",
        ["/Job seeker/save-job"] = "/JobSeeker/SaveJob",
        ["/Job seeker/save-preferences"] = "/JobSeeker/SavePreferences",
        ["/Job seeker/save-profile"] = "/JobSeeker/SaveProfile",
        ["/Job seeker/schedule-practice"] = "/JobSeeker/SchedulePractice",
        ["/Job seeker/signup"] = "/Account/Signup",
        ["/Job seeker/training-practice"] = "/JobSeeker/TrainingPractice",
        ["/Job seeker/training-quiz"] = "/JobSeeker/SubmitTrainingQuiz",
        ["/Job seeker/training-status"] = "/JobSeeker/TrainingStatus",
        ["/Job seeker/transcribe-practice-answer"] = "/JobSeeker/TranscribePracticeAnswer",
        ["/dismiss-notification"] = "/Notifications/Dismiss",
        ["/logout"] = "/Account/Logout",
        ["/read-notifications"] = "/Notifications/Read",
    };

    // Workspace page switches are persisted using the original paths.
    private static readonly Dictionary<string, string> AccessKeys = Get.Concat(Post)
        .DistinctBy(pair => pair.Value, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(pair => pair.Value, pair => pair.Key.ToLowerInvariant(), StringComparer.OrdinalIgnoreCase);

    public static string AccessKey(string path) => AccessKeys.GetValueOrDefault(path.TrimEnd('/')) ?? path.ToLowerInvariant();

    public static string PageUrl(string key) => Get.GetValueOrDefault(key) ?? key;

    public static string? AdminAction(string? page) =>
        Get.TryGetValue($"/Admin/{page}.html", out var path) ? path["/Admin/".Length..] : null;

    // Keep ambiguous names relative to the recipient's workspace.
    private static readonly Dictionary<string, string> FileNames = Get
        .Where(pair => pair.Key.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
        .GroupBy(pair => pair.Key[(pair.Key.LastIndexOf('/') + 1)..], StringComparer.OrdinalIgnoreCase)
        .Where(group => group.Count() == 1)
        .ToDictionary(group => group.Key, group => group.Single().Value, StringComparer.OrdinalIgnoreCase);

    // Old notifications sometimes stored only a file name or a path relative to the workspace.
    public static string? SavedLink(string? link)
    {
        if (string.IsNullOrEmpty(link)) return link;
        var split = link.IndexOfAny(['?', '#']);
        var path = (split < 0 ? link : link[..split]).Replace("%20", " ");
        if (path.StartsWith("../")) path = path[2..];
        var routes = path.Contains('/') ? Get : FileNames;
        return routes.TryGetValue(path, out var target) ? target + (split < 0 ? "" : link[split..]) : link;
    }

    public static async Task Handle(HttpContext context, Func<Task> next)
    {
        var request = context.Request;
        var path = request.Path.Value?.TrimEnd('/') ?? "";
        if (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
        {
            if (path.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
            {
                var slash = path.LastIndexOf('/');
                if (path[..slash].ToLowerInvariant() is "" or "/jobseeker" or "/account" or "/coaching")
                    path = "/Job seeker" + path[slash..];
            }
            var target = path.ToLowerInvariant() switch
            {
                "/job seeker/index.html" => "/Home/Index",
                "/employer/index.html" => "/Home/Index",
                "/job seeker" => "/Home/Index",
                "/admin" => "/Admin/Dashboard",
                "/expert" => "/Expert/Dashboard",
                "/employer" => "/Employer/Dashboard",
                "/admin/admin-schdules.html" => "/Admin/Schedules",
                "/employer/dashboard.html" => "/Employer/Dashboard",
                "/employer/profile.html" => "/Employer/CompanyProfile",
                "/job seeker/candidate-profile.html" => "/Employer/CandidateProfile",
                "/job seeker/find-experts.html" => "/Expert/FindExperts",
                "/job seeker/expert-profile.html" => "/Expert/Profile",
                "/job seeker/book-a-session.html" => "/Expert/BookASession",
                _ => Get.GetValueOrDefault(path)
            };
            if (target is not null && !path.Equals(target, StringComparison.OrdinalIgnoreCase))
            {
                context.Response.Redirect(request.PathBase + target + request.QueryString);
                return;
            }
        }
        else if (HttpMethods.IsPost(request.Method) && Post.TryGetValue(path, out var action))
        {
            // Keep the body and antiforgery token. Routing and authorization run after this rewrite.
            request.Path = action;
        }
        await next();
    }
}
