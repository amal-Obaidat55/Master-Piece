namespace SpeakUp.Localization;

public static class UiLanguage
{
    public const string Cookie = "speakup-language";
    private static readonly object InterviewLanguage = new();

    public static string Preference(HttpContext context) => context.Request.Cookies[Cookie] == "ar" ? "ar" : "en";

    public static string Current(HttpContext context) =>
        context.Items[InterviewLanguage] is string language ? language : Preference(context);

    public static bool FollowingInterview(HttpContext context) => context.Items.ContainsKey(InterviewLanguage);

    public static bool IsArabic(string? language) =>
        language is not null && (language.Equals("ar", StringComparison.OrdinalIgnoreCase) ||
                                 language.StartsWith("ar-", StringComparison.OrdinalIgnoreCase));

    public static bool HasArabicLetters(string? text) =>
        text?.Any(character => character is >= '\u0620' and <= '\u063f' or >= '\u0641' and <= '\u064a') == true;

    public static void FollowInterview(HttpContext context, string? language)
    {
        if (IsArabic(language)) context.Items[InterviewLanguage] = "ar";
    }
}
