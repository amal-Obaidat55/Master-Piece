using System.Text.Json;
using System.Text.RegularExpressions;
using SpeakUp.Models;

namespace SpeakUp.Ai;

public sealed partial class PracticeAi
{
    public async Task<(CvReview Review, string Model)> AnalyzeCv(string title, string description, CvDocument document, CancellationToken token,
        string tone = "Supportive and specific")
    {
        const int resumeCharacterLimit = 18_000;
        var truncated = document.Text.Length > resumeCharacterLimit;
        var resume = RemoveCvContacts(truncated ? document.Text[..resumeCharacterLimit] : document.Text);
        var resumeLines = CvEvidence.Segments(resume);
        var requirements = MatchRequirements(description, resume);

        var candidates = resumeLines.Where(line => CvDraft.CanPolish(line.Text)).Take(10).ToArray();
        var rewrites = new List<CvRewrite>();
        string model = "local:evidence";
        if (candidates.Length > 0)
        {
            var generated = await ollama.Generate<RewriteDrafts>(CvRewriteSchema, DocumentRule + """
                Polish up to three CV lines for the job title. Return each original line ID and the revised sentence.
                Make each bullet action-first and easier to read. Keep the original language, technical terms, names, dates,
                quantities, negation and meaning. Keep the order of the facts. Fix punctuation, remove first-person framing,
                and simplify wordy phrasing such as "in order to" or "utilized".
                Never add an accomplishment or upgrade involvement to ownership. Skip lines already clear.
                Keep the wording consistent with the requested feedback tone without changing any facts.
                """, new { title = RemoveCvContacts(title), resume = CvEvidence.Numbered(candidates), tone }, token);
            if (generated is { } result)
            {
                foreach (var item in (result.Output.Rewrites ?? []).Take(3))
                {
                    if (item is null) continue;
                    var original = candidates.FirstOrDefault(line => line.Id == item.OriginalId)?.Text;
                    if (original is not null && CvDraft.CanApply(original, item.Suggested) &&
                        CvDraft.Normalize(CvDraft.WithoutBullet(original)) != CvDraft.Normalize(CvDraft.WithoutBullet(item.Suggested)))
                        rewrites.Add(new(original, item.Suggested.Trim()));
                }
                if (rewrites.Count > 0) model = "ollama:" + result.Model;
            }
        }
        return (new CvReview(null, requirements, rewrites.ToArray(),
            document.Readability with { Truncated = document.Readability.Truncated || truncated }, EvidenceVersion: 1,
            GeneralTips: requirements.Length == 0 ? CvTips(document) : null), model);
    }

    private static string[] CvTips(CvDocument document)
    {
        var tips = new List<string>();
        if (!document.Readability.Sections.Any(section => section is "Experience" or "Projects" or "Training"))
            tips.Add("Use an Experience, Projects, or Training heading so readers can find examples of your work.");
        if (CvDraft.Lines(document.Text).Count(CvDraft.CanPolish) < 2)
            tips.Add("Add a couple of bullets that name a project, your own contribution, and the outcome.");
        else tips.Add("Review your existing bullets and add a measurable result wherever you can verify it.");
        if (document.Readability.HasTables || document.Readability.HasTextBoxes || document.Readability.HasColumns)
            tips.Add("Put important content in plain paragraphs so it can be extracted in order.");
        return tips.ToArray();
    }

    private static CvRequirement[] MatchRequirements(string description, string resume)
    {
        var resumeLines = CvEvidence.Segments(resume);
        var otherSkills = CvEvidence.ExtraSkillNames(CvText.SkillLists(resume));
        return CvEvidence.Segments(RemoveCvContacts(description), posting: true).Where(line => !line.Heading)
            .Select(line => (Line: line, Priority: CvEvidence.PriorityFor(line)))
            .Where(item => item.Priority is not null && !string.IsNullOrWhiteSpace(CvEvidence.CriterionKey(item.Line.Text)))
            .OrderByDescending(item => CvRequirement.PriorityWeight(item.Priority!))
            .DistinctBy(item => CvEvidence.CriterionKey(item.Line.Text), StringComparer.OrdinalIgnoreCase)
            .Take(24)
            .Select(item => EvaluateRequirement(item.Line.Text, item.Priority!, resumeLines, otherSkills))
            .OrderByDescending(item => item.Weight).ThenBy(item => item.Points).ToArray();
    }

