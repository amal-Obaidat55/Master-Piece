using SpeakUp.Localization;

namespace SpeakUp.Models;

public sealed record TrainingQuestion(string Text, IReadOnlyList<string> Choices, int CorrectChoice);

public sealed record TrainingQuiz(TrainingVideo Resource, string Language, IReadOnlyList<TrainingQuestion> Questions)
{
    public const int PassingScore = 50;
    public string SourceUrl => Resource.Guide ?? Resource.Url;

    public int? Grade(IReadOnlyList<int> answers)
    {
        if (Questions.Count != 2 || answers.Count != Questions.Count || answers.Where((answer, index) =>
            answer < 0 || answer >= Questions[index].Choices.Count).Any())
            return null;
        return Questions.Where((question, index) => question.CorrectChoice == answers[index]).Count() * 100 / Questions.Count;
    }

    public static TrainingQuiz For(TrainingItem item, string preferredLanguage)
    {
        var language = UiLanguage.IsArabic(string.IsNullOrWhiteSpace(item.Language) ? preferredLanguage : item.Language) ? "ar" : "en";
        var topic = TrainingSchedule.VideoTopic(item.VideoTopic, item.Category, item.InterviewType);
        var key = TrainingSchedule.ResourceKey(topic, language)!;
        return new(TrainingSchedule.Video(key, language)!, language, QuestionsByResource[(language, key)]);
    }

    // Each question pair uses the suggested guide, or the video/lesson linked as the resource when there is no guide.
    private static readonly Dictionary<(string Language, string Topic), TrainingQuestion[]> QuestionsByResource = new()
    {
        [("en", "star")] =
        [
            new("In a STAR answer, what should the Action part explain?",
                ["The role you are applying for", "The steps you personally took", "How you would end the interview"], 1),
            new("What belongs in the Result part of a STAR example?",
                ["What happened because of your actions", "A list of unrelated strengths", "The job description"], 0)
        ],
        [("en", "technical")] =
        [
            new("What does Microsoft recommend before implementing a solution to an ambiguous problem?",
                ["Start coding and decide on the requirements later", "Skip the problem and ask for another one", "Clarify the requirements and plan an approach"], 2),
            new("What should you do before saying your solution is finished?",
                ["Test the solution", "Send the code before running it", "Discuss only the tools you used"], 0)
        ],
        [("en", "delivery")] =
        [
            new("What should you check ahead of a virtual interview?",
                ["Whether the interviewer accepts printed notes", "Whether the platform, audio, and video work", "Whether you can answer every question in under ten seconds"], 1),
            new("Which setup makes it easier for the interviewer to see and hear you?",
                ["A quiet spot with good lighting and few distractions", "A busy room with a window directly behind you", "A dim room with the microphone muted"], 0)
        ],
        [("en", "language-en")] =
        [
            new("Which phrase in the British Council lesson invites the other person to take a turn?",
                ["Nothing much.", "That's the end.", "How about you?"], 2),
            new("Which phrase introduces a new question or changes the subject?",
                ["By the way, I wanted to ask you something.", "That's all I have to say.", "See you later."], 0)
        ],
        [("en", "language-en-advanced")] =
        [
            new("Which phrase from the lesson offers advice as a suggestion?",
                ["That was last week.", "If I were you, I'd ask her.", "I haven't heard from her."], 1),
            new("What did Noelia try in the British Council video?",
                ["She asked for a new email address.", "She replied to every message immediately.", "She replied only to emails about work."], 2)
        ],
        [("en", "delivery-en")] =
        [
            new("What does the VOA lesson recommend stressing in a sentence with a superlative?",
                ["The superlative adjective", "Every word equally", "The sentence's first word every time"], 0),
            new("Which word carries the stress in ‘She is the friendliest person I know’ in this exercise?",
                ["She", "Friendliest", "Know"], 1)
        ],
        [("ar", "star")] =
        [
            new("أي نوع من أسئلة المقابلة يعتمد على رواية مثال من تجربتك؟",
                ["الأسئلة السلوكية", "تأكيد موعد المقابلة", "الأسئلة عن عنوان المؤسسة"], 0),
            new("كيف تتحضّر لسؤال عن مهارة مطلوبة في إعلان الوظيفة؟",
                ["تحفظ اسم المهارة فقط", "تجهّز مثالًا حقيقيًا من تجربتك", "تستبدلها بمهارة لا علاقة لها بالوظيفة"], 1)
        ],
        [("ar", "technical")] =
        [
            new("ما الممارسة التي يغطّيها دليل التحضير لمقابلة البرمجة لتوضيح طريقة حلّك؟",
                ["عرض النتيجة بدون شرح", "كتابة الشيفرة بصمت طوال المقابلة", "التفكير بصوت عالٍ"], 2),
            new("أي تمرين مذكور في خطة التحضير للمقابلة التقنية؟",
                ["حلّ مسائل برمجية ضمن وقت محدد", "حفظ أجوبة عامة بدون تطبيق", "التدرّب على تجنّب شرح خطوات الحل"], 0)
        ],
        [("ar", "delivery")] =
        [
            new("شو الأفضل تفحص قبل المقابلة عن بُعد؟",
                ["الخلفية فقط", "الصوت والإضاءة والخلفية", "عنوان المكتب فقط"], 1),
            new("وين يُنصح تنظر وأنت بتحكي في المقابلة عن بُعد؟",
                ["إلى الكاميرا", "إلى الهاتف", "خارج الشاشة"], 0)
        ],
        [("ar", "language-en")] =
        [
            new("شو الطريقة اللي بيقترحها الدليل للتدرّب على حكي إجاباتك؟",
                ["تراجع الإجابة بعينك فقط", "تحفظ كلمة أو كلمتين من كل جواب", "تجاوب عن أسئلة المقابلة بصوت عالٍ"], 2),
            new("قدّيش بيقترح الدليل يكون طول إجابة «حدّثنا عن نفسك»؟",
                ["حوالي دقيقة", "حوالي عشر دقائق", "أقل من خمس ثوانٍ"], 0)
        ]
    };
}
