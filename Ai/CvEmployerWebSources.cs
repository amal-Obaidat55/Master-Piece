using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using SpeakUp.Models;

namespace SpeakUp.Ai;

public sealed record CvWebSource(string Title, string Url, string Text, bool ExactPosting = false, string? PostingDescription = null,
    string Kind = "company");

public sealed partial class CvEmployerWebSources(HttpClient http,IConfiguration? configuration=null)
{
    public static SocketsHttpHandler CreateHandler() => new()
    {
        AllowAutoRedirect = false, UseProxy = false, UseCookies = false,
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
        ConnectTimeout = TimeSpan.FromSeconds(6),
        ConnectCallback = async (context, token) =>
        {
            var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, token);
            var address = addresses.FirstOrDefault(IsPublicAddress) ?? throw new HttpRequestException("No public address.");
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            try { await socket.ConnectAsync(address, context.DnsEndPoint.Port, token); return new NetworkStream(socket, ownsSocket: true); }
            catch { socket.Dispose(); throw; }
        }
    };

    internal static bool IsPublicAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        var bytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
            return (bytes[0] & 0xe0) == 0x20 && !(bytes[0] == 0x20 && bytes[1] == 0x01 && (bytes[2] == 0 || bytes[2] == 0x0d && bytes[3] == 0xb8));
        return bytes[0] is not (0 or 10 or 127) && bytes[0] < 224 &&
            !(bytes[0] == 169 && bytes[1] == 254) && !(bytes[0] == 172 && bytes[1] is >= 16 and <= 31) &&
            !(bytes[0] == 192 && bytes[1] is 0 or 168) && !(bytes[0] == 100 && bytes[1] is >= 64 and <= 127) &&
            !(bytes[0] == 198 && bytes[1] is 18 or 19 or 51) && !(bytes[0] == 203 && bytes[1] == 0 && bytes[2] == 113);
    }

    public async Task<CvWebSource[]> Gather(EmployerResearchRequest request, CancellationToken token)
    {
        var posting = ReadPage(request.JobPostingUrl, true, request, token);
        var company = ReadPage(request.CompanyWebsite, false, request, token);
        var search = Search(request, token);
        await Task.WhenAll(posting, company, search);
        return new[] { await posting, await company }.OfType<CvWebSource>().Concat(await search)
            .DistinctBy(source => source.Url, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private async Task<CvWebSource[]> Search(EmployerResearchRequest request, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(request.CompanyName)) return [];
        var query = $"{request.CompanyName} {request.JobTitle} official company careers";
        var response = await Fetch("https://www.bing.com/search?format=rss&q=" + Uri.EscapeDataString(query), token);
        if (response is not { } rss) return [];
        try
        {
            using var reader = XmlReader.Create(new StringReader(rss.Text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            var collected = new List<CvWebSource>();
            foreach (var item in XDocument.Load(reader).Descendants("item").Take(10))
            {
                var url = item.Element("link")?.Value;
                if (!EmployerResearch.PublicUrl(url)) continue;
                var snippet = PlainText(item.Element("description")?.Value ?? "");
                var title = item.Element("title")?.Value ?? url!;
                if (snippet.Length > 30 && EmployerResearchService.CompanyMatchesText(request.CompanyName, title, snippet)
                    && EmployerResearchService.RoleMatches(request.JobTitle, title + " " + snippet))
                    collected.Add(new(title, url!, Clip(snippet, 500)));
                if (collected.Count == 4) break;
            }
            return collected.ToArray();
        }
        catch (Exception error) when (error is XmlException or RegexMatchTimeoutException) { return []; }
    }

    private async Task<CvWebSource?> ReadPage(string? url, bool posting, EmployerResearchRequest request, CancellationToken token,bool interview=false)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        var page = await Fetch(url, token);
        if (page is null || page.Value.Type is not ("text/html" or "text/plain" or "application/xhtml+xml")) return null;
        try
        {
            var title = Regex.Match(page.Value.Text, @"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline, TimeSpan.FromSeconds(1));
            var name = title.Success ? Clip(PlainText(title.Groups[1].Value), 160) : page.Value.Url;
            var structured = posting ? StructuredDescription(page.Value.Text, request) : null;
            if (structured is not null)
                return new(name, page.Value.Url, Clip(structured, 5000), true, structured);

            var linkedInPosting = posting && (IsLinkedInUrl(url) || IsLinkedInUrl(page.Value.Url));
            if (linkedInPosting)
            {
                var publicDescription = LinkedInDescription(page.Value.Text);
                if (publicDescription is not null
                    && EmployerResearchService.CompanyMatchesText(request.CompanyName, name, publicDescription)
                    && EmployerResearchService.RoleMatches(request.JobTitle, name + " " + publicDescription))
                    return new(name, page.Value.Url, Clip(publicDescription, 5000), true, Clip(publicDescription, 8000));
                var summary = MetaDescription(page.Value.Text);
                if (summary is null || !EmployerResearchService.CompanyMatchesText(request.CompanyName, name, summary)
                    || !EmployerResearchService.RoleMatches(request.JobTitle, name + " " + summary)) return null;
                return new(name, page.Value.Url, Clip(summary, 1800));
            }

            var text = PlainText(page.Value.Text);
            if (text.Length < 80 || Regex.IsMatch(text, @"authwall|join linkedin to view|sign in to view|security verification|verify you are human", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1))) return null;
            if (!posting && !string.IsNullOrWhiteSpace(request.CompanyName)
                && !EmployerResearchService.CompanyMatchesText(request.CompanyName, name, new Uri(page.Value.Url).Host, text)) return null;
            var verifiedPosting = posting
                && EmployerResearchService.CompanyMatchesText(request.CompanyName, name, text)
                && EmployerResearchService.RoleMatches(request.JobTitle, name + " " + text);
            return new(name, page.Value.Url, Clip(text, interview ? 14000 : posting ? 5500 : 2200), verifiedPosting,
                verifiedPosting ? Clip(text, 5000) : null);
        }
        catch (RegexMatchTimeoutException) { return null; }
    }

    private async Task<(string Url, string Text, string Type)?> Fetch(string url, CancellationToken token)
    {
        // ResponseHeadersRead does not apply HttpClient.Timeout to the response body.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            for (var redirects = 0; redirects < 5; redirects++)
            {
                if (!EmployerResearch.PublicUrl(url)) return null;
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.UserAgent.ParseAdd("SpeakUp-CompanyResearch/1.0");
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
                if ((int)response.StatusCode is >= 300 and < 400)
                {
                    if (response.Headers.Location is not { } location) return null;
                    url = new Uri(new Uri(url), location).AbsoluteUri;
                    continue;
                }
                if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > 1_000_000) return null;
                await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token);
                using var buffer = new MemoryStream();
                var chunk = new byte[8192];
                int read;
                while ((read = await stream.ReadAsync(chunk, deadline.Token)) > 0)
                {
                    if (buffer.Length + read > 1_000_000) return null;
                    buffer.Write(chunk, 0, read);
                }
                return (url, Encoding.UTF8.GetString(buffer.ToArray()), response.Content.Headers.ContentType?.MediaType ?? "");
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is HttpRequestException or IOException or UriFormatException) { }
        return null;
    }

    private static string PlainText(string html)
    {
        var text = Regex.Replace(html, @"<(script|style|noscript)\b[^>]*>.*?</\1\s*>", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline, TimeSpan.FromSeconds(1));
        text = Regex.Replace(text, @"<br\b[^>]*>|</(?:p|div|li|h[1-6]|section|ul|ol)>", "\n", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
        text = Regex.Replace(text, @"<li\b[^>]*>", "\n• ", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
        text = Regex.Replace(text, @"<[^>]+>", " ", RegexOptions.Singleline, TimeSpan.FromSeconds(1));
        var lines = WebUtility.HtmlDecode(text).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return string.Join('\n', lines.Select(line => Regex.Replace(line, @"\s+", " ", RegexOptions.None, TimeSpan.FromSeconds(1))));
    }

    private static string? StructuredDescription(string html, EmployerResearchRequest request)
    {
        var scripts = Regex.Matches(html, """<script\b[^>]*\btype\s*=\s*["']application/ld\+json["'][^>]*>(.*?)</script\s*>""",
            RegexOptions.IgnoreCase | RegexOptions.Singleline, TimeSpan.FromSeconds(1));
        string? description = null;
        foreach (Match script in scripts.Take(12))
        {
            try
            {
                using var json = JsonDocument.Parse(script.Groups[1].Value);
                foreach (var job in FindJobPostings(json.RootElement))
                {
                    string? employer = null;
                    if (job.TryGetProperty("hiringOrganization", out var organization))
                    {
                        if (organization.ValueKind == JsonValueKind.Object && organization.TryGetProperty("name", out var employerName)
                            && employerName.ValueKind == JsonValueKind.String) employer = employerName.GetString();
                        else if (organization.ValueKind == JsonValueKind.String) employer = organization.GetString();
                    }
                    var role = job.TryGetProperty("title", out var title) && title.ValueKind == JsonValueKind.String ? title.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(request.CompanyName) && !EmployerResearchService.CompanyMatches(request.CompanyName, employer)) continue;
                    if (!EmployerResearchService.RoleMatches(request.JobTitle, role)) continue;
                    if (!job.TryGetProperty("description", out var value) || value.ValueKind != JsonValueKind.String) continue;
                    var text = PlainText(value.GetString()!);
                    if (text.Length < 80) continue;
                    if (description is not null && description != text) return null;
                    description = text;
                }
            }
            catch (JsonException) { }
        }
        return description is null ? null : Clip(description, 8000);
    }

    private static string? LinkedInDescription(string html)
    {
        // Read only the public posting container, never recommendations or sign-in page text.
        var container = Regex.Match(html,
            """<(?<tag>div|section)\b[^>]*\bclass\s*=\s*["'][^"']*\bshow-more-less-html__markup\b[^"']*["'][^>]*>""",
            RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
        if (!container.Success) return null;
        var start = container.Index + container.Length;
        var depth = 1;
        var tag = container.Groups["tag"].Value;
        foreach (Match boundary in Regex.Matches(html[start..], $@"</?{tag}\b[^>]*>", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)))
        {
            depth += boundary.Value.StartsWith("</", StringComparison.Ordinal) ? -1
                : boundary.Value.EndsWith("/>", StringComparison.Ordinal) ? 0 : 1;
            if (depth != 0) continue;
            var text = PlainText(html.Substring(start, boundary.Index));
            return text.Length >= 80 ? text : null;
        }
        return null;
    }

    private static string? MetaDescription(string html)
    {
        var match = Regex.Match(html,
            """<meta\b(?=[^>]*\bproperty\s*=\s*["']og:description["'])(?=[^>]*\bcontent\s*=\s*["']([^"']+)["'])[^>]*>""",
            RegexOptions.IgnoreCase | RegexOptions.Singleline, TimeSpan.FromSeconds(1));
        return match.Success ? Clip(PlainText(WebUtility.HtmlDecode(match.Groups[1].Value)), 1800) : null;
    }

    private static bool IsLinkedInUrl(string? value) => Uri.TryCreate(value, UriKind.Absolute, out var url) &&
        (url.Host.Equals("linkedin.com", StringComparison.OrdinalIgnoreCase) || url.Host.EndsWith(".linkedin.com", StringComparison.OrdinalIgnoreCase)
            || url.Host.Equals("lnkd.in", StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<JsonElement> FindJobPostings(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray())
                foreach (var job in FindJobPostings(item)) yield return job;
        }
        else if (value.ValueKind == JsonValueKind.Object)
        {
            if (value.TryGetProperty("@type", out var type) &&
                (type.ValueKind == JsonValueKind.String && type.GetString() == "JobPosting"
                || type.ValueKind == JsonValueKind.Array && type.EnumerateArray().Any(item => item.ValueKind == JsonValueKind.String && item.GetString() == "JobPosting")))
                yield return value;
            if (value.TryGetProperty("@graph", out var graph))
                foreach (var job in FindJobPostings(graph)) yield return job;
        }
    }

    private static string Clip(string text, int limit) => text.Length <= limit ? text : text[..limit];
}
