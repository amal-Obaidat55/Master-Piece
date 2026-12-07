using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace SpeakUp.Models;

public sealed class AnswerDelivery
{
    [Range(0, 600_000)] public int SpeakingMs { get; set; }
    [Range(0, 600_000)] public int SpanMs { get; set; }
    [Range(0, 600_000)] public int LongestPauseMs { get; set; }
    [Range(0, 360)] public int? PitchRangeTenths { get; set; }

    public bool IsUsable => SpanMs is >= 5000 and <= 600_000 && SpeakingMs >= 1600 && SpeakingMs <= SpanMs &&
        LongestPauseMs >= 0 && LongestPauseMs <= SpanMs - SpeakingMs && PitchRangeTenths is null or (>= 0 and <= 360);

    public static AnswerDelivery? Read(string? json)
    {
        if (string.IsNullOrEmpty(json) || json.Length > 240) return null;
        try
        {
            var delivery = JsonSerializer.Deserialize<AnswerDelivery>(json, JsonSerializerOptions.Web);
            return delivery?.IsUsable == true ? delivery : null;
        }
        catch (JsonException) { return null; }
    }

    public static int WordCount(string? text) => text?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
        .Count(word => word.Any(char.IsLetter)) ?? 0;

}
