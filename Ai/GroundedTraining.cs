using SpeakUp.Models;

namespace SpeakUp.Ai;

public sealed partial class PracticeAi
{
    private static TrainingExercise[] GroundedTraining(TrainingExercise[] training, EvaluatedAnswer[] evaluated,
        PracticeRoom room, IReadOnlyList<PracticeAnswer> answers, IReadOnlyList<string?> transcripts)
    {
        var accepted = new List<TrainingExercise>();
        foreach (var exercise in training)
        {
            var index = exercise.SourceQuestion - 1;
            if (index < 0 || index >= answers.Count || LearningResources.ById(exercise.VideoTopic) is not { } topic ||
                !ValidText(exercise.SuccessCriteria, 600)) continue;
            var evaluation = evaluated.FirstOrDefault(item => item.Number == exercise.SourceQuestion);
            if (evaluation is null || !(evaluation.Accuracy < 75 || evaluation.Relevance < 75 || evaluation.Specificity < 75 || evaluation.Structure < 75)) continue;
            var quote = VerifiedQuote(answers[index].Text ?? transcripts[index] ?? "", exercise.Evidence);
            if (quote is null || quote.Length > 300) continue;
            var context = $"{room.Questions[index].Text} {evaluation.Feedback}";
            if (!System.Text.RegularExpressions.Regex.IsMatch(context, topic.Match, System.Text.RegularExpressions.RegexOptions.IgnoreCase,
                    TimeSpan.FromMilliseconds(100)) && !(topic.Id == "star" && (evaluation.Specificity < 75 || evaluation.Structure < 75)) &&
                !(topic.Id == "research" && room.Settings.TypeId is "technical" or "general" or "job_specific")) continue;
            if (accepted.Any(item => item.VideoTopic == topic.Id && item.SourceQuestion == exercise.SourceQuestion &&
                string.Equals(item.Description, exercise.Description, StringComparison.OrdinalIgnoreCase))) continue;
            accepted.Add(exercise with { Evidence = quote });
        }
        return accepted.ToArray();
    }
}
