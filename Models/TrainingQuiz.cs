namespace SpeakUp.Models;

public sealed record TrainingQuestion(string Text, IReadOnlyList<string> Choices, int CorrectChoice,
    string Explanation, string SourceQuote, string? SourceUrl = null);

public sealed record TrainingQuiz(TrainingVideo Resource, string Language, IReadOnlyList<TrainingQuestion> Questions,
    IReadOnlyList<TrainingVideo>? AdditionalResources = null)
{
    public const int PassingScore = 50;
    public string SourceUrl => Resource.Guide ?? Resource.Url;
    public int? Grade(IReadOnlyList<int> answers)
    {
        if (Questions.Count is < 3 or > 12 || answers.Count != Questions.Count || answers.Where((answer, index) =>
            answer < 0 || answer >= Questions[index].Choices.Count).Any()) return null;
        return (int)Math.Floor(Questions.Where((question, index) => question.CorrectChoice == answers[index]).Count() * 100m / Questions.Count);
    }
}
