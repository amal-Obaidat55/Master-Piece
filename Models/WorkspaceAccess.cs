using System.Net;

namespace SpeakUp.Models;

public static class WorkspaceAccess
{
    public static async Task Check(HttpContext context, Func<Task> next)
    {
        var path=context.Request.Path.Value?.ToLowerInvariant() ?? "";
        var role=path.StartsWith("/job seeker/") ? "job_seeker" :
            path.StartsWith("/employer/") ? "employer" : path.StartsWith("/expert/") ? "expert" : "";
        if (role=="" || context.User.IsInRole("admin") || path is "/job seeker/auth.html" or "/job seeker/login"
            or "/job seeker/signup" or "/job seeker/index.html")
        {
            await next();
            return;
        }
        var store=context.RequestServices.GetRequiredService<AdminStore>();
        var settings=store.Settings("platform");
        var page=path switch
        {
            "/job seeker/schedule-practice" => "/job seeker/interview-setup.html",
            "/job seeker/repeat-practice" => "/job seeker/interview-setup.html",
            "/job seeker/finish-practice" => "/job seeker/interview-room.html",
            "/job seeker/practice-action" => "/job seeker/history.html",
            "/job seeker/analyze-cv" or "/job seeker/save-description" or "/job seeker/delete-cv" or "/job seeker/optimized-cv"
                => "/job seeker/cv-analyzer.html",
            "/job seeker/save-profile" or "/job seeker/save-preferences" or "/job seeker/change-password"
                or "/job seeker/delete-account" or "/job seeker/save-avatar" or "/job seeker/export-profile" => "/job seeker/profile.html",
            "/job seeker/training-status" => "/job seeker/ai-training-plan.html",
            "/job seeker/review-coaching" => "/job seeker/session-details.html",
            "/job seeker/confirm-coaching" => "/job seeker/booking-confirmation.html",
            "/job seeker/respond-hiring-interview" => "/job seeker/interview-management.html",
            "/employer/save-company" => "/employer/company-profile.html",
            "/employer/save-job" => "/employer/create-edit-job.html",
            "/employer/job-status" => "/employer/manage-jobs.html",
            "/employer/move-application" => "/employer/recruitment-pipeline.html",
            "/employer/resume" => "/employer/candidate-profile.html",
            "/employer/schedule-interview" or "/employer/interview-status" => "/employer/interview-management.html",
            "/employer/save-settings" or "/employer/invite-team" or "/employer/respond-team" or "/employer/update-team"
                => "/employer/employer-settings.html",
            "/expert/save-availability" => "/expert/expert-availability.html",
            "/expert/respond-to-session" => "/expert/expert-session-details.html",
            "/expert/save-profile" => "/expert/expert-account.html",
            _ => path
        };
        var reason=store.DisabledPage(page);
        if (store.Settings("general").On("maintenanceMode"))
            reason="SpeakUp is temporarily unavailable while maintenance is in progress.";
        if (reason is null && !IsAvailable(page,settings,store.Settings("schedule")))
            reason="This feature is currently disabled for this workspace.";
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
            <p class="eyebrow">Workspace page unavailable</p><h1 id="page-disabled-title">This page is temporarily unavailable</h1>
            <p class="page-disabled-reason">{WebUtility.HtmlEncode(reason)}</p>
            <a class="btn btnAccent" href="/">Go to dashboard</a></div></section></body></html>
            """);
    }

    private static bool IsAvailable(string path,AdminSettings settings,AdminSettings schedule) => path switch
    {
        "/job seeker/interview-setup.html" or "/job seeker/interview-room.html" or "/job seeker/schedule-practice" => settings.On("seeker-practice",true),
        "/job seeker/cv-analyzer.html" => settings.On("seeker-cv",true),
        "/employer/ai-candidate-matching.html" => settings.On("employer-matching",true),
        "/expert/book-a-session.html" or "/job seeker/session-details.html" or "/job seeker/booking-confirmation.html"
            => settings.On("seeker-bookings",true) && !schedule.On("pause-bookings"),
        "/expert/expert-availability.html" or "/expert/expert-sessions.html" or "/expert/expert-session-details.html"
            => settings.On("expert-bookings",true),
        _=>true
    };
}
