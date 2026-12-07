using System.Text.RegularExpressions;

namespace SpeakUp.Ai;

internal static partial class InterviewTranscriptionTerms
{
    public static string Normalize(string transcript, string question, string? resumeAnchor)
    {
        var context = $"{question} {resumeAnchor}";
        var terms = CvEvidence.NamedTechnologies(context).ToList();
        if (Mentions(context, "Angular") || Mentions(context, "dependency injection"))
            terms.Add("dependency injection");

        var hasGitHub = Mentions(context, "GitHub");
        if (hasGitHub)
            transcript = GitHubSoundalike().Replace(transcript, "GitHub");
        if ((hasGitHub || Mentions(context, "Git")) &&
            (Mentions(transcript, "GitHub") || GitWorkflow().IsMatch(transcript)))
            transcript = GitSoundalike().Replace(transcript, match => match.Groups["prefix"].Value + "Git");
        if (terms.Contains("dependency injection", StringComparer.OrdinalIgnoreCase))
            transcript = InjectionSoundalike().Replace(transcript, "dependency injection");

        var vocabulary = terms.Distinct(StringComparer.OrdinalIgnoreCase).Select(term => new
        {
            Text = term,
            Words = LatinWord().Matches(term).Select(match => match.Value).ToArray()
        }).Where(term => term.Words.Length is >= 1 and <= 3).ToArray();
        var words = LatinWord().Matches(transcript);
        var edits = new List<(int Start, int End, string Term)>();
        for (var index = 0; index < words.Count; index++)
        {
            var matches = vocabulary.Where(term => MatchesNearTerm(transcript, words, index, term.Words)).ToArray();
            if (matches.Length != 1) continue;
            var match = matches[0];
            var last = words[index + match.Words.Length - 1];
            edits.Add((words[index].Index, last.Index + last.Length, match.Text));
            index += match.Words.Length - 1;
        }
        foreach (var edit in edits.AsEnumerable().Reverse())
            transcript = transcript[..edit.Start] + edit.Term + transcript[edit.End..];
        return transcript;
    }

    private static bool MatchesNearTerm(string source, MatchCollection words, int offset, string[] term)
    {
        if (offset + term.Length > words.Count) return false;
        var changed = 0;
        for (var part = 0; part < term.Length; part++)
        {
            var word = words[offset + part];
            if (part > 0)
            {
                var previous = words[offset + part - 1];
                if (!string.IsNullOrWhiteSpace(source[(previous.Index + previous.Length)..word.Index])) return false;
            }
            if (word.Value.Equals(term[part], StringComparison.OrdinalIgnoreCase)) continue;
            if (++changed > 1 || term[part].Length < 5 || word.Length < 5 ||
                char.ToLowerInvariant(word.Value[0]) != char.ToLowerInvariant(term[part][0]) ||
                EditDistance(word.Value, term[part]) > (term[part].Length >= 9 ? 2 : 1)) return false;
        }
        return changed == 1;
    }

    private static int EditDistance(string heard, string intended)
    {
        if (heard.Length > 40 || Math.Abs(heard.Length - intended.Length) > 2) return int.MaxValue;
        Span<int> row = stackalloc int[intended.Length + 1];
        for (var column = 0; column < row.Length; column++) row[column] = column;
        for (var index = 1; index <= heard.Length; index++)
        {
            var diagonal = row[0];
            row[0] = index;
            for (var column = 1; column < row.Length; column++)
            {
                var above = row[column];
                var replace = char.ToLowerInvariant(heard[index - 1]) == char.ToLowerInvariant(intended[column - 1]) ? 0 : 1;
                row[column] = Math.Min(Math.Min(above, row[column - 1]) + 1, diagonal + replace);
                diagonal = above;
            }
        }
        return row[^1];
    }

    private static bool Mentions(string text, string term) => Models.EmployerText.MentionsSkill(text, term);

    [GeneratedRegex(@"[A-Za-z][A-Za-z0-9+#.-]*")]
    private static partial Regex LatinWord();

    [GeneratedRegex(@"\b(?:get|git)[ -]+hub\b", RegexOptions.IgnoreCase)]
    private static partial Regex GitHubSoundalike();

    [GeneratedRegex(@"\b(?:(?<prefix>(?:use[ds]?|using|via)\s+)get\b(?!\s+(?:request|method|endpoint|verb|response|call)\b)|get\b(?=\s+and\s+GitHub\b))", RegexOptions.IgnoreCase)]
    private static partial Regex GitSoundalike();

    [GeneratedRegex(@"\b(?:branches?|merg(?:e|ed|ing)|commits?|pull requests?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex GitWorkflow();

    [GeneratedRegex(@"\b(?:the\s+)?(?:tendency|dependence)\s+injection\b", RegexOptions.IgnoreCase)]
    private static partial Regex InjectionSoundalike();
}
