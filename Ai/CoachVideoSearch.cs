using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;
using SpeakUp.Models;

namespace SpeakUp.Ai;

public sealed partial class CoachVideoSearch(HttpClient http, IConfiguration configuration, IMemoryCache cache, ILogger<CoachVideoSearch> logger)
{
    private static readonly Dictionary<string, string> GeneralQueries = new()
    {
        ["interview-basics"] = "job interview preparation", ["self-introduction"] = "tell me about yourself interview",
        ["technical"] = "technical interview problem solving", ["job-search"] = "job search applications", ["salary"] = "salary negotiation"
    };

    public async Task<CoachVideoResults> Find(IEnumerable<string> topics, string language, IEnumerable<string> excludedUrls, int count, CancellationToken token)
    {
        var selected = topics.FirstOrDefault(IsKnownTopic) ?? "interview-basics";
        var topic = LearningResources.ById(selected);
        var query = (topic?.Title.Split('·')[0].Trim() ?? GeneralQueries[selected]) +
            (language == "ar" ? " شرح بالعربي" : " tutorial examples");
        var excluded = excludedUrls.Select(ResourceKey).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var videos = await SearchYoutube(selected, query, language, token);
        var resources = videos.Where(video => ResourceKey(video.Url) is { } key && excluded.Add(key)).Take(Math.Clamp(count, 1, 2)).ToArray();
        return new(resources, QueryHelpers.AddQueryString("https://www.youtube.com/results", "search_query", query));
    }

    internal static bool IsKnownTopic(string? topic) => LearningResources.IsKnown(topic) || topic is not null && GeneralQueries.ContainsKey(topic);

    internal static string? ResourceKey(string? url)
    {
        if (url is not { Length: > 0 and <= 500 } || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https") return null;
        string? id = uri.IdnHost switch
        {
            "youtu.be" => uri.AbsolutePath.Trim('/'),
            "youtube.com" or "www.youtube.com" or "m.youtube.com" or "www.youtube-nocookie.com" =>
                uri.AbsolutePath == "/watch" ? QueryHelpers.ParseQuery(uri.Query)["v"].FirstOrDefault() :
                uri.AbsolutePath.StartsWith("/shorts/") || uri.AbsolutePath.StartsWith("/embed/") ? uri.Segments.LastOrDefault() : null,
            _ => null
        };
        return IsVideoId(id) ? "youtube:" + id : uri.IdnHost + uri.AbsolutePath.TrimEnd('/');
    }

    private async Task<TrainingVideo[]> SearchYoutube(string topicId, string query, string language, CancellationToken token)
    {
        if (configuration["YouTube:ApiKey"]?.Trim() is not { Length: > 0 } apiKey) return [];
        var cacheKey = (typeof(CoachVideoSearch), topicId, language);
        if (cache.TryGetValue<TrainingVideo[]>(cacheKey, out var cached) && cached is not null) return cached;
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(8));
            using var search = await GetYoutube("search", apiKey, new()
            {
                ["part"] = "snippet", ["type"] = "video", ["q"] = query, ["relevanceLanguage"] = language,
                ["maxResults"] = "12", ["safeSearch"] = "strict", ["fields"] = "items(id(videoId))"
            }, deadline.Token);
            var ids = Items(search).Select(item => JsonText(item, "id", "videoId")).OfType<string>().Where(IsVideoId).Distinct().ToArray();
            if (ids.Length == 0) return [];
            using var details = await GetYoutube("videos", apiKey, new()
            {
                ["part"] = "snippet,status", ["id"] = string.Join(',', ids),
                ["fields"] = "items(id,snippet(title,description,defaultAudioLanguage,liveBroadcastContent),status(privacyStatus,embeddable))"
            }, deadline.Token);
            var results = Items(details).Where(item => JsonText(item, "status", "privacyStatus") == "public" &&
                JsonText(item, "snippet", "liveBroadcastContent") is not ("live" or "upcoming") &&
                JsonText(item, "snippet", "defaultAudioLanguage")?.Split('-', 2)[0] == language &&
                Relevant(topicId, JsonText(item, "snippet", "title") ?? "", JsonText(item, "snippet", "description") ?? ""))
                .Where(item => IsVideoId(JsonText(item, "id")))
                .Select(item => new TrainingVideo(WebUtility.HtmlDecode(JsonText(item, "snippet", "title")) ?? query,
                    "https://www.youtube.com/watch?v=" + JsonText(item, "id"), Language: language,
                    Reason: language == "ar" ? "عنوان الفيديو ووصفه يطابقان موضوع التدريب؛ راجع المحتوى مع التمرين." : "The video's title and description match this training topic; use it with the exercise."))
                .ToArray();
            return cache.Set(cacheKey, results, TimeSpan.FromMinutes(20));
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { logger.LogInformation("Video lookup timed out."); }
        catch (Exception error) when (error is HttpRequestException or IOException or JsonException or InvalidOperationException)
        { logger.LogInformation("Video lookup unavailable ({ErrorType}).", error.GetType().Name); }
        return [];
    }

    public static bool Relevant(string topicId, string title, string description)
    {
        var text = title + " " + description;
        if (LearningResources.ById(topicId) is { } topic)
            return Regex.IsMatch(text, topic.Match, RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100));
        return topicId switch
        {
            "self-introduction" => Regex.IsMatch(text, "tell me about yourself|introduc|عرف عن نفسك", RegexOptions.IgnoreCase),
            "technical" => Regex.IsMatch(text, "technical interview|coding interview|مقابلة تقنية|المقابلات التقنية", RegexOptions.IgnoreCase),
            "salary" => Regex.IsMatch(text, "salary|compensation|راتب|الراتب", RegexOptions.IgnoreCase),
            "job-search" => Regex.IsMatch(text, "job search|job application|البحث عن عمل|البحث عن وظيفة", RegexOptions.IgnoreCase),
            _ => Regex.IsMatch(text, "interview|مقابلة|المقابلات", RegexOptions.IgnoreCase)
        };
    }

    private async Task<JsonDocument> GetYoutube(string endpoint, string key, Dictionary<string, string?> parameters, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, QueryHelpers.AddQueryString(endpoint, parameters));
        request.Headers.Add("X-Goog-Api-Key", key);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(token), cancellationToken: token);
    }
    private static IEnumerable<JsonElement> Items(JsonDocument doc) => doc.RootElement.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array ? items.EnumerateArray() : [];
    private static string? JsonText(JsonElement item, string key, string? child = null) => item.TryGetProperty(key, out var value)
        ? child is not null ? JsonText(value, child) : value.ValueKind == JsonValueKind.String ? value.GetString() : null : null;
    private static bool IsVideoId(string? value) => value is not null && VideoIdPattern().IsMatch(value);
    [GeneratedRegex(@"\A[A-Za-z0-9_-]{11}\z")]
    private static partial Regex VideoIdPattern();
}
public sealed record CoachVideoResults(IReadOnlyList<TrainingVideo> Videos, string SearchUrl);
