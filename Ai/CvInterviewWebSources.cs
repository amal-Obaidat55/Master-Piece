using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.AspNetCore.WebUtilities;
using SpeakUp.Models;

namespace SpeakUp.Ai;

public sealed partial class CvEmployerWebSources
{
    internal static string InterviewQuery(EmployerResearchRequest request) =>
        $"\"{request.CompanyName?.Replace("\"", "") }\" {request.JobTitle} interview questions experience".Trim();

    public async Task<CvWebSource[]> GatherInterviewSources(EmployerResearchRequest request,CancellationToken token,IEnumerable<ResearchSource>? discovered=null)
    {
        if (string.IsNullOrWhiteSpace(request.CompanyName)) return [];
        var query=InterviewQuery(request);
        var queries=new[] { query, query+" site:linkedin.com/posts", query+" site:linkedin.com/pulse" };
        var searches=await Task.WhenAll(queries.Select(q=>InterviewSearch(q,request,token)));
        var known=(discovered ?? []).Where(s=>EmployerResearch.PublicUrl(s.Url) && RelevantInterviewResult(request,s.Title,s.Url))
            .Select(s=>new CvWebSource(s.Title,s.Url,s.Title,Kind:"search_snippet"));
        var candidates=known.Concat(searches.SelectMany(x=>x)).DistinctBy(x=>x.Url,StringComparer.OrdinalIgnoreCase).Take(6).ToArray();
        var pages=await Task.WhenAll(candidates.Select(async candidate=>
        {
            var page=await ReadPage(candidate.Url,false,request,token,interview:true);
            if (page is null || !IsInterviewText(page.Title+" "+page.Text)
                || !EmployerResearchService.RoleMatches(request.JobTitle,page.Title+" "+page.Text)
                || new Uri(page.Url).AbsolutePath.Split('/').Any(segment=>segment is "jobs" or "careers")) return candidate;
            var text=InterviewExcerpt(page.Text);
            return page with { Text=text,Kind="interview_report" };
        }));
        return pages.DistinctBy(x=>Regex.Replace(x.Text,@"\s+"," ").Trim(),StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private async Task<CvWebSource[]> InterviewSearch(string query,EmployerResearchRequest request,CancellationToken token)
    {
        var api=await GoogleSearchApi(query,request,token);
        if (api.Length>0) return api;
        // Read public search results only. Access challenges and LinkedIn sign-in pages are never bypassed.
        var google=await Fetch("https://www.google.com/search?gbv=1&num=8&q="+Uri.EscapeDataString(query),token);
        var results=new List<CvWebSource>();
        if (google is { } page && !Regex.IsMatch(page.Text,@"unusual traffic|captcha|before you continue to google",RegexOptions.IgnoreCase,TimeSpan.FromSeconds(1)))
        {
            try
            {
                foreach (Match match in Regex.Matches(page.Text,"""<a\b[^>]*href=["']([^"']+)["'][^>]*>(.*?)</a>""",
                    RegexOptions.IgnoreCase|RegexOptions.Singleline,TimeSpan.FromSeconds(1)))
                {
                    var target=WebUtility.HtmlDecode(match.Groups[1].Value);
                    if (target.StartsWith("/url?",StringComparison.Ordinal))
                    {
                        var parameters=QueryHelpers.ParseQuery(target[5..]);
                        target=parameters.TryGetValue("q",out var q) ? q.ToString() : parameters.TryGetValue("url",out var u) ? u.ToString() : "";
                    }
                    if (!EmployerResearch.PublicUrl(target) || !Uri.TryCreate(target,UriKind.Absolute,out var uri)
                        || uri.Host.EndsWith("google.com",StringComparison.OrdinalIgnoreCase)) continue;
                    var title=PlainText(match.Groups[2].Value);
                    if (!RelevantInterviewResult(request,title,target)) continue;
                    results.Add(new(title,target,Clip(title,500),Kind:"search_snippet"));
                    if (results.Count==3) break;
                }
            }
            catch (RegexMatchTimeoutException) { }
        }
        if (results.Count>=2) return results.ToArray();
        var response=await Fetch("https://www.bing.com/search?format=rss&q="+Uri.EscapeDataString(query),token);
        if (response is null) return results.ToArray();
        try
        {
            using var reader=XmlReader.Create(new StringReader(response.Value.Text),new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null });
            foreach (var item in XDocument.Load(reader).Descendants("item").Take(8))
            {
                var url=item.Element("link")?.Value ?? "";
                var title=PlainText(item.Element("title")?.Value ?? "");
                var snippet=PlainText(item.Element("description")?.Value ?? "");
                if (EmployerResearch.PublicUrl(url) && RelevantInterviewResult(request,title+" "+snippet,url))
                    results.Add(new(title,url,Clip(snippet,900),Kind:"search_snippet"));
            }
        }
        catch (Exception error) when (error is XmlException or RegexMatchTimeoutException) { }
        return results.DistinctBy(x=>x.Url,StringComparer.OrdinalIgnoreCase).Take(4).ToArray();
    }

    private async Task<CvWebSource[]> GoogleSearchApi(string query,EmployerResearchRequest request,CancellationToken token)
    {
        var apiKey=configuration?["Search:SerperApiKey"] ?? configuration?["SERPER_API_KEY"];
        if (string.IsNullOrWhiteSpace(apiKey)) return [];
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            using var message=new HttpRequestMessage(HttpMethod.Post,"https://google.serper.dev/search");
            message.Headers.Add("X-API-KEY",apiKey.Trim());
            message.Content=JsonContent.Create(new { q=query,num=8 });
            using var response=await http.SendAsync(message,HttpCompletionOption.ResponseHeadersRead,deadline.Token);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength>1_000_000) return [];
            await using var stream=await response.Content.ReadAsStreamAsync(deadline.Token);
            using var json=await JsonDocument.ParseAsync(stream,cancellationToken:deadline.Token);
            if (!json.RootElement.TryGetProperty("organic",out var organic) || organic.ValueKind!=JsonValueKind.Array) return [];
            var results=new List<CvWebSource>();
            foreach (var item in organic.EnumerateArray().Take(8))
            {
                if (!item.TryGetProperty("link",out var link) || link.GetString() is not string url || !EmployerResearch.PublicUrl(url)) continue;
                var title=item.TryGetProperty("title",out var t) ? t.GetString() ?? "" : "";
                var snippet=item.TryGetProperty("snippet",out var s) ? s.GetString() ?? "" : "";
                if (RelevantInterviewResult(request,title+" "+snippet,url))
                    results.Add(new(title,url,Clip(snippet,900),Kind:"search_snippet"));
            }
            return results.ToArray();
        }
        catch (Exception error) when (error is OperationCanceledException or HttpRequestException or IOException or JsonException) { return []; }
    }

    private static bool RelevantInterviewResult(EmployerResearchRequest request,string text,string url) =>
        EmployerResearchService.CompanyMatchesText(request.CompanyName,text,Uri.UnescapeDataString(url))
        && EmployerResearchService.RoleMatches(request.JobTitle,text+" "+Uri.UnescapeDataString(url)) && IsInterviewText(text);

    internal static bool IsInterviewText(string text) => Regex.IsMatch(text,
        @"interview|interviewed|مقابل[ةات]|اسئلة|أسئلة",RegexOptions.IgnoreCase,TimeSpan.FromSeconds(1));

    private static string InterviewExcerpt(string text)
    {
        var lines=text.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        var selected=new SortedSet<int>();
        for (var i=0;i<Math.Min(4,lines.Length);i++) selected.Add(i);
        for (var i=0;i<lines.Length && selected.Count<45;i++)
            if (IsInterviewText(lines[i]) || lines[i].Contains('?') || lines[i].Contains('؟'))
                for (var n=Math.Max(0,i-1);n<=Math.Min(lines.Length-1,i+2);n++) selected.Add(n);
        return Clip(string.Join('\n',selected.Select(i=>lines[i])),6500);
    }
}
