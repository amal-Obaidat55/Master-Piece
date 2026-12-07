using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace SpeakUp.Models;

public sealed partial record CvDraft(string Text, IReadOnlyList<CvRewrite> Changes)
{
    public const int ExportTextLimit = 100_000;

    public static CvDraft Create(string source, IEnumerable<CvRewrite> suggestions, bool fromPdf = false)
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
        return new(string.Join('\n',lines), applied);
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

    public static bool CanPolish(string line)
    {
        var text = WithoutBullet(line);
        return text.Length is >= 24 and <= 360 && ActionLine().IsMatch(text) &&
            !SensitiveOrConditional().IsMatch(text);
    }

    public static bool CanApply(string original, string? suggested)
    {
        if (!CanPolish(original) || string.IsNullOrWhiteSpace(suggested) || suggested.Length > 500 ||
            suggested.Contains('\n') || suggested.Contains('\r') || SensitiveOrConditional().IsMatch(suggested))
            return false;
        var before = Tokens().Matches(Simplify(WithoutBullet(original))).Select(token => token.Value)
            .SkipWhile(token => token.Equals("I", StringComparison.OrdinalIgnoreCase)).ToArray();
        var after = Tokens().Matches(Simplify(WithoutBullet(suggested))).Select(token => token.Value).ToArray();
        return before.Length > 0 && before.Length == after.Length &&
            before[0].Equals(after[0], StringComparison.OrdinalIgnoreCase) && before.Skip(1).SequenceEqual(after.Skip(1));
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
