using System.Text.RegularExpressions;
using SpeakUp.Localization;

namespace SpeakUp.Ai;

public static class ArabicInterviewText
{
    // Applies to interviewer wording only. Candidate answers and verbatim evidence may remain colloquial.
    public static bool IsFormal(string? text) => UiLanguage.HasArabicLetters(text) && !HasDialect(text!);
    public static bool HasDialect(string text) => Regex.IsMatch(text,
        @"(?<![\p{L}])(?:شو|ليش|احكيلي|احكيلنا|هالحل|هالقرار|هالنقطة|هالتجربة|هاد|هاي|إشي|اشي|عشان|بدك|بتقدر|بتستخدم|بتتعامل|بتتأكد|بتحدد|بتشرح|بتعمل|بتبدأ|رح)(?![\p{L}])",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
}
