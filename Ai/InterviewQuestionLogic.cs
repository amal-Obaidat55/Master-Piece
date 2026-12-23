using System.Text.RegularExpressions;
using System.Text;
using System.Globalization;
using SpeakUp.Models;
using SpeakUp.Localization;

namespace SpeakUp.Ai;

public static class InterviewQuestionLogic
{
    public static bool Repeats(string question, IEnumerable<string> priorQuestions)
    {
        var candidate = QuestionTerms(question);
        if (candidate.Count < 4) return priorQuestions.Any(prior =>
            string.Equals(QuestionKey(question), QuestionKey(prior), StringComparison.Ordinal));
        foreach (var prior in priorQuestions)
        {
            var key = QuestionKey(prior);
            if (string.Equals(QuestionKey(question), key, StringComparison.Ordinal)) return true;
            var terms = QuestionTerms(prior);
            if (terms.Count < 4) continue;
            var overlap = candidate.Intersect(terms, StringComparer.Ordinal).Count();
            var similarity = (double)overlap / (candidate.Count + terms.Count - overlap);
            if (similarity >= 0.72) return true;
        }
        return false;
    }

    private static HashSet<string> QuestionTerms(string text) => QuestionKey(text).Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Where(term => term.Length > 1 && !QuestionStopWords.Contains(term)).ToHashSet(StringComparer.Ordinal);

