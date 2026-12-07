using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;
using SpeakUp.Models;

namespace SpeakUp.Ai;

public sealed partial class CoachVideoSearch(HttpClient http, IConfiguration configuration, IMemoryCache cache, ILogger<CoachVideoSearch> logger)
{
    private const string YoutubeWatch = "https://www.youtube.com/watch?v=";

    private static readonly IReadOnlyDictionary<string, VideoTopic> Topics = new Dictionary<string, VideoTopic>(StringComparer.Ordinal)
    {
        ["interview-basics"] = new("job interview preparation sample questions and answers", "التحضير لمقابلة العمل أسئلة وأجوبة مقابلة شخصية بالعربي",
            [Video("أمثلة على أسئلة المقابلة الشخصية وإجاباتها", "OwU1jMHKuC8"), Video("كيف تجتاز المقابلة الشخصية بنجاح", "AbhQAAW8dLI")],
            [Video("Practising common interview questions · Indeed", "kDwyE0ydjNM"), Video("Behavioural interview questions and examples · CareerVidz", "VsxkW_EUxtk")]),
        ["self-introduction"] = new("tell me about yourself interview practice introduction", "كيف تعرف عن نفسك في مقابلة العمل بالعربي أمثلة",
            [Video("كيف تعرّف عن نفسك في مقابلة العمل؟", "YA3Vsq_UZ_s"), Video("كيف تقدّم نفسك بثقة في لقاءات العمل؟", "H76NccHqmUE")],
            [Video("How to introduce yourself in an interview · Indeed", "kDwyE0ydjNM")]),
        ["star"] = new("STAR method behavioural interview full example answer", "طريقة STAR المقابلة السلوكية مثال كامل بالعربي",
            [new("مثال كامل لإجابة مقابلة وظيفية بطريقة STAR", "https://qzzkc.com/videos/watch/Tlqo7q743xI"), Video("التدرّب على أسئلة المقابلة الشخصية", "OwU1jMHKuC8")],
            [Video("Behavioural interview answers using STAR · CareerVidz", "VsxkW_EUxtk"), Video("More STAR interview answer examples · CareerVidz", "CSq6DoSOhcY")]),
        ["technical"] = new("technical job interview problem solving practice interview", "تدريب المقابلة التقنية للمبرمجين حل أسئلة مقابلة بالعربي",
            [Video("تدريب على سؤال مقابلة عن معالجة الاستثناءات بالعربي", "BQ-lWHX1GAw")],
            [Video("A mock coding interview question · Life at Google", "Ti5vfu9arXQ")]),
        ["sql"] = new("SQL job interview practice joins grouping sample questions", "تدريب SQL بالعربي الاستعلامات وأسئلة المقابلات",
            [Video("تدريب عملي على SQL بالعربي", "UFsTJ1zanXU")], []),
        ["delivery"] = new("speak clearly and confidently in a job interview practice", "التحدث بثقة ووضوح في مقابلة العمل تدريب بالعربي",
            [Video("كيف تقدّم نفسك بثقة في لقاءات العمل؟", "H76NccHqmUE"), Video("كيف تعرّف عن نفسك في مقابلة العمل؟", "YA3Vsq_UZ_s")],
            [Video("Speaking clearly and confidently in a job interview · CareerVidz", "1bG36FRi9SE")]),
        ["language-en"] = new("English speaking practice for job interviews", "تدريب التحدث بالإنجليزي في مقابلة العمل شرح بالعربي",
            [Video("شرح أسئلة مقابلة العمل بالإنجليزي ونماذج الإجابات", "trnnBL6itis")],
            [Video("English speaking practice for job interviews · CareerVidz", "1bG36FRi9SE")]),
        ["cv"] = new("write a resume for a job ATS resume tips", "كيفية كتابة سيرة ذاتية للمقابلات ونظام ATS شرح بالعربي",
            [Video("كيف تكتب سيرة ذاتية مناسبة لنظام ATS؟", "GL0nnQffFuU"), Video("كتابة السيرة الذاتية واستخدام الكلمات المفتاحية", "LD9Z3Y9-IGg")],
            [Video("A guide to applicant tracking systems · Indeed", "DksA_vF84JA"), Video("How to write a strong résumé · Indeed", "LcohcyoCXn8")]),
        ["job-search"] = new("job search and job application tips career coach", "طريقة البحث والتقديم للوظائف على لينكدإن شرح بالعربي",
            [Video("البحث عن وظائف على لينكدإن", "WKUxCb70oOo"), Video("دليل لينكدإن للباحثين عن عمل", "ESpaMSxqyv8")],
            [Video("How to find your first job · Indeed", "ftNWB1wa9Vc"), Video("Five job search tips · Indeed", "JF0IukoW8to")]),
        ["salary"] = new("negotiate salary job offer examples career coach", "التفاوض على الراتب عند عرض العمل أمثلة بالعربي",
            [Video("التفاوض على الراتب خلال عرض العمل", "l8ywCU98F_E")],
            [Video("Asking for more money after a job offer · Indeed", "Xap454_Nq2g")])
    };

