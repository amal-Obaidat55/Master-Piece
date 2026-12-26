using System.Text.RegularExpressions;
using SpeakUp.Models;

namespace SpeakUp.Ai;

internal static partial class CvEvidence
{
    internal sealed record Source(int Id, string Text, string? Priority = null, bool Heading = false);
    internal sealed record SkillEvidence(string Coverage, string[] Lines, string[] Missing);

    private static readonly string[][] TechnicalNames =
    [
        ["HTML", "HTML5"], ["CSS", "CSS3"], ["JavaScript", "ECMAScript"], ["TypeScript"],
        ["Angular"], ["React", "React.js", "ReactJS"], ["Vue", "Vue.js", "VueJS"],
        ["ASP.NET Core", "ASP .NET Core"], ["C#", "C Sharp"], ["Python"], ["Java"],
        ["SQL", "SQL Server"], ["Entity Framework Core", "EF Core"], ["PostgreSQL", "Postgres"],
        ["RESTful API", "RESTful APIs", "REST API", "REST APIs"],
        ["Git"], ["GitHub"], ["Agile"], ["Scrum"], ["Kubernetes", "K8s"], ["Docker"],
        ["Object-Oriented Programming", "OOP"], ["Software Development Life Cycle", "SDLC"]
    ];

    public static string? NamedTechnology(string line) => TechnicalNames.SelectMany(aliases => aliases)
        .Where(name => EmployerText.MentionsSkill(line, name)).OrderByDescending(name => name.Length).FirstOrDefault();

    public static IEnumerable<string> NamedTechnologies(string line) => TechnicalNames
        .Select(aliases => aliases.Where(name => EmployerText.MentionsSkill(line, name)).MaxBy(name => name.Length))
        .OfType<string>();

