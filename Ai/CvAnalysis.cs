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

        var sentences = document.Readability.Format == "PDF" ? CvEvidence.Segments(CvDraft.JoinPdfLines(resume)) : resumeLines;
        var candidates = sentences.Where(line => CvDraft.CanPolish(line.Text)).Take(24).ToArray();
        var rewrites = new List<CvRewrite>();
        string model = "local:evidence";
        if (candidates.Length > 0)
        {
            var generated = await ollama.Generate<RewriteDrafts>(CvRewriteSchema, DocumentRule + """
                You are a professional CV editor. Rewrite every supplied CV line that can be stronger, and return its ID with the new sentence.
                A strong CV line starts with a precise past-tense action verb, says what was made and with which tools, and ends with
                the purpose or result only when the line already states it. Remove first-person wording, filler and repetition, and
                turn a label such as "Library system: built with X" into one natural sentence that keeps the project's name.
                Use ONLY facts in that one line. Keep every tool, name and number, add none, and never add results, users, teamwork,
                leadership, quality words or anything the line does not say. Do not upgrade "helped" or "worked on" to ownership.
                For a project description or profile paragraph, write it tighter and more direct, and drop a leading label such as
                "Description:". Do not add "Developed" or "Built" to a description that does not say who made it.
                Never change the tense: a line about ongoing work that starts with an "-ing" verb keeps it. Returning a line with only
                punctuation or a label changed is not a rewrite; leave that line out.
                Keep the language of the line: an Arabic line is rewritten in formal Arabic, never translated. Keep words such as
                "helped", "worked on", "ساعدت" or "ساهمت" that limit the person's part. Skip a line only if it is already strong.
                Keep the wording consistent with the requested feedback tone without changing any facts.
                """, new { title = RemoveCvContacts(title), resume = CvEvidence.Numbered(candidates), tone,
                    outputLanguage = candidates.All(line => Localization.UiLanguage.HasArabicLetters(line.Text))
                        ? "Arabic. اكتب كل جملة باللغة العربية الفصحى، ولا تترجمها إلى الإنجليزية." : "the language of each line" }, token,
                outputBudget: 3200, timeoutSeconds: 120, preferredModel: ollama.EvaluationModel);
            var proposed = new List<(int Id, string Original, string Suggested)>();
            foreach (var item in (generated?.Output.Rewrites ?? []).Where(item => item is not null).DistinctBy(item => item.OriginalId))
            {
                var original = candidates.FirstOrDefault(line => line.Id == item.OriginalId)?.Text;
                if (original is not null && CvDraft.CanApply(original, item.Suggested) &&
                    !CvDraft.SameWords(original, item.Suggested))
                    proposed.Add((item.OriginalId, original, item.Suggested.Trim()));
            }
            var faithful = await Faithful(proposed.Select(item => new Claim(item.Id, item.Original, item.Suggested)).ToArray(), token);
            rewrites.AddRange(proposed.Where(item => faithful.Contains(item.Id)).Select(item => new CvRewrite(item.Original, item.Suggested)));
            if (rewrites.Count > 0) model = "ollama:" + generated!.Value.Model;
        }
        var summary = await WriteSummary(title, resume, token);
        if (summary is not null && model == "local:evidence") model = "ollama:" + ollama.EvaluationModel;
        return (new CvReview(null, requirements, rewrites.ToArray(),
            document.Readability with { Truncated = document.Readability.Truncated || truncated }, EvidenceVersion: 1,
            GeneralTips: requirements.Length == 0 ? CvTips(document) : null) { OptimizedSummary = summary }, model);
    }

    // A second reading rejects any rewrite that says more than its source. Nothing is kept if it cannot be checked.
    private async Task<HashSet<int>> Faithful(Claim[] claims, CancellationToken token)
    {
        if (claims.Length == 0) return [];
        var checkedClaims = await ollama.Generate<ClaimChecks>(CvCheckSchema, DocumentRule + """
            For each item compare rewritten with source. supported=true only if every statement in rewritten is stated in source:
            the same work, tools, scope and level of responsibility. Any added result, purpose, quality, audience, role or skill
            means supported=false. Different wording, word order, translation of a degree into "graduate", and combining or
            leaving out source lines are fine.
            """, new { items = claims }, token, outputBudget: 1000, timeoutSeconds: 60, preferredModel: ollama.EvaluationModel);
        return (checkedClaims?.Output.Checks ?? []).Where(item => item is { Supported: true }).Select(item => item.Id).ToHashSet();
    }

    private async Task<string?> WriteSummary(string title, string resume, CancellationToken token)
    {
        if (CvWordExport.HasSummary(CvDraft.Lines(resume)) || CvWordExport.FirstSection(CvDraft.Lines(resume)) < 0 || resume.Trim().Length < 150) return null;
        var source = resume.Replace("[contact details removed]", "");
        var name = CvDraft.Lines(source).Select(line => line.Trim()).FirstOrDefault(line => line.Length > 0) ?? "";
        var language = Localization.UiLanguage.HasArabicLetters(source) && !source.Split('\n').Any(CvWordExport.IsEnglishHeading)
            ? "Arabic (العربية الفصحى)" : "English";
        string? correction = null;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var generated = await ollama.Generate<SummaryDraft>(CvSummarySchema, DocumentRule + """
                Write the professional summary for this CV: two sentences, 25 to 55 words, in the style printed on a CV.
                Never use a name or a pronoun (no "I", "he", "she", "his", "her"): start with the degree or role, for example
                "Computer Science graduate who built ..." or "خريج علم حاسوب أنشأ ...".
                Name what was studied, then the tools and work that the projects or experience lines show. Where a line says
                "helped" or "ساعدت", keep that limit. Restate only, with the CV's own verbs; combine and shorten lines.
                In Arabic use verbal nouns that fit any gender, for example "بكالوريوس علم الحاسوب مع بناء ... والمساعدة في إصلاح ...".
                Use ONLY facts in the CV. No years of experience, adjectives about quality, goals, results or skills the CV does not state.
                Write in outputLanguage. targetTitle only helps you choose which facts come first; never claim it as their role.
                """, new { cv = source.Replace(name, ""), targetTitle = RemoveCvContacts(title), outputLanguage = language, correction }, token, outputBudget: 300, timeoutSeconds: 40, preferredModel: ollama.EvaluationModel);
            var summary = generated?.Output.Summary?.Trim();
            if (summary is not { Length: >= 40 and <= 500 }) return null;
            if (!Figures(summary).Except(Figures(source)).Any() && !CvDraft.NewClaims(source, summary) && !Pronoun().IsMatch(summary) &&
                (await Faithful([new(1, source, summary)], token)).Contains(1)) return summary;
            correction = "This draft used a pronoun or said more than the CV does. Write it again closer to the CV lines: " + summary;
        }
        return null;
    }

    [GeneratedRegex(@"\b(?:I|[Hh]e|[Ss]he|[Hh]is|[Hh]er|[Mm]y)\b")] private static partial Regex Pronoun();

    private static IEnumerable<string> Figures(string text) => System.Text.RegularExpressions.Regex.Matches(text, @"\d+(?:[.,]\d+)*").Select(match => match.Value);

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
    private sealed record Claim(int Id, string Source, string Rewritten);
    private sealed record ClaimChecks(ClaimCheck[] Checks);
    private sealed record ClaimCheck(int Id, bool Supported);
    private sealed record SummaryDraft(string Summary);
    private static readonly JsonElement CvRewriteSchema = JsonSerializer.Deserialize<JsonElement>("""
        {"type":"object","additionalProperties":false,"required":["rewrites"],"properties":{
          "rewrites":{"type":"array","maxItems":24,"items":{"type":"object","additionalProperties":false,
            "required":["originalId","suggested"],"properties":{"originalId":{"type":"integer"},"suggested":{"type":"string"}}}}
        }}
        """);
    private static readonly JsonElement CvCheckSchema = JsonSerializer.Deserialize<JsonElement>("""
        {"type":"object","additionalProperties":false,"required":["checks"],"properties":{
          "checks":{"type":"array","items":{"type":"object","additionalProperties":false,
            "required":["id","supported"],"properties":{"id":{"type":"integer"},"supported":{"type":"boolean"}}}}
        }}
        """);
    private static readonly JsonElement CvSummarySchema = JsonSerializer.Deserialize<JsonElement>("""
        {"type":"object","additionalProperties":false,"required":["summary"],"properties":{"summary":{"type":"string","maxLength":500}}}
        """);
}