    public async Task<CoachVideoResults> Find(IEnumerable<string> topics, string language,
        IEnumerable<string> excludedUrls, int count, CancellationToken token)
    {
        var chosen = topics.Where(Topics.ContainsKey).Distinct(StringComparer.Ordinal).Take(2).ToArray();
        if (chosen.Length == 0) chosen = ["interview-basics"];
        var primary = Topics[chosen[0]];
        var query = primary.Query(language);
        var excluded = excludedUrls.Select(ResourceKey).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var resources = new List<TrainingVideo>();

        var live = await SearchYoutube(chosen[0], query, language, token);
        foreach (var video in live.Concat(chosen.SelectMany(key => Topics[key].Videos(language))))
        {
            if (ResourceKey(video.Url) is { } key && excluded.Add(key)) resources.Add(video);
            if (resources.Count >= count) break;
        }

        var searchUrl = QueryHelpers.AddQueryString("https://www.youtube.com/results", new Dictionary<string, string?>
        {
            ["search_query"] = query, ["hl"] = language
        });
        return new(resources, searchUrl);
    }

    internal static bool IsKnownTopic(string? topic) => topic is not null && Topics.ContainsKey(topic);

    internal static string? ResourceKey(string? url)
    {
        if (url is not { Length: > 0 and <= 500 } || !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps) return null;
        string? videoId = uri.IdnHost switch
        {
            "youtu.be" => uri.AbsolutePath.Trim('/'),
            "youtube.com" or "www.youtube.com" or "m.youtube.com" or "www.youtube-nocookie.com" =>
                uri.AbsolutePath == "/watch" ? QueryHelpers.ParseQuery(uri.Query)["v"].FirstOrDefault()
                    : uri.AbsolutePath.StartsWith("/shorts/", StringComparison.Ordinal) || uri.AbsolutePath.StartsWith("/embed/", StringComparison.Ordinal)
                    ? uri.Segments.LastOrDefault() : null,
            "qzzkc.com" when uri.AbsolutePath.StartsWith("/videos/watch/", StringComparison.Ordinal) => uri.Segments.LastOrDefault(),
            _ => null
        };
        return IsVideoId(videoId) ? "youtube:" + videoId : uri.IdnHost + uri.AbsolutePath.TrimEnd('/');
    }

