using SpeakUp.Localization;

namespace SpeakUp.Models;

public static class DevelopmentTraining
{
    public static TrainingExercise[] For(PracticeRoom room)
    {
        var arabic = UiLanguage.IsArabic(room.Settings.LanguageId);
        return room.Questions.Select(question => (question, topic: LearningResources.Match(question.Text)))
            .DistinctBy(item => item.topic?.Id ?? "interview-development").Take(2).Select(item => new TrainingExercise(
                arabic ? "تدريب تطويري اختياري: " + (item.topic?.Title ?? "إجابات المقابلة")
                    : "Optional development: " + (item.topic?.Title ?? "Interview answers"),
                arabic ? $"تدريب تطويري إضافي، وليس حكمًا بوجود نقطة ضعف. تدرّب على موقف جديد مرتبط بالسؤال: {item.question.Text} وضّح خطواتك وأسبابها، وراجع إجابتك وفق مستوى المقابلة ومتطلبات الدور."
                    : $"Additional development practice, not evidence of a weakness. Practise a new situation related to this question: {item.question.Text} Explain your steps and reasoning, then refine your answer for the interview level and role requirements.",
                1, item.topic?.Id ?? (room.Settings.TypeId == "technical" ? "unmapped" : "star"), "Development practice")).ToArray();
    }
}
