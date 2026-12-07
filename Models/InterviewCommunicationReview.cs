using System.Text.Json;
using SpeakUp.Localization;

namespace SpeakUp.Models;

public sealed record LanguageUseFeedback(string Level, string Feedback, string NextStep);

public sealed record InterviewCommunicationReview(LanguageUseFeedback Language, string DeliveryFeedback,
    int RecordedSamples, int? WordsPerMinute, decimal? LongestPauseSeconds, decimal? PitchRangeSemitones)
{
    public static InterviewCommunicationReview? Read(string? json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonSerializer.Deserialize<InterviewCommunicationReview>(json, JsonSerializerOptions.Web); }
        catch (JsonException) { return null; }
    }

    public static InterviewReview AddTo(InterviewReview review, string? languageId, IReadOnlyList<PracticeAnswer> answers,
        IReadOnlyList<string?> transcripts, LanguageUseFeedback? languageFeedback = null)
    {
        var arabic = UiLanguage.IsArabic(languageId);
        var samples = answers.Select((answer, index) => (answer.Delivery, Words: AnswerDelivery.WordCount(transcripts[index])))
            .Where(sample => sample.Delivery?.IsUsable == true).Select(sample => (Delivery: sample.Delivery!, sample.Words)).ToArray();
        var timed = samples.Where(sample => sample.Words >= 5).ToArray();
        var pace = timed.Length == 0 ? (int?)null
            : (int)Math.Round(timed.Sum(sample => (long)sample.Words) * 60_000d / timed.Sum(sample => (long)sample.Delivery.SpanMs));
        var longestPause = samples.Length == 0 ? (decimal?)null : samples.Max(sample => sample.Delivery.LongestPauseMs) / 1000m;
        var pitches = samples.Select(sample => sample.Delivery.PitchRangeTenths).OfType<int>().ToArray();
        var pitchRange = pitches.Length == 0 ? (decimal?)null : Math.Round((decimal)pitches.Average() / 10m, 1);
        var needsPacing = longestPause >= 3 || pace is < 75 or > 210;

        var delivery = samples.Length == 0
            ? (arabic ? "سجّل إجابة صوتية واضحة بطول عدة ثوانٍ حتى تظهر ملاحظات الإلقاء." : "Record a clear answer lasting several seconds to get feedback on delivery.")
            : needsPacing
                ? (arabic ? "جرّب تقسيم الإجابة إلى أفكار قصيرة ووضع الوقفات بين الأفكار، ثم سجّلها مرة أخرى." : "Try breaking the answer into short ideas, pausing between them, and recording it again.")
                : (arabic ? "كانت الوقفات ووتيرة الكلام المقاسة مناسبة للإلقاء في مقابلة. حافظ على هذا الإيقاع عند شرح التفاصيل." : "The measured pauses and pace were suitable for interview delivery. Keep this rhythm while explaining details.");
        if (samples.Length > 0 && pace is null && !needsPacing)
            delivery = arabic ? "كانت الوقفات المقاسة قصيرة. يتطلّب حساب سرعة الكلام نسخة نصية للتسجيل."
                : "The measured pauses were short. A transcript is needed to estimate speaking pace.";

        var language = languageFeedback ?? new LanguageUseFeedback("insufficient",
            arabic ? "ما توفّرت عيّنة أو مراجعة لغوية كافية لتقدير مستوى اللغة في هذه المقابلة."
                   : "There was not enough language evidence or review to assess your language in this interview.",
            arabic ? "جرّب إجابة تتضمّن مثالًا كاملًا ومفردات محددة." : "Try an answer that uses precise vocabulary and a complete example.");
        var communication = new InterviewCommunicationReview(language, delivery, samples.Length, pace, longestPause, pitchRange);
        if (!answers.Any(answer => answer.Audio is not null || !string.IsNullOrWhiteSpace(answer.Text)))
            return review with { Communication = communication };

        var strong = language.Level == "strong";
        var exercises = new[]
        {
            new TrainingExercise(arabic ? "التدرّب على لغة المقابلة" : "Practice interview language",
                language.NextStep, 1, arabic ? "language-ar" : strong ? "language-en-advanced" : "language-en", "Language practice"),
            new TrainingExercise(arabic ? "التدرّب على وضوح الإلقاء" : "Practice clear delivery",
                arabic ? "شاهد الفيديو، ثم سجّل دقيقة واشرح فيها فكرة واحدة بوضوح. استمع إلى الوقفات ونبرة الصوت وأعد تسجيلها."
                       : "Watch the video, then record one minute explaining a single idea. Listen for pauses and emphasis, and record it again.",
                2, arabic ? "delivery-ar" : "delivery-en", "Speaking practice")
        };
        return review with { Communication = communication, Training = [.. review.Training, .. exercises] };
    }
}