    private async Task<TrainingVideo[]> SearchYoutube(string topic, string query, string language, CancellationToken token)
    {
        if (configuration["YouTube:ApiKey"]?.Trim() is not { Length: > 0 } apiKey) return [];
        var cacheKey = (typeof(CoachVideoSearch), topic, language);
        if (cache.TryGetValue<TrainingVideo[]>(cacheKey, out var cached) && cached is not null) return cached;
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(5));
            using var search = await GetYoutube("search", apiKey, new()
            {
                ["part"] = "snippet", ["type"] = "video", ["q"] = query, ["relevanceLanguage"] = language,
                ["maxResults"] = "12", ["safeSearch"] = "strict", ["fields"] = "items(id(videoId))"
            }, deadline.Token);
            var ids = Items(search).Select(item => JsonText(item, "id", "videoId")).OfType<string>()
                .Where(IsVideoId).Distinct(StringComparer.Ordinal).ToArray();

            if (ids.Length == 0) return cache.Set(cacheKey, Array.Empty<TrainingVideo>(), TimeSpan.FromMinutes(2));
            using var details = await GetYoutube("videos", apiKey, new()
            {
                ["part"] = "snippet,status", ["id"] = string.Join(',', ids),
                ["fields"] = "items(id,snippet(title,defaultAudioLanguage,liveBroadcastContent),status(privacyStatus))"
            }, deadline.Token);
            var titles = Items(details).Where(item => JsonText(item, "status", "privacyStatus") == "public" &&
                    JsonText(item, "snippet", "liveBroadcastContent") is not ("live" or "upcoming") &&
                    string.Equals(JsonText(item, "snippet", "defaultAudioLanguage")?.Split('-', 2)[0], language, StringComparison.OrdinalIgnoreCase))
                .Select(item => (Id: JsonText(item, "id"), Title: WebUtility.HtmlDecode(JsonText(item, "snippet", "title"))?.Trim()))
                .Where(item => IsVideoId(item.Id) && item.Title is { Length: > 0 and <= 150 })
                .DistinctBy(item => item.Id).ToDictionary(item => item.Id!, item => item.Title!, StringComparer.Ordinal);
            var result = ids.Where(titles.ContainsKey).Select(id => Video(titles[id], id)).ToArray();
            return cache.Set(cacheKey, result, TimeSpan.FromMinutes(result.Length > 0 ? 30 : 2));
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            logger.LogInformation("Coach video lookup timed out.");
        }
        catch (Exception error) when (error is HttpRequestException or IOException or JsonException or InvalidOperationException)
        {
            logger.LogInformation("Coach video lookup unavailable ({ErrorType}).", error.GetType().Name);
        }
        return cache.Set(cacheKey, Array.Empty<TrainingVideo>(), TimeSpan.FromMinutes(2));
    }

    private async Task<JsonDocument> GetYoutube(string endpoint, string key, Dictionary<string, string?> parameters, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, QueryHelpers.AddQueryString(endpoint, parameters));
        request.Headers.Add("X-Goog-Api-Key", key);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(token), cancellationToken: token);
    }

    private static IEnumerable<JsonElement> Items(JsonDocument response) =>
        response.RootElement.ValueKind == JsonValueKind.Object && response.RootElement.TryGetProperty("items", out var items) &&
        items.ValueKind == JsonValueKind.Array ? items.EnumerateArray() : [];

    private static string? JsonText(JsonElement item, string key, string? child = null)
    {
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty(key, out var value)) return null;
        if (child is not null) return JsonText(value, child);
        return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private static bool IsVideoId(string? value) => value is not null && VideoIdPattern().IsMatch(value);
    private static TrainingVideo Video(string title, string id) => new(title, YoutubeWatch + id);

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{11}\z")]
    private static partial Regex VideoIdPattern();

    private sealed record VideoTopic(string EnglishQuery, string ArabicQuery, TrainingVideo[] Arabic, TrainingVideo[] English)
    {
        public string Query(string language) => language == "ar" ? ArabicQuery : EnglishQuery;
        public TrainingVideo[] Videos(string language) => language == "ar" ? Arabic : English;
    }
}

public sealed record CoachVideoResults(IReadOnlyList<TrainingVideo> Videos, string SearchUrl);