    internal static string[] ApplicationSkills(string? resume, IEnumerable<string> catalog)
    {
        if (string.IsNullOrWhiteSpace(resume)) return [];
        var evidence = string.Join("\n", resume.Split('\n').Where(line =>
            !Denial().IsMatch(line) && !LearningOnly().IsMatch(line)));
        return NamedTechnologies(evidence).Concat(catalog.Where(skill =>
                !string.IsNullOrWhiteSpace(skill) && EmployerText.MentionsSkill(evidence, skill)))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal static string CanonicalSkill(string skill) =>
        TechnicalNames.FirstOrDefault(group => group.Contains(skill, StringComparer.OrdinalIgnoreCase))?[0] ?? skill;

    public static Source[] Segments(string text, bool posting = false)
    {
        var parts = posting ? PostingBreaks().Split(text) : text.Split('\n');
        var lines = parts.SelectMany(SplitLongLine).ToArray();
        if (!posting) return lines.Select((line, index) => new Source(index + 1, line)).ToArray();

        var entries = new List<Source>(lines.Length);
        string? section = null;
        foreach (var line in lines)
        {
            var key = line.Trim(' ', '#', '*', ':').ToLowerInvariant();
            var category = key switch
            {
                "requirements" or "qualifications" or "required qualifications" or "required skills" or "minimum qualifications" or
                "required skills and qualifications" or "المتطلبات" or "المتطلبات الإلزامية" => "required",
                "responsibilities" or "key responsibilities" or "job responsibilities" or "what you'll do" or "المسؤوليات" or "المهام" => "responsibility",
                "preferred" or "preferred qualifications" or "nice to have" or "good to have" or "bonus" or "bonus points" or "preferred skills" or "soft skills" or
                "يفضل" or "يُفضل" or "يُفضّل" or "يفضّل" or "المفضلة" or "مهارات إضافية" or "المؤهلات المفضلة" or "المهارات الشخصية" => "preferred",
                "job overview" or "about us" or "benefits" or "what we offer" or "how to apply" or "المزايا" => "ignore",
                _ => null
            };
            var metadata = PostingMetadata().IsMatch(line);
            var heading = category is not null || line.StartsWith('#');
            if (heading && !metadata) section = category;
            var priority = InlinePriority(line) ?? section;
            entries.Add(new(entries.Count + 1, line, heading || metadata ? null : priority, heading || metadata || priority == "ignore"));
        }
        return entries.ToArray();
    }

    private static string? InlinePriority(string line)
    {
        var match = InlineHeading().Match(line);
        if (!match.Success) return null;
        if (match.Groups["required"].Success) return "required";
        return match.Groups["preferred"].Success ? "preferred" : "responsibility";
    }

    public static string Numbered(IEnumerable<Source> source) => string.Join('\n', source.Select(line => $"{line.Id} | {line.Text}"));
    public static string CriterionKey(string text) => InlineHeading().Replace(text, "").Trim(' ', '-', '•', '.', ':', '،', '؛');

    public static string? PriorityFor(Source line) => line.Priority ??
        (CompactRequirement().IsMatch(line.Text) && Words().Count(line.Text) <= 45 ? "required" :
            Duty().IsMatch(line.Text) ? "responsibility" :
            line.Text.StartsWith("- ") || line.Text.StartsWith("• ") ? "responsibility" : null);

    public static bool LeadershipNeedsEvidence(string requirement, IReadOnlyCollection<string> evidence) =>
        TeamLeadership().IsMatch(requirement) && !evidence.Any(line => TeamLeadership().IsMatch(line));

    public static SkillEvidence? FindSkills(string requirement, Source[] resume, string[] listedNames)
    {
        var names = TechnicalNames.Concat(listedNames.Select(name => new[] { name }))
            .Where(aliases => aliases.Any(alias => EmployerText.MentionsSkill(requirement, alias))).ToArray();
        if (names.Length == 0) return null;

        var evidence = names.Select(aliases => resume
            .Where(line => !Denial().IsMatch(line.Text) && aliases.Any(alias => EmployerText.MentionsSkill(line.Text, alias)))
            .OrderByDescending(line => DirectPractice(line.Text))
            .ThenByDescending(line => TechnologyList().IsMatch(line.Text))
            .FirstOrDefault()).ToArray();
        var confirmed = evidence.OfType<Source>().ToArray();
        var missing = names.Where((_, index) => evidence[index] is null).Select(aliases => aliases[0]).ToArray();
        if (confirmed.Length == 0) return new("missing", [], missing);

        var phases = confirmed.Select(line => DirectPractice(line.Text) ||
            Familiarity().IsMatch(requirement) && TechnologyList().IsMatch(line.Text)).ToArray();
        var coverage = missing.Length == 0 && phases.All(value => value) &&
            !Scope().IsMatch(requirement) && ResponsibilityEvidence(requirement, confirmed)
            ? "demonstrated"
            : phases.Any(value => value) || confirmed.Any(line => TechnologyList().IsMatch(line.Text)) ? "partial" : "listed";
        return new(coverage, confirmed.Distinct().OrderByDescending(line => DirectPractice(line.Text))
            .Take(4).Select(line => line.Text).ToArray(), missing);
    }

    private static readonly string[][] Concepts =
    [
        ["bachelor", "degree", "بكالوريوس"], ["internship", "training", "تدريب"],
        ["project", "projects", "مشروع", "مشاريع"], ["teamwork", "collaboration", "collaborate", "collaborated", "تعاون", "العمل الجماعي"],
        ["communication", "communicated", "التواصل"], ["time management", "managed deadlines", "إدارة الوقت"],
        ["adaptability", "adapted", "التكيف"], ["problem-solving", "solved", "troubleshooting", "resolved", "حل المشكلات"],
        ["willingness to learn", "self-learning", "self-directed learning", "التعلم الذاتي"],
        ["web applications", "web interfaces", "web app"], ["built", "build", "building", "developed", "develop", "developing"],
        ["maintain", "maintained", "maintaining"], ["testing", "tested", "tests"], ["documentation", "documented"]
    ];
    private static readonly HashSet<string> StopWords = ("and the for with has have must will from role required should skills experience " +
        "ability knowledge understanding familiarity strong excellent years year to in of a an using use be that على من في إلى مع عن خبرة معرفة مهارة").Split(' ')
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static (string Coverage, string? Evidence) FindGeneralEvidence(string requirement, Source[] resume)
    {
        if (InternshipOrTraining().IsMatch(requirement) && resume.FirstOrDefault(line =>
                !Denial().IsMatch(line.Text) && TrainingExample().IsMatch(line.Text)) is { } training)
            return ("demonstrated", training.Text);

        var terms = Words().Matches(requirement).Select(word => Stem(word.Value)).Where(word => word.Length >= 3 && !StopWords.Contains(word))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var concepts = Concepts.Where(group => group.Any(term => EmployerText.MentionsSkill(requirement, term))).ToArray();
        var candidates = resume.Where(line => !Denial().IsMatch(line.Text)).Select(line =>
            {
                var words = Words().Matches(line.Text).Select(word => Stem(word.Value)).ToHashSet(StringComparer.OrdinalIgnoreCase);
                return (line.Text, Hits: terms.Count(words.Contains),
                    Concepts: concepts.Count(group => group.Any(term => EmployerText.MentionsSkill(line.Text, term))));
            })
            .Where(item => item.Concepts > 0 || item.Hits >= Math.Max(1, (terms.Length + 1) / 2))
            .Where(item => !LeadershipNeedsEvidence(requirement, [item.Text]))
            .OrderByDescending(item => item.Hits).ThenByDescending(item => item.Concepts)
            .ThenByDescending(item => DirectPractice(item.Text)).ToArray();
        if (candidates.Length == 0) return ("missing", null);
        var best = Teamwork().IsMatch(requirement) && candidates.FirstOrDefault(item => CollaborationExample().IsMatch(item.Text)) is { Text: not null } collaboration
            ? collaboration : candidates[0];
        var direct = !Scope().IsMatch(requirement) && (best.Hits == terms.Length && DirectPractice(best.Text)
            || Credential().IsMatch(requirement) && Credential().IsMatch(best.Text) && best.Hits >= 2
            || Teamwork().IsMatch(requirement) && CollaborationExample().IsMatch(best.Text));
        return (direct ? "demonstrated" : DirectPractice(best.Text) && (best.Hits >= 2 || best.Concepts >= 2) ? "partial" : "listed", best.Text);
    }

    public static string[] ExtraSkillNames(IEnumerable<(string Text, string[] Names)> lists)
    {
        var existing = TechnicalNames.SelectMany(aliases => aliases).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return lists.SelectMany(line => line.Names)
            .Where(name => name.Length is >= 2 and <= 60 && !existing.Contains(name))
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(80).ToArray();
    }

    private static bool DirectPractice(string line) => PracticeAction().IsMatch(line) && !LearningOnly().IsMatch(line);

    private static bool ResponsibilityEvidence(string requirement, Source[] evidence)
    {
        if (Familiarity().IsMatch(requirement)) return true;
        foreach (var (criterion, example) in ResponsibilityActions)
        {
            if (criterion.IsMatch(requirement) && !evidence.Any(line => example.IsMatch(line.Text))) return false;
        }
        return !LeadershipNeedsEvidence(requirement, evidence.Select(line => line.Text).ToArray());
    }

    private static readonly (Regex Criterion, Regex Example)[] ResponsibilityActions =
    [
        (new(@"\bdeploy(?:ment|ing)?\b", RegexOptions.IgnoreCase), new(@"\b(?:deployed|deploying|rolled out|released)\b", RegexOptions.IgnoreCase)),
        (new(@"\b(?:troubleshoot|diagnose|debug)\b", RegexOptions.IgnoreCase), new(@"\b(?:troubleshot|diagnosed|debugged|resolved|fixed)\b", RegexOptions.IgnoreCase)),
        (new(@"\b(?:automate|automation)\b", RegexOptions.IgnoreCase), new(@"\b(?:automated|automating|automation)\b", RegexOptions.IgnoreCase))
    ];

    private static string Stem(string word) => word.ToLowerInvariant() switch
    {
        "developed" or "developing" or "development" or "built" or "building" or "build" => "develop",
        "maintained" or "maintaining" => "maintain",
        "collaborated" or "collaboration" or "collaborating" => "collaborate",
        "deployed" or "deploying" or "deployment" => "deploy",
        "integrated" or "integrating" or "integration" => "integrate",
        "applications" => "application", "interfaces" => "interface", "apis" => "api",
        "developers" => "developer", "workloads" => "workload", "dashboards" => "dashboard",
        "tested" or "testing" or "tests" => "test", "documented" or "documentation" => "document",
        _ => word
    };

    private static IEnumerable<string> SplitLongLine(string value)
    {
        var line = Whitespace().Replace(value.Trim(), " ");
        while (line.Length > 420)
        {
            var split = line.LastIndexOf(' ', 420);
            if (split < 1) split = 420;
            yield return line[..split];
            line = line[split..].TrimStart();
        }
        if (line.Length > 0) yield return line;
    }

    [GeneratedRegex(@"\r?\n|(?<=[.!?؟])\s+(?=\p{L})")]
    private static partial Regex PostingBreaks();
    [GeneratedRegex(@"^[\s#*•-]*(?:job title|experience level|employment type|job type|work model|location|salary|reports to|المسمى الوظيفي|مكان العمل|نوع الوظيفة)\s*\**\s*:", RegexOptions.IgnoreCase)]
    private static partial Regex PostingMetadata();
    [GeneratedRegex(@"^[\s*\-#]*(?:(?<required>required(?: qualifications| skills)?|minimum qualifications|must[- ]haves?|متطلبات إلزامية|المتطلبات الإلزامية|يشترط)\s*:|(?<responsibility>(?:key )?responsibilit(?:y|ies)|المسؤوليات|المهام)\s*(?::|include\b)|(?<preferred>preferred(?: qualifications)?|nice[- ]to[- ]have|المؤهلات المفضلة|يفض[ّ]?ل)(?=\s|:))", RegexOptions.IgnoreCase)]
    private static partial Regex InlineHeading();
    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Words();
    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
    [GeneratedRegex(@"\b(?:required|must|experience|knowledge|familiarity|certified|proficiency|degree)\b|مطلوب|خبرة|مهارة|إلزام|شهادة", RegexOptions.IgnoreCase)]
    private static partial Regex CompactRequirement();
    [GeneratedRegex(@"\b(?:knowledge|familiarity|understanding|proficiency)\b|معرفة|إلمام|فهم", RegexOptions.IgnoreCase)]
    private static partial Regex Familiarity();
    [GeneratedRegex(@"^\s*[-•*]?\s*(?:build|develop|design|implement|manage|collaborate|maintain|deploy|integrate|support|lead|use|[\u0621-\u064A]+ (?:تطبيقات|البرمجيات|الفريق))\b", RegexOptions.IgnoreCase)]
    private static partial Regex Duty();
    [GeneratedRegex(@"\b(?:production|enterprise|at least|year[s]? of|team of|end-to-end)\b|سنوات|بيئة الإنتاج|على الأقل", RegexOptions.IgnoreCase)]
    private static partial Regex Scope();
    [GeneratedRegex(@"\b(?:bachelor|bachelor's|master's|degree|certified|certification)\b|بكالوريوس|ماجستير|شهادة", RegexOptions.IgnoreCase)]
    private static partial Regex Credential();
    [GeneratedRegex(@"\b(?:built|building|developed|developing|implemented|implementing|created|creating|designed|designing|used|applied|deployed|deploying|integrated|configured|optimized|optimised|collaborated|collaborating|managed|maintained|utilized|completed|tested|troubleshot|resolved|fixed|migrated|hands-on|worked with|practi[cs](?:ed|ing)|scrum master)\b|طوّ?رت|صمّ?مت|نفّ?ذت|استخدمت|حسّ?نت|أنشأت", RegexOptions.IgnoreCase)]
    private static partial Regex PracticeAction();
    [GeneratedRegex(@"\b(?:no experience|not familiar|never used|haven't used|have not used|did not use|didn't use)\b|لم أستخدم|لا أمتلك خبرة", RegexOptions.IgnoreCase)]
    private static partial Regex Denial();
    [GeneratedRegex(@"\b(?:currently learning|learning the basics|planning to learn|interested in learning|hoping to learn)\b|أتعلم حاليًا|أخطط لتعلم", RegexOptions.IgnoreCase)]
    private static partial Regex LearningOnly();
    [GeneratedRegex(@"^(?:technologies(?: used)?|tech stack|technology stack|التقنيات المستخدمة)\s*:", RegexOptions.IgnoreCase)]
    private static partial Regex TechnologyList();
    [GeneratedRegex(@"\b(?:manag(?:e|ed|ing)|lead(?:ing)?|led|supervis(?:e|ed|ing))\b.{0,50}\b(?:team|people|developers|engineers|staff)\b|(?:إدارة|قدت|قيادة|أدرت|أشرفت على).{0,40}(?:فريق|مطوّ?رين|مهندسين)", RegexOptions.IgnoreCase)]
    private static partial Regex TeamLeadership();
    [GeneratedRegex(@"^(?:teamwork(?: and collaboration)?|team collaboration|العمل الجماعي|التعاون)$", RegexOptions.IgnoreCase)]
    private static partial Regex Teamwork();
    [GeneratedRegex(@"\b(?:collaborated|coordinated|worked\s+(?:closely\s+)?with)\b.{0,60}\b(?:team|developers|colleagues|stakeholders)\b|تعاونت.{0,40}(?:الفريق|فريق|الزملاء)", RegexOptions.IgnoreCase)]
    private static partial Regex CollaborationExample();
    [GeneratedRegex(@"\binternship\s+or\s+(?:(?:software|web|application|mobile) development\s+)?training\b", RegexOptions.IgnoreCase)]
    private static partial Regex InternshipOrTraining();
    [GeneratedRegex(@"\b(?:software|web|mobile|application|full[- ]stack|backend|frontend)\b.{0,42}\b(?:development|developer|engineering)\s+(?:trainee|intern)\b|\bcompleted\b.{0,20}\btraining\b.{0,45}\b(?:software|web|mobile|application|programming|android|iOS)\b", RegexOptions.IgnoreCase)]
    private static partial Regex TrainingExample();
}
