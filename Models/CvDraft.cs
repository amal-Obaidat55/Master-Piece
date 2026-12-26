using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace SpeakUp.Models;

public sealed partial record CvDraft(string Text, IReadOnlyList<CvRewrite> Changes, string? Summary = null)
{
    public const int ExportTextLimit = 100_000;

    public static CvDraft Create(string source, IEnumerable<CvRewrite> suggestions, bool fromPdf = false, string? summary = null)
    {
        var applied = new List<CvRewrite>();
        var lines = fromPdf ? PdfParagraphs(source, applied) : Lines(source);
        var repeated = lines.Select(Normalize).GroupBy(line => line, StringComparer.Ordinal)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        var verified = suggestions.Where(item => CanApply(item.Original, item.Suggested))
            .DistinctBy(item => Normalize(item.Original)).ToDictionary(item => Normalize(item.Original), item => item.Suggested.Trim());
        for (var index = 0; index < lines.Length; index++)
        {
            var original = lines[index];
            var key = Normalize(original);
            if (!CanPolish(key)) continue;
            var candidate = !repeated.Contains(key) && verified.TryGetValue(key, out var suggestion)
                ? Polish(WithBullet(key, suggestion)) : Polish(key);
            if (!CanApply(original, candidate) || original.Trim() == candidate) continue;
            lines[index] = candidate;
            applied.Add(new(original, candidate));
        }
        // A summary is only added to a CV that has none, directly above its first section.
        var text = lines.ToList();
        var at = CvWordExport.FirstSection(lines);
        var added = string.IsNullOrWhiteSpace(summary) || at < 0 || CvWordExport.HasSummary(lines) ? null : summary.Trim();
        if (added is not null)
        {
            var heading = lines.Any(Localization.UiLanguage.HasArabicLetters) && !lines.Any(line => CvWordExport.IsEnglishHeading(line))
                ? "الملخص المهني" : "Professional Summary";
            text.InsertRange(at, [heading, added, ""]);
        }
        return new(string.Join('\n', text), applied, added);
    }

    private static string[] PdfParagraphs(string source, ICollection<CvRewrite> changes)
    {
        var lines = Lines(source);
        var pageStarts = Enumerable.Range(0, lines.Length).Where(index => index == 0 ||
            string.IsNullOrWhiteSpace(lines[index - 1])).Where(index => PageNumber().IsMatch(lines[index].Trim())).ToArray();
        var pageNumbers = pageStarts.Length >= 2 && pageStarts[0] == 0 && pageStarts.Select((index, number) =>
            int.Parse(lines[index].Trim()) == number + 1).All(matches => matches) ? pageStarts.ToHashSet() : [];
        var paragraphs = new List<string>(lines.Length);
        for (var index = 0; index < lines.Length; index++)
        {
            var first = index;
            if (pageNumbers.Contains(index))
            {
                changes.Add(new(lines[index], ""));
                continue;
            }
            while (index + 1 < lines.Length && !pageNumbers.Contains(index + 1) &&
                   IsWrappedPdfLine(lines[index].TrimEnd(), lines[index + 1].Trim())) index++;
            var paragraph = first == index ? lines[index] : string.Join(' ', lines[first..(index + 1)].Select(line => line.Trim()));
            if (first != index) changes.Add(new(string.Join('\n', lines[first..(index + 1)]), paragraph));
            paragraphs.Add(paragraph);
        }
        return paragraphs.ToArray();
    }

    private static bool IsWrappedPdfLine(string previous, string next) =>
        previous.Length >= 90 && (char.IsLetterOrDigit(previous[^1]) || previous.EndsWith(',')) &&
        next.Length > 0 && char.IsLetter(next[0]) &&
        !IsBullet(next) && !CvText.IsHeading(next) && !BlockBoundary().IsMatch(next) &&
        (previous.EndsWith(',') || PendingWord().IsMatch(previous) || char.IsLower(next[0]) || next.Contains(',') || next.EndsWith('.'));

    // PDF text arrives cut at the page edge. The analysis must see the same whole sentences as the draft.
    public static string JoinPdfLines(string source) => string.Join('\n', PdfParagraphs(source, []));

