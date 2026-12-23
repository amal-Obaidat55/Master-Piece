using SpeakUp.Models;

namespace SpeakUp.Ai;

public static class TrainingLanguagePolicy
{
    public const string Objective = "Improve the grammar, clarity and organisation of your own answer while preserving its meaning. Clarify unclear words before replacing them.";
    public static bool Applies(TrainingItem task) => LearningResources.IsLanguageTraining(task);

    public static TrainingLesson ForTask(TrainingItem task, string language)
    {
        var lesson = Lesson(language);
        if (task.Category == "Language practice" || task.VideoTopic == "language-en") return lesson;
        var evidence = System.Text.RegularExpressions.Regex.Match(task.Description ?? "",
            @"(?:From your answer:|من إجابتك:)\s*(.*?)(?:\s*Success criterion:|\s*معيار النجاح:|$)",
            System.Text.RegularExpressions.RegexOptions.Singleline, TimeSpan.FromMilliseconds(100));
        var quote = evidence.Success ? evidence.Groups[1].Value.Trim() : "";
        if (quote.Length > 300) quote = "";
        return lesson with {
            Scenario = language == "ar" ? "وضّح عبارة غير واضحة في إجابتك قبل اقتراح صياغة لها." : "Clarify an unclear phrase in your answer before we suggest different wording.",
            Question = language == "ar"
                ? (quote.Length > 0 ? $"ورد في إجابتك: «{quote}». ماذا تقصد بهذه العبارة؟ " : "اكتب الجملة التي تريد توضيح مصطلحاتها. ") + "اشرح ما فعلته بكلامك دون افتراض معنى تقني جديد."
                : (quote.Length > 0 ? $"Your answer included: “{quote}”. What did you mean by this phrase? " : "Paste the sentence whose terminology you want to clarify. ") + "Explain what you did in your own words without assuming a new technical meaning."
        };
    }

    public const string Reference = "Language coaching improves grammar, clarity and organisation while preserving the speaker's meaning. " +
        "An unclear word must be clarified by the speaker, never replaced with an assumed technical concept. " +
        "Do not add technologies, actions, results or personal experience that the speaker did not provide.";

    public const string Instructions = """
        LANGUAGE COACHING: The CURRENT answer is the only source of the learner's intended facts.
        Improve grammar, sentence structure and clarity without changing meaning, certainty, responsibility or outcomes.
        Never import claims from the CV, job description, previous generated advice, references or other answers.
        Never guess what a strange word, proper name or possible transcription error means. 'Botanic Fix' does not establish dependency injection, unit testing or any other concept.
        'Take permission' does not establish RBAC. 'Play' does not establish 'reply'. Ask when context does not disambiguate.
        If meaning is unclear, set clarificationTerm to an EXACT nonempty substring of currentAnswer needing clarification.
        Return empty criteria and improvements, and empty improvedAnswer in that case. Do not score an unclear interpretation.
        Otherwise set clarificationTerm to an empty string. Preserve unfamiliar names verbatim when their meaning is not needed for a grammar edit.
        Do not require a particular framework, tool, coding implementation or technical substitution to pass language practice.
        Give one coherent follow-up about the same answer. Never refer to an unavailable numbered answer.
        """;

    public static TrainingLesson Lesson(string language) => language == "ar"
        ? new("هدف التدريب هو توضيح إجابتك مع الحفاظ على المعنى الذي تقصده.",
            "اكتب إجابة قصيرة من تجربتك. سنحسّن القواعد وترتيب الجمل ووضوح التعبير اعتمادًا على كلامك فقط. إذا كان معنى كلمة غير واضح سنسألك عنه قبل تعديلها.",
            ["اكتب فكرة واحدة تشرح ما فعلته بالفعل.", "اذكر التفاصيل التي تعرفها فقط، ووضّح أي مصطلح قد يكون غامضًا.", "راجع الصياغة المقترحة وتأكد أنها تعبّر عن قصدك."],
            "مثال لغوي افتراضي: «أنا أضفت فحص لأن المدخلات كان ناقصة» تصبح «أضفت فحصًا لأن المدخلات كانت ناقصة». يبقى الفعل والسبب كما ذكرهما المتحدث.",
            "يسألك المحاور عن مهمة واحدة عملت عليها. اختر مثالًا حقيقيًا تعرف تفاصيله.",
            "صف مهمة واحدة عملت عليها، وما فعلته فيها، في ثلاث إلى خمس جمل. يمكنك أيضًا لصق إجابة سابقة تريد تحسين لغتها.",
            [new(0, "توضيح الفكرة الأساسية في الإجابة"), new(0, "استخدام جمل مفهومة ومترابطة"), new(0, "استخدام كلمات يتضح معناها من سياق الإجابة")], "Language coaching improves grammar, clarity and organisation while preserving the speaker's meaning.")
        : new("The goal is to make your answer clearer while preserving your intended meaning.",
            "Write a short answer from your own experience. We will improve grammar, sentence order and clarity using only what you say. If a word's meaning is unclear, we will ask you before changing it.",
            ["Describe one real task in your own words.", "Include only details you know and explain any unclear term.", "Check that the suggested wording still expresses what you meant."],
            "Hypothetical language edit: 'I add a check because the inputs was missing' becomes 'I added a check because the inputs were missing.' The action and reason stay the same.",
            "An interviewer asks about one task you worked on. Choose a real example you can explain.",
            "Describe one task you worked on and what you did in three to five sentences. You may also paste a previous answer whose wording you want to improve.",
            [new(0, "Express the main idea of the answer clearly"), new(0, "Use understandable and connected sentences"), new(0, "Use words whose meaning is clear in the answer's context")], "Language coaching improves grammar, clarity and organisation while preserving the speaker's meaning.");
}
