using System.Text.RegularExpressions;
using SpeakUp.Models;
using SpeakUp.Localization;

namespace SpeakUp.Ai;

public static class InterviewQuestionLogic
{
    public const string Guidance = """
        A skill name is not a project or system. Never call TypeScript, CSS, Git or another bare tool 'this solution' or ask it to scale with users/data.
        For a language ask about a concrete language feature, type safety, errors or a small code example. For a framework ask an appropriate framework question.
        Ask about scalability only for an identified application/system or a clearly stated hypothetical system, and match the candidate's level.
        Every question must be self-contained: define what 'this solution', 'here' or 'this decision' refers to. Do not assume the candidate built a project from a skill-list entry.
        """;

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
