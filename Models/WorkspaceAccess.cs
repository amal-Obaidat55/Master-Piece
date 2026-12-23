using System.Net;

namespace SpeakUp.Models;

public static class WorkspaceAccess
{
    public const string UnavailableHeading = "This page is temporarily unavailable";
    public const string UnavailableLabel = "Workspace page unavailable";
    public const string DashboardLabel = "Go to dashboard";
    public static string? HomeForRole(string? role) => role switch
    {
        "admin" => "/Admin/Dashboard",
        "employer" => "/Employer/Dashboard",
        "expert" => "/Expert/Dashboard",
        "job_seeker" => "/JobSeeker/Dashboard",
        _ => null
    };

    public static async Task Check(HttpContext context, Func<Task> next)
    {
        var path=LegacyRoutes.AccessKey(context.Request.Path.Value ?? "");
        var page=PageForRoute(path);
        var role=page.StartsWith("/job seeker/") ? "job_seeker" :
            page.StartsWith("/employer/") ? "employer" : page.StartsWith("/expert/") ? "expert" : "";
        if (role=="" || context.User.IsInRole("admin") || path is "/job seeker/auth.html" or "/job seeker/login"
            or "/job seeker/signup" or "/job seeker/index.html" or "/job seeker/confirm-email")
        {
            await next();
            return;
        }
        var store=context.RequestServices.GetRequiredService<IWorkspaceAccessStore>();
        var settings=store.Settings("platform");
        context.Items[typeof(AdminSettings)] = settings;
        var reason=UnavailableReason(path,store.DisabledPage,store.Settings("general"),settings,store.Settings("schedule"));
        if (reason is null)
        {
            await next();
            return;
        }
        context.Response.StatusCode=StatusCodes.Status503ServiceUnavailable;
        context.Response.ContentType="text/html; charset=utf-8";
        await context.Response.WriteAsync($"""
            <!doctype html><html lang="en"><head><meta charset="utf-8">
            <meta name="viewport" content="width=device-width,initial-scale=1">
            <title>Page unavailable — SpeakUp</title><link rel="stylesheet" href="/css/base.css"><link rel="stylesheet" href="/css/shell.css">
            </head><body><section class="page-disabled-screen" role="alertdialog" aria-modal="true" aria-labelledby="page-disabled-title">
            <div class="page-disabled-card"><span class="page-disabled-icon" aria-hidden="true">!</span>
            <p class="eyebrow">{UnavailableLabel}</p><h1 id="page-disabled-title">{UnavailableHeading}</h1>
            <p class="page-disabled-reason" dir="auto">{WebUtility.HtmlEncode(reason)}</p>
            <a class="btn btnAccent" href="/">{DashboardLabel}</a></div></section></body></html>
            """);
    }