    public static bool CanPolish(string line)
    {
        var text = WithoutBullet(line);
        // A sentence of its own, such as a project description, can be improved as well as a bullet.
        var sentence = text.EndsWith('.') && Tokens().Count(text) >= 8;
        // Several items on one line ("• Teamwork • Leadership") are a list, not a sentence to rewrite.
        return text.Length is >= 24 and <= 600 && !text.Contains('•') && (IsBullet(line) || ActionLine().IsMatch(text) || sentence) &&
            !SensitiveOrConditional().IsMatch(text);
    }

    public static bool CanApply(string original, string? suggested)
    {
        if (!CanPolish(original) || string.IsNullOrWhiteSpace(suggested) || suggested.Length > 700 ||
            suggested.Contains('\n') || suggested.Contains('\r') || SensitiveOrConditional().IsMatch(suggested))
            return false;
        return KeepsFacts(WithoutBullet(original), WithoutBullet(suggested));
    }

    // A rewrite may change the wording but never the facts: every number and tool stays, none appears, and it
    // claims no more responsibility or success than the original line did.
    public static bool KeepsFacts(string original, string suggested)
    {
        static string[] Numbers(string text) => Figures().Matches(text).Select(match => match.Value).Order().ToArray();
        static int Words(string text) => Tokens().Matches(text).Count;
        if (!Numbers(original).SequenceEqual(Numbers(suggested))) return false;
        // Ongoing work ("Building ...") is not turned into finished work ("Built ...").
        if (Ongoing().IsMatch(original) && !Ongoing().IsMatch(suggested)) return false;
        // The line stays in its language, and help with a task never turns into doing all of it.
        if (Localization.UiLanguage.HasArabicLetters(original) != Localization.UiLanguage.HasArabicLetters(suggested)) return false;
        if (SharedWork().IsMatch(original) && !SharedWork().IsMatch(suggested)) return false;
        if (NewClaims(original, suggested) || NewClaims(suggested, original, namesOnly: true)) return false;
        return Words(suggested) <= Words(original) * 1.5 + 3 && Words(suggested) >= Words(original) * 0.6;
    }