    public static CvRequirement[] RecheckOptimizedText(string description, string resume)
    {
        if (string.IsNullOrWhiteSpace(description) || string.IsNullOrWhiteSpace(resume)) return [];
        return MatchRequirements(description, RemoveCvContacts(Limit(resume, 18000)));
    }

    public static JobFit? MatchJob(Job job, string resume, IReadOnlyList<PracticeRow> sessions)
    {
        if (!job.IsOpen || string.IsNullOrWhiteSpace(resume)) return null;
        var posting = string.IsNullOrWhiteSpace(job.Requirements) ? job.Description : "Requirements\n" + job.Requirements;
        var items = MatchRequirements(posting, RemoveCvContacts(Limit(resume, 18000)));
        if (items.Length == 0) return null;
        var cvScore = items.Sum(item => item.Earned) / (decimal)items.Sum(item => item.Weight);
        var jobTerms = RoleTerms(job.Title);
        var practice = sessions.Where(item => item.Status == "completed" && item.Score.HasValue)
            .FirstOrDefault(item => SameRole(jobTerms, RoleTerms(item.Title)))?.Score;
        var match = Math.Round(practice.HasValue ? cvScore * .85m + practice.Value * .15m : cvScore, 1);
        return new(match, Math.Round(cvScore, 1), practice, items.Count(item => item.Coverage == "demonstrated"), items.Length);
    }

    private static string[] RoleTerms(string title) => CvText.Terms(title)
        .Where(term => term.ToLowerInvariant() is not ("junior" or "senior" or "mid" or "associate" or "lead" or "entry" or "interview" or "practice"))
        .ToArray();

    private static bool SameRole(string[] job, string[] session) => job.Length > 0 && session.Length > 0 &&
        job.Intersect(session, StringComparer.OrdinalIgnoreCase).Count() >= Math.Max(1, Math.Max(job.Length, session.Length) * 2 / 3 + 1)
        || job.Length == 1 && session.Length == 1 && job[0].Equals(session[0], StringComparison.OrdinalIgnoreCase);

    private static CvRequirement EvaluateRequirement(string posting, string priority, CvEvidence.Source[] resume, string[] otherSkills)
    {
        var name = CvEvidence.CriterionKey(posting);
        var known = CvEvidence.FindSkills(posting, resume, otherSkills);
        var (coverage, evidence) = known is null
            ? CvEvidence.FindGeneralEvidence(name, resume)
            : (known.Coverage, known.Lines.Length > 0 ? string.Join(" · ", known.Lines) : null);
        var missing = known?.Missing ?? [];
        var assessment = coverage switch
        {
            "demonstrated" => "The CV contains a direct example or qualification for this requirement.",
            "partial" when missing.Length > 0 => "The CV supports part of this requirement. No direct evidence was found for " + string.Join(", ", missing) + ".",
            "partial" => "The CV contains related evidence. The full task or scope is unclear.",
            "listed" => "The CV mentions something relevant. A concrete example would show how it was used.",
            _ => "No supporting passage was found in the extracted CV."
        };
        var next = coverage switch
        {
            "demonstrated" => null,
            "partial" when missing.Length > 0 => "If you have used " + string.Join(", ", missing) + ", add the project and what you did.",
            "partial" or "listed" => "Add an example with the project, your contribution, and the outcome where you can verify it.",
            _ => "Add an example only if it reflects experience or training you can verify."
        };
        return new(name, priority, posting, coverage, evidence, assessment, next);
    }

    private static string RemoveCvContacts(string document) =>
        CvContacts().Replace(document, "[contact details removed]");

    [GeneratedRegex(@"(?i)\b[\w.+-]+@[\w.-]+\.[a-z]{2,}\b|(?<!\w)(?:\+\d{1,3}(?:[ ().-]*\d){7,12}|\(\d{2,4}\)(?:[ .-]*\d){6,10}|\d{3}[ .-]\d{3}[ .-]\d{4}|0\d{8,11})(?!\w)")]
    private static partial Regex CvContacts();

    private sealed record RewriteDrafts(RewriteDraft[] Rewrites);
    private sealed record RewriteDraft(int OriginalId, string Suggested);
    private static readonly JsonElement CvRewriteSchema = JsonSerializer.Deserialize<JsonElement>("""
        {"type":"object","additionalProperties":false,"required":["rewrites"],"properties":{
          "rewrites":{"type":"array","maxItems":3,"items":{"type":"object","additionalProperties":false,
            "required":["originalId","suggested"],"properties":{"originalId":{"type":"integer"},"suggested":{"type":"string"}}}}
        }}
        """);
}
