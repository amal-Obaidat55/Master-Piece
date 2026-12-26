using System.Text.Json;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace SpeakUp.Models;

// A short paper scene for the next page, set only after an action succeeded. The kinds are drawn in wwwroot/js/paper-scenes.js.
public sealed record PaperScene(string Kind, string Message, string? Title = null, string? Detail = null, string? Stamp = null, DateTime? At = null)
{
    public const string Key = "PaperScene";
    public void Show(ITempDataDictionary next) => next[Key] = JsonSerializer.Serialize(this, JsonSerializerOptions.Web);

    // A rejection is never turned into a scene.
    public static PaperScene? ForStage(string stage, string candidate, string job) => stage switch
    {
        "rejected" => null,
        "hired" => new("hired", "Application stage updated.", candidate, job),
        _ => new("stage", "Application stage updated.", candidate, job, EmployerText.Stage(stage))
    };
}