    public static string PageForRoute(string route)
    {
        var path = LegacyRoutes.AccessKey(route);
        return path switch
        {
            "/job seeker/schedule-practice" => "/job seeker/interview-setup.html",
            "/job seeker/repeat-practice" => "/job seeker/interview-setup.html",
            "/job seeker/advance-practice" or "/job seeker/finish-practice" or "/job seeker/retry-practice-review"
                or "/job seeker/practice-question-speech" or "/job seeker/transcribe-practice-answer" => "/job seeker/interview-room.html",
            "/job seeker/practice-action" => "/job seeker/history.html",
            "/job seeker/analyze-cv" or "/job seeker/save-description" or "/job seeker/delete-cv" or "/job seeker/optimized-cv"
                or "/job seeker/cv-history.html" or "/job seeker/delete-cv-analysis" or "/job seeker/optimized-cv-match"
                => "/job seeker/cv-analyzer.html",
            "/job seeker/save-profile" or "/job seeker/save-preferences" or "/job seeker/change-password"
                or "/job seeker/delete-account" or "/job seeker/save-avatar" or "/job seeker/export-profile" => "/job seeker/profile.html",
            "/job seeker/training-status" or "/job seeker/training-quiz" or "/job seeker/prepare-training-quiz"
                or "/job seeker/prepare-training-lesson" or "/job seeker/training-practice" => "/job seeker/ai-training-plan.html",
            "/job seeker/apply-job" or "/job seeker/save-job" => "/job seeker/find-jobs.html",
            "/job seeker/interview-coach" => "/job seeker/interview-coach.html",
            "/job seeker/review-coaching" => "/job seeker/session-details.html",
            "/job seeker/confirm-coaching" => "/job seeker/booking-confirmation.html",
            "/job seeker/respond-hiring-interview" => "/job seeker/interview-management.html",
            "/job seeker/save-application-follow-up" or "/job seeker/application-resume" or "/job seeker/save-application-preparation"
                => "/job seeker/application-details.html",
            "/employer/save-company" => "/employer/company-profile.html",
            "/employer/save-job" or "/employer/ai-job" => "/employer/create-edit-job.html",
            "/employer/job-status" => "/employer/manage-jobs.html",
            "/employer/move-application" => "/employer/recruitment-pipeline.html",
            "/employer/resume" or "/employer/save-scorecard" => "/employer/candidate-profile.html",
            "/employer/ai-candidate" => "/employer/ai-candidate-matching.html",
            "/employer/ai-interview" => "/employer/interview-calendar.html",
            "/employer/ai-message" or "/employer/send-message" => "/employer/employer-messages.html",
            "/employer/ai-copilot" => "/employer/hiring-insights.html",
            "/employer/schedule-interview" or "/employer/interview-status" => "/employer/interview-management.html",
            "/employer/save-settings" or "/employer/invite-team" or "/employer/respond-team" or "/employer/update-team"
                => "/employer/employer-settings.html",
            "/expert/save-availability" => "/expert/expert-availability.html",
            "/expert/respond-to-session" => "/expert/expert-session-details.html",
            "/expert/save-profile" => "/expert/expert-account.html",
            "/expert/manage-sessions.html" or "/expert/savesession" or "/expert/deletesession" => "/expert/manage-sessions.html",
            "/job seeker/cancel-coaching" or "/job seeker/join-session" => "/job seeker/my-sessions.html",
            "/expert/join-session" => "/expert/expert-sessions.html",
            "/coaching/details" or "/coaching/review" or "/coaching/confirmpage" or "/coaching/confirm" => "/expert/book-a-session.html",
            "/coaching/sessions" or "/coaching/cancel" or "/coaching/join" => "/job seeker/my-sessions.html",
            "/coaching/notes" => "/job seeker/expert-notes.html",
            _ => path
        };
    }

    public static string? UnavailableReason(string route, Func<string,string?> disabled,
        AdminSettings general, AdminSettings platform, AdminSettings schedule)
    {
        var path = LegacyRoutes.AccessKey(route);
        // ResearchEmployer serves both CV research and interview setup. Its purpose is validated in
        // the controller, so a page-specific middleware decision here would block the other feature.
        if (path == "/job seeker/research-employer")
            return general.On("maintenanceMode") ? "SpeakUp is temporarily unavailable while maintenance is in progress." : null;
        var page = PageForRoute(path);
        var reason = disabled(page);
        if (reason is null && path == "/job seeker/apply-job")
            reason = disabled("/job seeker/job-details.html");
        if (reason is null && general.On("maintenanceMode"))
            reason = "SpeakUp is temporarily unavailable while maintenance is in progress.";
        if (reason is null && !IsAvailable(page, platform, schedule))
            reason = "This feature is currently disabled for this workspace.";
        return reason;
    }

    public static string ResearchPageForPurpose(string? purpose) => purpose == "cv"
        ? "/job seeker/cv-analyzer.html" : "/job seeker/interview-setup.html";

    public static string? ResearchUnavailableReason(string? purpose, Func<string,string?> disabled, AdminSettings platform)
    {
        var page = ResearchPageForPurpose(purpose);
        var reason = disabled(page);
        if (reason is not null) return reason;
        return platform.On(purpose == "cv" ? "seeker-cv" : "seeker-practice", true)
            ? null : "This feature is disabled by the administrator.";
    }

    private static bool IsAvailable(string path,AdminSettings settings,AdminSettings schedule) => path switch
    {
        "/job seeker/interview-setup.html" or "/job seeker/interview-room.html" or "/job seeker/schedule-practice" => settings.On("seeker-practice",true),
        "/job seeker/cv-analyzer.html" => settings.On("seeker-cv",true),
        "/employer/ai-candidate-matching.html" => settings.On("employer-matching",true),
        "/expert/book-a-session.html" or "/job seeker/session-details.html" or "/job seeker/booking-confirmation.html"
            => settings.On("seeker-bookings",true) && !schedule.On("pause-bookings"),
        "/expert/expert-availability.html" or "/expert/expert-sessions.html" or "/expert/expert-session-details.html"
            or "/expert/manage-sessions.html"
            => settings.On("expert-bookings",true),
        _=>true
    };
}