    // True when text names a tool, product or achievement that source does not.
    public static bool NewClaims(string source, string text, bool namesOnly = false)
    {
        var known = Tokens().Matches(source).Select(match => match.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var technologies = Ai.CvEvidence.NamedTechnologies(source).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (Ai.CvEvidence.NamedTechnologies(text).Any(name => !technologies.Contains(name))) return true;
        foreach (Match match in Names().Matches(text))
        {
            // The first word of a sentence is capitalised whatever it is.
            var before = text[..match.Index].TrimEnd();
            var opensSentence = before.Length == 0 || before[^1] is '.' or '!' or '?' or '\n';
            var technical = match.Value.Skip(1).Any(letter => char.IsUpper(letter) || char.IsDigit(letter) || letter is '+' or '#' or '.');
            if (match.Value.Length > 1 && (technical || !opensSentence) && char.IsUpper(match.Value[0]) && !known.Contains(match.Value)) return true;
        }
        return !namesOnly && Inflation().Matches(text).Any(claim => !source.Contains(claim.Value, StringComparison.OrdinalIgnoreCase));
    }

    // True when the only difference is punctuation, spacing, capitals or a dropped "Description:" label.
    public static bool SameWords(string original, string suggested)
    {
        static string Words(string value) => string.Concat(Label().Replace(WithoutBullet(value), "").Where(char.IsLetterOrDigit)).ToLowerInvariant();
        return Words(original) == Words(suggested);
    }

    public static string[] Lines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
    public static string Normalize(string text) => Spaces().Replace(text.Trim(), " ");
    public static string CleanXml(string text) => string.Concat(text.EnumerateRunes()
        .Where(rune => rune.Value > char.MaxValue || XmlConvert.IsXmlChar((char)rune.Value))
        .Select(rune => rune.ToString()));
    public static bool IsBullet(string text) => Bullet().IsMatch(text);
    public static string WithoutBullet(string text) => Bullet().Replace(text.Trim(), "");

    private static string WithBullet(string original, string suggestion)
    {
        var prefix = Bullet().Match(original).Value;
        return prefix + WithoutBullet(suggestion);
    }

    private static string Polish(string line)
    {
        var text = Simplify(WithoutBullet(line));
        if (text.StartsWith("I ", StringComparison.OrdinalIgnoreCase)) text = text[2..].TrimStart();
        text = char.ToUpperInvariant(text[0]) + text[1..];
        if (char.IsLetterOrDigit(text[^1])) text += ".";
        return WithBullet(line, text);
    }

    private static string Simplify(string text) => Wordy().Replace(text, match => match.Value.ToLowerInvariant() switch
    {
        "utilized" => "used", "utilised" => "used", "in order to" => "to", _ => match.Value
    });

    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex(@"^[A-Za-z]{2,}ing\b")] private static partial Regex Ongoing();
    [GeneratedRegex(@"^(?:Description|الوصف)\s*:\s*", RegexOptions.IgnoreCase)] private static partial Regex Label();
    [GeneratedRegex(@"\b(?:help\w*|assist\w*|contribut\w*|participat\w*|support\w*|work(?:ed|ing)? (?:on|with)|collaborat\w*)\b|ساعد|ساهم|شارك|عملت على|تعاون", RegexOptions.IgnoreCase)]
    private static partial Regex SharedWork();
    [GeneratedRegex(@"[0-9٠-٩]+(?:[.,][0-9٠-٩]+)*\s*[%٪+]?")] private static partial Regex Figures();
    [GeneratedRegex(@"(?<![A-Za-z])[A-Za-z][A-Za-z0-9]*(?:[.+#-][A-Za-z0-9+#]+)*[+#]*")] private static partial Regex Names();
    [GeneratedRegex(@"\b(?:led|leading|lead|managed|managing|owned|spearheaded|architected|directed|oversaw|mentored|expert|expertise|advanced|senior|proficient|successful(?:ly)?|significant(?:ly)?|dramatically|improv\w*|increas\w*|reduc\w*|optimi[sz]\w*|boost\w*|enhanc\w*|scalab\w*|robust|secur\w*|seamless\w*|high[- ]performance|enterprise|production|users?|customers?|clients?|stakeholders?|teams?|efficien\w*|independently|end[- ]to[- ]end|real[- ]time|award\w*|certified)\b|قدت|أدرت|أشرفت|خبير|خبرة|متقدم|بنجاح|حسّنت|حسنت|زدت|زيادة|خفضت|ملحوظ|فريق|المستخدمين|العملاء", RegexOptions.IgnoreCase)]
    private static partial Regex Inflation();
    [GeneratedRegex(@"^[1-9][0-9]{0,2}$")] private static partial Regex PageNumber();
    [GeneratedRegex(@"\b(?:and|or|with|to|for|of)$", RegexOptions.IgnoreCase)] private static partial Regex PendingWord();
    [GeneratedRegex(@"https?://|[:|@]|\b(?:19|20)\d{2}\b|[–—]|\b(?:trainee|developer|intern|engineer|manager)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex BlockBoundary();
    [GeneratedRegex(@"^utili[sz]ed\b|(?<=^I )utili[sz]ed\b|\bin order to\b", RegexOptions.IgnoreCase)] private static partial Regex Wordy();
    [GeneratedRegex(@"^\s*[•●▪‣]\s*|^\s*[-*]\s+")] private static partial Regex Bullet();
    [GeneratedRegex(@"[\p{L}\p{M}\p{N}+#]+(?:[.,:%/’'\-][\p{L}\p{M}\p{N}+#]+)*[%٪]?")] private static partial Regex Tokens();
    [GeneratedRegex(@"^(?:I\s+)?(?:built|building|developed|developing|designed|designing|implemented|implementing|created|creating|wrote|tested|maintained|improved|optimized|optimised|used|utili[sz]ed|worked|collaborated|collaborating|contributed|assisted|trained|completed|managed|led|supported)\b|^(?:طوّ?رت|صمّ?مت|نفّ?ذت|أنشأت|استخدمت|ساهمت|اختبرت|أكملت)(?:\s|$)", RegexOptions.IgnoreCase)]
    private static partial Regex ActionLine();
    [GeneratedRegex(@"https?://|www\.|@|\[contact details removed\]|\b(?:not|never|without|planned|proposed)\b|(?:^|\s)(?:لم|لا|لن|بدون)(?:\s|$)", RegexOptions.IgnoreCase)]
    private static partial Regex SensitiveOrConditional();
}
