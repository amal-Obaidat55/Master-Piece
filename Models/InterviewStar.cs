using System.Text.RegularExpressions;

namespace SpeakUp.Models;

public sealed partial record InterviewStar(string? Situation, string? Task, string? Action, string? Result)
{
    public static bool Applies(string? interviewType, string question) => interviewType == "behavioral" || ExamplePrompt().IsMatch(question);

    public static InterviewStar Extract(string text)
    {
        var clauses = ClauseBoundary().Split(text).Select(clause => clause.Trim())
            .Where(clause => clause.Length >= 9 && !Hypothetical().IsMatch(clause) && !MarkerOnly().IsMatch(clause)).ToArray();

        string? Find(Regex cue, params string?[] used)
        {
            foreach (var clause in clauses)
            {
                var match = cue.Match(clause);
                if (!match.Success) continue;
                var excerpt = clause.Length <= 350 ? clause : clause[match.Index..Math.Min(clause.Length, match.Index + 350)];
                if (!used.Contains(excerpt, StringComparer.Ordinal)) return excerpt;
            }
            return null;
        }

        var situation = Find(SituationCue());
        var task = Find(TaskCue(), situation);
        var result = Find(ResultCue(), situation, task);
        var action = Find(ActionCue(), situation, task, result);
        return new(situation, task, action, result);
    }

    [GeneratedRegex(@"\b(?:example|a time (?:when|you)|a situation|(?:specific |an )instance|past experience|previous experience)\b|مثال|موقف|تجربة سابقة", RegexOptions.IgnoreCase)]
    private static partial Regex ExamplePrompt();

    // Common phase markers also separate clauses in transcripts that contain little punctuation.
    [GeneratedRegex(@"(?<=[.!?؟;؛])\s+|[\r\n]+|(?<=\s)(?=(?:my (?:role|task|assignment|responsibility)|our goal|I (?:needed to|was (?:asked|responsible|assigned)|(?:then )?(?:designed|built|implemented|tested|rewrote|debugged|added|fixed))|as a result|the outcome|(?:this|we) (?:cut|reduced|increased|improved)|كان (?:دوري|المطلوب|الهدف|علي)|(?:ف?قمت|طورت|نفذت|عدلت|اختبرت) |(?:وفي|في) النهاية|وبالآخر|ونتيجة|(?:وبعدها )?انخفض))", RegexOptions.IgnoreCase)]
    private static partial Regex ClauseBoundary();

    [GeneratedRegex(@"\b(?:I would|we would|hypothetically|if I (?:were|had))\b|(?:^|\s)(?:لو|سأقوم|سوف|كنت سأ)(?=\s|\p{L})", RegexOptions.IgnoreCase)]
    private static partial Regex Hypothetical();

    [GeneratedRegex(@"^(?:as a result|the outcome|(?:وفي|في) النهاية|وبالآخر|بالنهاية)[\s,:،.]*$", RegexOptions.IgnoreCase)]
    private static partial Regex MarkerOnly();

    [GeneratedRegex(@"^\s*(?:situation|context|الموقف|السياق)\s*:|\b(?:during|at the time|when (?:our team|I joined|I was|we were)|while working|in my last|at my (?:last|previous))\b|أثناء|وقتها|وقت ما|بمشروع|في مشروع|خلال (?:مشروع|تدريبي|عملي)", RegexOptions.IgnoreCase)]
    private static partial Regex SituationCue();

    [GeneratedRegex(@"^\s*(?:task|goal|المهمة|الهدف)\s*:|\b(?:my (?:role|task|assignment|responsibility)|our goal|I was (?:responsible|asked|assigned|tasked)|I needed to)\b|كان (?:دوري|المطلوب|الهدف|علي)|مسؤوليتي|انطلب مني|طُلب مني|المهمة كانت", RegexOptions.IgnoreCase)]
    private static partial Regex TaskCue();

    [GeneratedRegex(@"^\s*(?:action|الإجراء)\s*:|\bI\s+(?:(?:then|personally)\s+)?(?:designed|built|implemented|led|tested|rewrote|changed|organized|debugged|created|decided|wrote|used|coordinated|added|fixed|refactored|reviewed)\b|(?:^|[\s،])(?:ف?قمت|طوّ?رت|نفّ?ذت|صمّ?مت|كتبت|اختبرت|عملت|نظّ?مت|عدّ?لت)(?=[\s،])", RegexOptions.IgnoreCase)]
    private static partial Regex ActionCue();

    [GeneratedRegex(@"^\s*(?:result|outcome|النتيجة)\s*:|\b(?:as a result|the outcome|we achieved|resulted in|(?:we|this|that) (?:reduced|increased|improved|cut)|we delivered|(?:errors|defects|latency|response time) (?:dropped|fell|improved))\b|نتيجة (?:لذلك|هذا)|(?:في |وفي )?النهاية|وبالآخر|بالنهاية|قلّ?لنا|انخفض|تحسّ?ن|نجحنا", RegexOptions.IgnoreCase)]
    private static partial Regex ResultCue();
}
