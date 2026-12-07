namespace SpeakUp.Models;

public sealed class CvAnalysisPolicy(AdminSettings general, AdminSettings review)
{
    public const long RequestLimit = 52_000_000;
    public const int DefaultReviewFileLimit = 10;
    private static readonly string[] Supported = [".pdf", ".docx", ".txt"];
    private readonly string accepted = general.Get("cvExtensions", ".pdf, .docx, .txt");

    public int ReviewFileLimit => ReadLimit(review, "file-limit", DefaultReviewFileLimit, 1, 50);
    public int MaxMegabytes => Math.Min(ReadLimit(general, "cvMaxMB", 5, 1, 50), ReviewFileLimit);
    public int MaxFileBytes => MaxMegabytes * 1_000_000;
    public int DescriptionLimit => ReadLimit(general, "jdMaxChars", 8000, 500, 8000);
    public bool RequireReview => review.On("require-review");
    public string Tone => review.Get("cv-tone", "Supportive and specific");
    public bool ShowSkills => review.On("cv-skills", true);
    public bool ShowReadability => review.On("cv-ats", true);
    public bool ShowGaps => review.On("cv-keywords", true);
    public bool ShowSuggestions => review.On("cv-suggestions", true);
    public string[] Extensions => Supported.Where(extension =>
        (extension == ".pdf" ? review.On("allow-pdf", true) : extension == ".docx" ? review.On("allow-docx", true) : true) &&
        accepted.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Contains(extension, StringComparer.OrdinalIgnoreCase)).ToArray();

    public static int ReadLimit(AdminSettings settings, string key, int fallback, int minimum, int maximum) =>
        int.TryParse(settings.Get(key).Split(' ', 2)[0], out var value) ? Math.Clamp(value, minimum, maximum) : fallback;

    public static bool ValidExtensions(string value)
    {
        var extensions = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return extensions.Length > 0 && extensions.All(extension => Supported.Contains(extension, StringComparer.OrdinalIgnoreCase));
    }
}