    private static string QuestionKey(string text)
    {
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var withoutMarks = new string(decomposed.Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark).ToArray());
        return Regex.Replace(withoutMarks.ToLowerInvariant(), @"[^\p{L}\p{N}]+", " ").Trim();
    }

    private static readonly HashSet<string> QuestionStopWords = new(StringComparer.Ordinal)
    {
        "what", "which", "when", "where", "why", "how", "would", "could", "should", "you", "your", "the", "a", "an", "and", "or", "to", "in", "of", "for", "with", "is", "are", "ما", "ماذا", "كيف", "هل", "في", "من", "على", "عن", "هذا", "هذه", "الذي", "التي", "وما", "و", "أو", "مع", "لـ"
    };

    public const string Guidance = """
        A skill name is not a project or system. Never call TypeScript, CSS, Git or another bare tool 'this solution' or ask it to scale with users/data.
        For a language ask about a concrete language feature, type safety, errors or a small code example. For a framework ask an appropriate framework question.
        Ask about scalability only for an identified application/system or a clearly stated hypothetical system, and match the candidate's level.
        Every question must be self-contained: define what 'this solution', 'here' or 'this decision' refers to. Do not assume the candidate built a project from a skill-list entry.
        """;

    public const string InterviewerStyle = """
        Ask one natural, self-contained question about one concrete thing. Use at most 30 words and one question mark.
        Never open by quoting the CV or repeating its headline. Keep CV evidence internal.
        Start from a real task or use a short hypothetical; do not add unconfirmed work settings, ownership, scale,
        or technical choices. A role or a module name is not evidence that the person designed its database.
        Do not combine unrelated targets such as performance, state management, and database correctness.
        Ask which approach was used only if that work was stated, then wait before asking why. Do not assume a choice.
        Never state that the candidate built, integrated, or used a named tool unless one specific CV topic confirms both the action and every named tool.
        If the evidence is unclear, ask a neutral knowledge question or a short hypothetical instead of presenting an invented project as fact.
        Address the hint to the candidate, never tell an interviewer to ask another question.
        In Arabic use clear Arabic descriptions; do not duplicate common phrases with parenthetical English translations.
        Keep exact technology names such as JavaScript, SQL and ASP.NET Core in their original form.
        For junior candidates ask about one decision, one example, or one observable result.
        """;

    public static bool ResumeHeadline(string line) =>
        Regex.IsMatch(line, @"(?:\||\bgraduate\b|\bjunior\b|\bentry[- ]level\b|خريج(?:ة)?|مبتدئ(?:ة)?)", RegexOptions.IgnoreCase) &&
        Regex.IsMatch(line, @"\b(?:developer|engineer|graduate|computer science|full[- ]stack)\b|(?:مطور|مهندس|علوم الحاسوب|خريج)", RegexOptions.IgnoreCase);

    public static bool CandidateHint(string? hint) => string.IsNullOrWhiteSpace(hint) ||
        !Regex.IsMatch(hint, @"^\s*(?:ask\s+(?:the\s+)?candidate|tell\s+(?:the\s+)?candidate|اسأل\s+المرشح|اطلب\s+من\s+المرشح)", RegexOptions.IgnoreCase);

    public static bool Natural(string question, string? anchor, string? answerEvidence = null)
    {
        if (question.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length > 30 ||
            question.Count(ch => ch is '?' or '؟') > 1 || Regex.IsMatch(question,
                @"\b(?:your\s+)?(?:cv|résumé|resume)\b|(?:سيرتك(?: الذاتية)?|السيرة الذاتية)", RegexOptions.IgnoreCase))
            return false;
        // Prefacing a prompt with a claim of ownership is unnecessary; ask the question directly.
        if (Regex.IsMatch(question,
            @"(?:^|[.!]\s+|,\s+)(?:you (?:built|developed|implemented|designed|led|owned|managed|created)\b|(?:لقد|قد) (?:طورت|صممت|بنيت|نفذت|أنشأت))", RegexOptions.IgnoreCase))
            return false;
        var evidence = $"{anchor} {answerEvidence}";
        if (string.IsNullOrWhiteSpace(anchor) && Regex.IsMatch(question,
            @"\b(?:in this area|in this field|here|this area)\b|(?:في هذا المجال|في هذا الجانب|بهذا المجال|في هذه المنطقة)", RegexOptions.IgnoreCase))
            return false;
        if (Regex.IsMatch(question, @"(?:العميل|المتصفح)\s*\(\s*server.side validation|(?:الخادم|السيرفر)\s*\(\s*client.side validation", RegexOptions.IgnoreCase))
            return false;
        if (Regex.IsMatch(question, @"^\s*(?:في مشروع الإشعارات الذي ذكرت[هة]|in the notification project you mentioned)", RegexOptions.IgnoreCase) &&
            !Regex.IsMatch(evidence, @"\bnotifications?\b|[اإ]شعار", RegexOptions.IgnoreCase))
            return false;
        if (Regex.IsMatch(question, @"\b(?:did you use|which did you use)\b.{0,130}\bor\b.{0,90}\b(?:and why|what made you)\b|هل استخدمت.{0,150}(?:أم|أو).{0,100}(?:ولماذا|وما.{0,35}(?:دفعت|دفعك|اختيار|قرار))", RegexOptions.IgnoreCase))
            return false;
        if (Regex.IsMatch(question, @"\b(?:in|during) your internships?\b|(?:خلال|أثناء) تدريبك", RegexOptions.IgnoreCase) &&
            !Regex.IsMatch(evidence, @"\bintern(?:ship)?\b|تدريب", RegexOptions.IgnoreCase))
            return false;
        if (Regex.IsMatch(question,
                @"\b(?:how did you|why did you|describe how you)\b.{0,45}\b(?:design|architect|normalize|structure)\b.{0,40}\b(?:schema|database|tables)\b|(?:كيف|لماذا)\s+(?:صممت|هيكلت|طبّعت).{0,40}(?:قاعدة البيانات|الجداول|المخطط)",
                RegexOptions.IgnoreCase) &&
            !Regex.IsMatch(evidence, @"(?:design|architect|normali[sz]|creat|structur).{0,38}(?:schema|database|table)|(?:تصميم|صممت|إنشاء|هيكلة).{0,38}(?:قاعدة البيانات|الجداول|المخطط)", RegexOptions.IgnoreCase))
            return false;
        return true;
    }

    public static bool GroundsPastWorkClaim(string question, string? anchor)
    {
        var claim = Regex.Match(question,
            @"\b(?:you|your\s+(?:project|platform|app|system))\s+(?:integrated|built|developed|implemented|created|deployed|used|designed|configured|connected|handled|managed|wrote|worked\s+with)\b|(?:دمجت|طورت|نفذت|أنشأت|استخدمت|صممت|أعددت|ربطت|تعاملت مع)\b",
            RegexOptions.IgnoreCase);
        if (!claim.Success) return true;
        if (string.IsNullOrWhiteSpace(anchor) || ResumeHeadline(anchor)) return false;

        var firstSentence = Regex.Split(question, @"(?<=[.!?؟])\s+")[0];
        var namedTools = CvEvidence.NamedTechnologies(firstSentence).ToArray();
        if (namedTools.Length > 0 && namedTools.Any(tool => !EmployerText.MentionsSkill(anchor, tool))) return false;
        string[] claimSpecifics = ["Gemini", "OpenAI", "ChatGPT", "Claude", "Copilot", "API"];
        return claimSpecifics.Where(term => EmployerText.MentionsSkill(firstSentence, term))
            .All(term => EmployerText.MentionsSkill(anchor, term));
    }

    public static bool IsHrQuestion(string? question) => question is not null && !Regex.IsMatch(question,
        @"\b(?:API|frontend|front[- ]end|backend|back[- ]end|code|coding|database|SQL|Python|JavaScript|TypeScript|framework|rate limits?|timeouts?|error handling|debugging|implement(?:ation)?)\b|(?:واجهة أمامية|واجهة خلفية|برمجة|قاعدة بيانات|تحديد معدل الطلبات|مهلة الاتصال|معالجة الأخطاء|تصحيح الأخطاء|تنفيذ تقني)",
        RegexOptions.IgnoreCase);

    public static string? SpecificScenario(string anchor, int angle, PracticeSetup setup)
    {
        var arabic = UiLanguage.IsArabic(setup.LanguageId);
        if (Regex.IsMatch(anchor, @"\b(?:responsive|reusable\s+UI|shared layouts?|Bootstrap)\b|(?:تخطيط متجاوب|واجهات متجاوبة|مكونات قابلة لإعادة الاستخدام)", RegexOptions.IgnoreCase))
        {
            string[] questions = arabic ?
            ["إذا ظهر شريط تمرير أفقي على الهاتف، فما أول شيء تفحصه في التخطيط؟",
             "ما الذي تضعه في مكوّن واجهة مشترك تستخدمه صفحتان؟",
             "كيف تختبر أن التخطيط المشترك يعمل على شاشة هاتف؟",
             "إذا احتاجت إحدى الصفحات تنسيقًا مختلفًا، فكيف تغيّره دون التأثير في الصفحات الأخرى؟"] :
            ["A page scrolls sideways on a phone. What would you check in the layout first?",
             "What would you put in a shared UI component used by two pages?",
             "How would you test that a shared layout works on a phone?",
             "One page needs a different layout. How would you change it without affecting the others?"];
            return questions[angle % questions.Length];
        }

        if (Regex.IsMatch(anchor, @"\b(?:offer comparison|compare offers|supplier compliance|evaluation tracking)\b|(?:مقارنة العروض|تقييم الموردين|امتثال الموردين)", RegexOptions.IgnoreCase))
        {
            string[] questions = arabic ?
            ["ما أول معلومة تقارنها بين عرضين من موردين؟",
             "كيف تتحقق من أن عرض المورد يستوفي شرطًا محددًا؟",
             "كيف تعرض الفرق بين سعر العرض وتكلفته الإجمالية؟",
             "كيف تُظهر أن معلومة مطلوبة من المورد لم تُؤكّد بعد؟"] :
            ["What is the first detail you would compare between two supplier offers?",
             "How would you check whether an offer meets a specific requirement?",
             "How would you show the difference between an offer price and its total cost?",
             "How would you show that a required supplier detail is still unconfirmed?"];
            return questions[angle % questions.Length];
        }
        if (Regex.IsMatch(anchor, @"\b(?:notifications?|validation|validate inputs?)\b|(?:إشعارات|التحقق من البيانات)", RegexOptions.IgnoreCase))
        {
            var notification = Regex.IsMatch(anchor, @"\bnotifications?\b|إشعارات", RegexOptions.IgnoreCase);
            string[] questions = (arabic, notification) switch
            {
                (true, true) => ["كيف تختبر أن الإشعار وصل إلى المستخدم المقصود؟", "كيف تعرض إشعارًا جديدًا داخل التطبيق؟"],
                (false, true) => ["How would you check that a notification reaches the intended user?", "How would you display a new notification inside the app?"],
                (true, false) => ["إذا تحققت من الحقول في المتصفح، لماذا تتحقق منها مرة أخرى في الخادم؟", "كيف تعرض للمستخدم سبب رفض الخادم لبيانات النموذج؟"],
                _ => ["If the browser validates a form, why should the server validate it again?", "How would you show the user why the server rejected a form field?"]
            };
            return questions[angle % questions.Length];
        }

        if (Regex.IsMatch(anchor, @"\bclarifications\b|\brole[- ]based\b|(?:الاستفسارات|صلاحيات الأدوار)", RegexOptions.IgnoreCase))
        {
            string[] questions = arabic ?
            ["كيف تمنع مستخدمًا بلا صلاحية من عرض استفسار؟",
             "أين تتحقق من صلاحية المستخدم قبل حفظ الرد على استفسار؟",
             "كيف تختبر أن المستخدم لا يستطيع قراءة استفسار خارج نطاق صلاحياته؟",
             "ماذا ينبغي أن يرى المستخدم إذا حاول فتح استفسار غير مسموح له بعرضه؟"] :
            ["How would you prevent a user without permission from viewing a clarification?",
             "Where would you check a user's permission before saving a reply to a clarification?",
             "How would you test that users cannot read clarifications they lack permission to view?",
             "What should a user see if they try to open a clarification they cannot access?"];
            return questions[angle % questions.Length];
        }
        return null;
    }

    public static bool ToolOnly(string? anchor) => !string.IsNullOrWhiteSpace(anchor) &&
        anchor.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length <= 5 &&
        CvEvidence.NamedTechnology(anchor) is not null && !Regex.IsMatch(anchor,
            @"project|application|website|built|developed|implemented|مشروع|تطبيق|موقع|طورت|بنيت", RegexOptions.IgnoreCase);

    public static bool Coherent(string question, string? anchor)
    {
        if (!ToolOnly(anchor)) return true;
        var system = Regex.IsMatch(question, @"(?:application|system|service|API|server|database|project|تطبيق|نظام|خدمة|مشروع|سيرفر|قاعدة بيانات)", RegexOptions.IgnoreCase);
        var vagueSolution = Regex.IsMatch(question, @"this solution|evolve this|هالحل|هذا الحل|هالقرار|هذا القرار", RegexOptions.IgnoreCase);
        var scale = Regex.IsMatch(question, @"scalab|usage|data volume|traffic|حجم الاستخدام|حجم.*البيانات|عدد.*المستخدمين|زاد.*(?:استخدام|بيانات)", RegexOptions.IgnoreCase);
        return !(vagueSolution || scale) || system;
    }

    public static string ToolQuestion(string anchor, int angle, PracticeSetup setup)
    {
        var ar = UiLanguage.IsArabic(setup.LanguageId);
        var tool = CvEvidence.NamedTechnology(anchor) ?? anchor;
        if (tool.Equals("TypeScript", StringComparison.OrdinalIgnoreCase))
        {
            var advanced = setup.LevelId?.ToLowerInvariant() is "senior" or "advanced" or "expert";
            string[] arabic = advanced ?
            ["في TypeScript، كيف تستخدم discriminated unions للتعامل مع حالات مختلفة دون any؟",
             "كيف تصمّم generic function في TypeScript تحافظ على العلاقة بين نوع المدخلات والمخرجات؟",
             "لديك بيانات من API. لماذا لا يكفي تعريف interface في TypeScript للتحقق منها وقت التشغيل؟",
             "متى تختار unknown بدلًا من any في TypeScript، وكيف تتحقق من النوع قبل استخدام القيمة؟",
             "كيف تستخدم never في TypeScript للتأكد من معالجة جميع حالات union؟",
             "كيف توازن بين type inference والتصريح بالأنواع في واجهة عامة لمكتبة TypeScript؟",
             "كيف تستخدم mapped types لتعديل خصائص نوع موجود في TypeScript؟",
             "متى قد يخفي type assertion في TypeScript خطأ، وكيف تتجنّب ذلك؟",
             "كيف تنظّم تحويل مشروع JavaScript إلى TypeScript تدريجيًا مع الحد من استخدام any؟",
             "كيف تفحص صحة الأنواع في TypeScript ضمن الاختبارات وعملية البناء؟"] :
            ["ما الفرق بين TypeScript وJavaScript في اكتشاف أخطاء الأنواع؟ أعط مثالًا بسيطًا.",
             "كيف تحدّد نوع المعامل ونوع القيمة الراجعة لدالة في TypeScript؟",
             "لديك قيمة نوعها string أو number في TypeScript. كيف تتعامل معها بأمان؟",
             "متى تستخدم interface في TypeScript لوصف بيانات مستخدم؟ أعط مثالًا صغيرًا.",
             "ما مشكلة استخدام any في TypeScript، وما البديل المناسب؟",
             "كيف تحدّد خاصية اختيارية في TypeScript، وكيف تفحصها قبل استخدامها؟",
             "في TypeScript، ماذا يحدث عند تمرير string لدالة تتوقع number؟",
             "كيف تكتب نوع array من الأرقام في TypeScript؟",
             "كيف تقرأ رسالة type error في TypeScript وتحدّد سببها؟",
             "لديك قيمة قد تكون null في TypeScript. كيف تفحصها قبل الاستخدام؟"];
            string[] english = advanced ?
            ["How do discriminated unions in TypeScript let you handle several states without any?",
             "How would you design a TypeScript generic function preserving the relationship between input and output types?",
             "Why is a TypeScript interface alone insufficient to validate API data at runtime?",
             "When would you use unknown instead of any in TypeScript, and how would you narrow it?",
             "How can never support exhaustive handling of a TypeScript union?",
             "How do you balance inference and explicit types in a public TypeScript API?",
             "How would you use mapped types to transform properties in TypeScript?",
             "When can a type assertion hide a TypeScript error, and how would you avoid it?",
             "How would you migrate JavaScript to TypeScript gradually without spreading any?",
             "How would you check TypeScript types in tests and the build pipeline?"] :
            ["How does TypeScript differ from JavaScript in detecting type errors? Give a small example.",
             "How do you specify a function parameter type and return type in TypeScript?",
             "How would you safely handle a TypeScript value that can be a string or a number?",
             "When would you use a TypeScript interface to describe user data? Give a small example.",
             "What is a drawback of any in TypeScript, and what could you use instead?",
             "How do you define and check an optional property in TypeScript?",
             "What happens if you pass a string to a TypeScript function expecting a number?",
             "How do you type an array of numbers in TypeScript?",
             "How would you read a TypeScript type error and find its cause?",
             "How would you check a nullable value before using it in TypeScript?"];
            return (ar ? arabic : english)[angle % 10];
        }
        string[] generalArabic = [ $"ما استخدام محدّد لـ{tool}، ومتى تختاره؟", $"حدّثنا عن شيء جرّبته أو تعلّمته باستخدام {tool}.",
            $"ما الخطأ الذي قد يحدث عند استخدام {tool}، وكيف تفحص سببه؟", $"كيف تتحقق من صحة خطوة نفذتها باستخدام {tool}؟",
            $"اشرح مفهومًا أساسيًا في {tool} بمثال صغير.", $"ما القيد الذي ينبغي الانتباه إليه عند استخدام {tool}؟",
            $"كيف تبدأ تعلّم جزء جديد في {tool} وتتحقق من فهمه؟", $"كيف تقارن {tool} ببديل مناسب في استخدام محدّد؟",
            $"ما أبسط تجربة تنفذها لفهم سلوك {tool}؟", $"كيف تشرح استخدام {tool} لزميل يتعلمه لأول مرة؟" ];
        string[] generalEnglish = [ $"What is a specific use of {tool}, and when would you choose it?", $"Describe something you tried or learned with {tool}.",
            $"What error could occur when using {tool}, and how would you investigate it?", $"How would you check a step you performed with {tool}?",
            $"Explain a core concept in {tool} with a small example.", $"What limitation should you consider when using {tool}?",
            $"How would you learn and verify a new concept in {tool}?", $"How does {tool} compare with an alternative for a specific use?",
            $"What small experiment would help you understand {tool}'s behaviour?", $"How would you explain a use of {tool} to a new teammate?" ];
        return (ar ? generalArabic : generalEnglish)[angle % 10];
    }
}
