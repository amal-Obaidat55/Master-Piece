using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Caching.Memory;
using SpeakUp.Models;

namespace SpeakUp.Ai;

public sealed class EmployerResearchService(OpenAiClient client, IMemoryCache cache,EmployerInterviewResearch interviews)
{
    public bool Enabled => client.Enabled;
    public sealed record InputError(string Field, string English, string Arabic);
    private static readonly HashSet<string> CompanyFillers = ["the", "company", "inc", "incorporated", "corp", "corporation", "llc", "ltd", "limited", "plc", "group", "holdings", "co"];
    private static readonly HashSet<string> RoleFillers = ["the", "and", "or", "a", "an", "of", "for", "to", "senior", "junior", "lead", "principal", "associate", "manager", "specialist", "engineer", "developer", "job", "role"];

    public static bool CompanyMatches(string? expected, string? actual)
    {
        if (string.IsNullOrWhiteSpace(expected)) return true;
        var requested = Tokens(expected, CompanyFillers);
        if (requested.Count == 0) return false;
        var supplied = Tokens(actual, CompanyFillers);
        var shared = requested.Intersect(supplied).Count();
        return shared >= Math.Max(1, (int)Math.Ceiling(requested.Count * 0.67));
    }

    public static bool RoleMatches(string? expected, string? actual)
    {
        if (string.IsNullOrWhiteSpace(expected)) return true;
        var requested = Tokens(expected, RoleFillers);
        if (requested.Count == 0) return true;
        var supplied = Tokens(actual, RoleFillers);
        var shared = requested.Intersect(supplied).Count();
        return shared >= Math.Max(1, (int)Math.Ceiling(requested.Count * 0.5));
    }

    public static bool CompanyMatchesText(string? company, params string?[] texts) =>
        CompanyMatches(company, string.Join(" ", texts.Where(value => !string.IsNullOrWhiteSpace(value))));

    private static HashSet<string> Tokens(string? text, HashSet<string> fillers) =>
        Regex.Matches(text ?? "", @"[\p{L}\p{N}]{2,}").Select(match => match.Value.ToLowerInvariant())
            .Where(token => !fillers.Contains(token)).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static bool Valid(EmployerResearchRequest request) => Validate(request) is null;

    public static InputError? Validate(EmployerResearchRequest request)
    {
        request.CompanyName = request.CompanyName?.Trim();
        request.CompanyWebsite = NormalizeUrl(request.CompanyWebsite);
        request.JobPostingUrl = NormalizeUrl(request.JobPostingUrl);
        request.JobTitle = request.JobTitle?.Trim();
        if (string.IsNullOrWhiteSpace(request.CompanyName) && string.IsNullOrWhiteSpace(request.JobPostingUrl))
            return new("companyName", "Enter a company name or a LinkedIn posting link (linkedin.com or lnkd.in).", "أدخل اسم الشركة أو رابط إعلان لينكدإن (linkedin.com أو lnkd.in).");
        if (!string.IsNullOrWhiteSpace(request.CompanyWebsite) && !EmployerResearch.PublicUrl(request.CompanyWebsite))
            return new("companyWebsite", "Enter a public company website, for example https://company.com, or leave it empty.", "أدخل موقع الشركة العام مثل https://company.com أو اترك الحقل فارغًا.");
        if (!string.IsNullOrWhiteSpace(request.JobPostingUrl))
        {
            if (!EmployerResearch.PublicUrl(request.JobPostingUrl) || !Uri.TryCreate(request.JobPostingUrl, UriKind.Absolute, out var url) ||
                !(url.Host.Equals("linkedin.com", StringComparison.OrdinalIgnoreCase) || url.Host.EndsWith(".linkedin.com", StringComparison.OrdinalIgnoreCase) ||
                  url.Host.Equals("lnkd.in", StringComparison.OrdinalIgnoreCase)) || url.AbsolutePath == "/")
                return new("jobPostingUrl", "Enter the job/post link from linkedin.com or its lnkd.in short link.", "أدخل رابط الإعلان أو البوست من linkedin.com أو رابطه المختصر lnkd.in.");
        }
        return null;
    }

    private static string? NormalizeUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        value = value.Trim();
        var markdown = Regex.Match(value, @"^\[[^\r\n]*\]\((https://[^\s)]+)\)$", RegexOptions.IgnoreCase);
        if (markdown.Success) value = markdown.Groups[1].Value;
        if (value.StartsWith('<') && value.EndsWith('>')) value = value[1..^1].Trim();
        if (!value.Contains("://", StringComparison.Ordinal) && !value.Contains(':') && !value.Any(char.IsWhiteSpace))
            value = "https://" + value;
        return value;
    }

    public async Task<EmployerResearch?> Research(int user, EmployerResearchRequest request, CancellationToken token)
    {
        if (!Valid(request)) return null;
        var key = (typeof(EmployerResearchService), EmployerInterviewResearch.Version,user, JsonSerializer.Serialize(request));
        if (cache.TryGetValue<EmployerResearch>(key, out var saved)) return saved;
        var result = await client.ResearchEmployer(request, Schema, token);
        if (result is not null) result=await interviews.Enrich(request,result,token);
        if (result is not null) cache.Set(key, result, TimeSpan.FromMinutes(30));
        return result;
    }

    internal static readonly JsonElement Schema = JsonSerializer.Deserialize<JsonElement>("""
        {"type":"object","additionalProperties":false,"required":["companyName","overview","postingAccessible","jobDescription","keywords","preparationTips","questions","sources","limitations"],"properties":{
          "companyName":{"type":"string"},"overview":{"type":"string"},"postingAccessible":{"type":"boolean"},"jobDescription":{"type":"string"},
          "keywords":{"type":"array","items":{"type":"string"}},"preparationTips":{"type":"array","items":{"type":"string"}},
          "questions":{"type":"array","items":{"type":"object","additionalProperties":false,"required":["question","rationale"],"properties":{"question":{"type":"string"},"rationale":{"type":"string"}}}},
          "sources":{"type":"array","items":{"type":"object","additionalProperties":false,"required":["title","url"],"properties":{"title":{"type":"string"},"url":{"type":"string"}}}},
          "limitations":{"type":"string"}
        }}
        """);
}
