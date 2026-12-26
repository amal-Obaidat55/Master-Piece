using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Caching.Memory;
using SpeakUp.Models;

namespace SpeakUp.Ai;

public sealed record OfficialSource(LearningTopic Topic, string Text, string Hash);

public sealed class OfficialResourceService(HttpClient http, IMemoryCache cache, ILogger<OfficialResourceService> logger)
{
    public async Task<OfficialSource?> Read(LearningTopic topic, CancellationToken token)
    {
        if (!topic.Available || LearningResources.ById(topic.Id) is not { } known || known.Url != topic.Url) return null;
        foreach (var url in new[] { topic.Url }.Concat(known.OfficialAlternatives ?? []))
        {
            var candidate = topic with { Url = url, Title = url == topic.Url ? topic.Title : $"{topic.Title.Split('·')[0].Trim()} · {new Uri(url).Host}" };
            if (await ReadPage(candidate, token) is { } source) return source;
        }
        return null;
    }

    public Task<OfficialSource?> ReadDiscovered(LearningTopic topic, CancellationToken token) =>
        TrustedDocumentation(topic.Url) ? ReadPage(topic, token) : Task.FromResult<OfficialSource?>(null);

    public static bool TrustedDocumentation(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        uri.Scheme == "https" && uri.IsDefaultPort && string.IsNullOrEmpty(uri.UserInfo) && uri.Host is
        ("www.w3schools.com" or "learn.microsoft.com" or "developer.mozilla.org" or "react.dev" or "docs.python.org" or
        "git-scm.com" or "nodejs.org" or "www.typescriptlang.org" or "docs.docker.com" or "kubernetes.io" or
        "angular.dev" or "vuejs.org" or "docs.djangoproject.com" or "docs.github.com" or "dev.mysql.com" or "www.postgresql.org");

    private async Task<OfficialSource?> ReadPage(LearningTopic topic, CancellationToken token)
    {
        var key = (typeof(OfficialResourceService), topic.Url);
        if (cache.TryGetValue<OfficialSource>(key, out var cached) && cached is not null) return cached with { Topic = topic };
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(12));
        try
        {
            var original = new Uri(topic.Url);
            var url = original;
            for (var redirects = 0; redirects <= 3; redirects++)
            {
                using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
                if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location)
                {
                    url = new Uri(url, location);
                    if (url.Scheme != "https" || url.Host != original.Host || !string.IsNullOrEmpty(url.UserInfo)) return null;
                    continue;
                }
                if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType is not ("text/html" or "text/plain")) return null;
                await response.Content.LoadIntoBufferAsync(800_000, deadline.Token);
                var html = await response.Content.ReadAsStringAsync(deadline.Token);
                html = LessonHtml(html, original.Host);
                var text = Regex.Replace(html, @"<(script|style|nav|header|footer)\b[^>]*>[\s\S]*?</\1>", " ", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
                text = text.Replace('\n', ' ').Replace('\r', ' ');
                text = Regex.Replace(text, @"<h[1-3]\b[^>]*>", "\n## ", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
                text = Regex.Replace(text, @"</(?:p|li|tr|h[1-6]|pre)>|<hr\b[^>]*>", "\n", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
                text = Regex.Replace(text, @"<[^>]+>", " ", RegexOptions.None, TimeSpan.FromSeconds(1));
                text = string.Join('\n', WebUtility.HtmlDecode(text).Split('\n').Select(Normalize).Where(line => line.Length > 0));
                if (text.Length < 250 || !topic.Keywords.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase))) return null;
                text = text[..Math.Min(text.Length, 60_000)];
                var source = new OfficialSource(topic, text, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))));
                return cache.Set(key, source, TimeSpan.FromHours(6));
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { logger.LogInformation("Official source lookup timed out for {Topic}.", topic.Id); }
        catch (Exception error) when (error is HttpRequestException or IOException or RegexMatchTimeoutException)
        { logger.LogInformation("Official source lookup failed for {Topic} ({ErrorType}).", topic.Id, error.GetType().Name); }
        return null;
    }

    // Course advertisements are styled cards inside the lesson itself.
    private static string WithoutPromotions(string body)
    {
        while (Regex.Match(body, "<div\\b[^>]*style=[\"'][^\"']*border-radius:\\s*12px;\\s*padding:\\s*28px[^>]*>", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)) is { Success: true } card)
        {
            var depth = 0; var finish = body.Length;
            foreach (Match tag in Regex.Matches(body[card.Index..], @"</?div\b[^>]*>", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)))
            {
                depth += tag.Value.StartsWith("</", StringComparison.Ordinal) ? -1 : 1;
                if (depth == 0) { finish = card.Index + tag.Index + tag.Length; break; }
            }
            body = body.Remove(card.Index, finish - card.Index);
        }
        return body;
    }

    public static string Normalize(string text) => Regex.Replace(text, @"\s+", " ").Trim();

    public static string LessonHtml(string html, string host)
    {
        if (host is "www.w3schools.com" or "w3schools.com")
        {
            // W3Schools uses a nested div, not a main/article element. Exclude the entire tutorial menu.
            html = Regex.Replace(html, @"<(script|style)\b[^>]*>[\s\S]*?</\1>", " ", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
            // Commented-out copies of the layout hold a second id='main' and unbalanced divs.
            html = Regex.Replace(html, @"<!--[\s\S]*?-->", " ", RegexOptions.None, TimeSpan.FromSeconds(1));
            var start = Regex.Match(html, "<div\\b[^>]*\\bid=[\"']main[\"'][^>]*>", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
            if (!start.Success) return "";
            var depth = 1;
            var body = html[(start.Index + start.Length)..];
            foreach (Match tag in Regex.Matches(body, @"</?div\b[^>]*>", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)))
            {
                depth += tag.Value.StartsWith("</", StringComparison.Ordinal) ? -1 : 1;
                if (depth == 0) { body = body[..tag.Index]; break; }
            }
            // Ads and course promotions follow the lesson's bottom navigation.
            var end = Regex.Match(body, "<div\\b[^>]*(?:class=[\"'][^\"']*bottomad|id=[\"'](?:bottomads|exercisecontainer))", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
            return WithoutPromotions(end.Success ? body[..end.Index] : body);
        }
        var main = Regex.Match(html, @"<(?:main|article)\b[^>]*>([\s\S]*?)</(?:main|article)>", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
        html = main.Success ? main.Groups[1].Value : html;
        var related = Regex.Match(html, "<h2\\b[^>]*\\bid=[\"'](?:related[-_]content|see[-_]also|feedback|additional[-_]resources)[\"'][^>]*>", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
        return related.Success ? html[..related.Index] : html;
    }
}
