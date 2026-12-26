using System.Text.RegularExpressions;

namespace SpeakUp.Models;

public sealed record LearningTopic(string Id, string Title, string Url, string Match, string[] Keywords,
    string[]? OfficialAlternatives = null)
{
    public bool Available => Uri.TryCreate(Url, UriKind.Absolute, out var uri) && uri.Scheme == "https";
    public bool InterviewSkill => Id is "star" or "delivery" or "language-en" or "cv" or "interview-behavior";
}

public static class LearningResources
{
    // URLs are selected by the application, never invented by a language model.
    public static IReadOnlyList<LearningTopic> Topics { get; } = new LearningTopic[]
    {
        new("sql-joins", "SQL JOINs · W3Schools", "https://www.w3schools.com/sql/sql_join.asp",
            @"\bjoins?\b|ربط الجداول|دمج الجداول", ["join", "joins"]),
        new("sql-grouping", "SQL GROUP BY · W3Schools", "https://www.w3schools.com/sql/sql_groupby.asp",
            @"group\s+by|having|تجميع.*(?:بيانات|سجلات|صفوف)", ["group by", "having"]),
        new("sql-table", "SQL CREATE and ALTER TABLE · W3Schools", "https://www.w3schools.com/sql/sql_ref_table.asp",
            @"create\s+table|إنشاء.*جداول|إنشاء.*جدول", ["CREATE TABLE", "column", "datatype"]),
        new("sql-alter", "SQL CREATE and ALTER TABLE · W3Schools", "https://www.w3schools.com/sql/sql_ref_table.asp",
            @"alter\s+table|تعديل.*جدول", ["ALTER TABLE", "column"]),
        new("js-async", "JavaScript async and await · W3Schools", "https://www.w3schools.com/js/js_async_await.asp",
            @"(?:javascript|\bjs\b).*(?:async|await)|(?:async|await).*(?:javascript|\bjs\b)", ["async", "await", "promise"]),
        new("css-selectors", "CSS selectors · W3Schools", "https://www.w3schools.com/css/css_selectors.asp",
            @"css.*selector|selector.*css|محددات.*css", ["selector", "element"]),
        new("css-syntax", "CSS syntax and terminology · W3Schools", "https://www.w3schools.com/css/css_syntax.asp",
            @"css.*(?:syntax|terminology)|(?:syntax|terminology).*css|مصطلحات.*css|صياغة.*css", ["selector", "property", "declaration"]),
        new("html-forms", "HTML forms · W3Schools", "https://www.w3schools.com/html/html_forms.asp",
            @"html.*forms?|forms?.*html|نماذج.*html", ["form", "input"]),
        new("form-validation", "Form validation · W3Schools", "https://www.w3schools.com/js/js_validation.asp",
            @"(?:html|forms?).*validat|validat.*(?:html|forms?)|(?:التحقق|تحقق).*(?:html|النموذج|النماذج|المتصفح)", ["validation", "form"]),
        new("java", "Java introduction · W3Schools", "https://www.w3schools.com/java/java_intro.asp",
            @"\bjava\b(?!\s*script)|جافا(?!\s*سكريبت)", ["Java", "programming"]),
        new("sql-types", "SQL data types · W3Schools", "https://www.w3schools.com/sql/sql_datatypes.asp",
            @"\b(?:varchar|nvarchar|blob|varbinary)\b|data types|أنواع البيانات", ["data type", "varchar", "binary"]),
        new("sql-identity", "SQL auto increment and IDENTITY · W3Schools", "https://www.w3schools.com/sql/sql_autoincrement.asp",
            @"identity\s*(?:column|property|\()|أعمدة.*هوية|تزايد تلقائي", ["identity", "seed", "increment"]),
        new("css-layout", "CSS Flexbox and Grid · W3Schools", "https://www.w3schools.com/css/css3_flexbox.asp",
            @"flexbox|\bflex\b|\bgrid\b|فليكس|جريد", ["grid", "flexbox"]),
        new("async", "C# async and await · Microsoft Learn", "https://learn.microsoft.com/en-us/dotnet/csharp/asynchronous-programming/",
            @"(?:c#|\.net|Task<).*(?:async|await)|(?:async|await).*(?:c#|\.net|Task<)|غير المتزامن.*(?:سي شارب|C#)", ["async", "await", "asynchronous"]),
        new("dependency-injection", "ASP.NET Core dependency injection · Microsoft Learn", "https://learn.microsoft.com/en-us/aspnet/core/fundamentals/dependency-injection",
            @"dependency injection|حقن الاعتماد|حقن التبعيات|\bscoped\b|\bsingleton\b", ["dependency injection", "scoped", "singleton"]),
        new("dependency-lifetimes", "Dependency injection service lifetimes · Microsoft Learn", "https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection/service-lifetimes",
            @"\bscoped\b|\bsingleton\b|service lifetimes|عمر.*خدمات|دورة حياة.*خدم", ["scoped", "singleton", "scope"]),
        new("js-promises", "JavaScript promises · W3Schools", "https://www.w3schools.com/js/js_promise.asp",
            @"\bpromises?\b|وعود جافاسكريبت", ["promise", "promises"]),
        new("js-closures", "JavaScript closures · W3Schools", "https://www.w3schools.com/js/js_function_closures.asp",
            @"\bclosures?\b|الإغلاق المعجمي", ["closure", "closures"]),
        new("react-state", "React useState · W3Schools", "https://www.w3schools.com/react/react_usestate.asp",
            @"react.*state|state.*react|lifting state|حالة المكونات|حالة.*React", ["state", "components"]),
        new("git-merge", "Git branching and merging · W3Schools", "https://www.w3schools.com/git/git_branch_merge.asp",
            @"\bgit\b|\bmerg(?:e|ing)\b|تعارض.*دمج|دمج.*فروع", ["git", "merge", "merging"]),
        new("http-status", "HTTP status messages · W3Schools", "https://www.w3schools.com/tags/ref_httpmessages.asp",
            @"http.*status|status.*codes?|رموز.*(?:حالة|استجابة)|\b[245]0[0-9]\b", ["http", "status"]),
        new("oop", "C# object oriented programming · W3Schools", "https://www.w3schools.com/cs/cs_oop.php",
            @"\boop\b|object.oriented|encapsulation|inheritance|polymorphism|الوراثة|التغليف|كائني|الكائنات", ["object", "inheritance", "polymorphism"]),
        new("python-errors", "Python exceptions · W3Schools", "https://www.w3schools.com/python/python_try_except.asp",
            @"python.*(?:exception|error|خطأ)|(?:exception|error).*python|استثناءات بايثون", ["python", "exceptions"]),
        new("python-data", "Python lists · W3Schools", "https://www.w3schools.com/python/python_lists.asp",
            @"python.*lists?|lists?.*python|قوائم.*بايثون", ["python", "list"]),
        new("python-dicts", "Python dictionaries · W3Schools", "https://www.w3schools.com/python/python_dictionaries.asp",
            @"python.*dict|dict.*python|قواميس.*بايثون", ["dictionary", "dictionaries"]),
        new("python-sets", "Python sets · W3Schools", "https://www.w3schools.com/python/python_sets.asp",
            @"python.*\bsets?\b|\bsets?\b.*python", ["set", "unordered"]),
        new("python-tuples", "Python tuples · W3Schools", "https://www.w3schools.com/python/python_tuples.asp",
            @"python.*tuples?|tuples?.*python", ["tuple", "unchangeable"]),
        new("sql", "SQL SELECT · W3Schools", "https://www.w3schools.com/sql/sql_select.asp",
            @"\bsql\b|استعلامات", ["sql", "select"]),
        new("aspnet", "ASP.NET Core middleware · Microsoft Learn", "https://learn.microsoft.com/en-us/aspnet/core/fundamentals/middleware/",
            @"asp\.?net|middleware|ميدل\s*وير", ["ASP.NET", "middleware"]),
        new("csharp", "C# introduction · W3Schools", "https://www.w3schools.com/cs/cs_intro.php",
            @"c#|c sharp|سي شارب|\.net", ["C#", "programming"]),
        new("javascript", "JavaScript introduction · W3Schools", "https://www.w3schools.com/js/js_intro.asp",
            @"javascript|java script|جافا\s*سكريبت", ["JavaScript"]),
        new("react", "React components · W3Schools", "https://www.w3schools.com/react/react_components.asp",
            @"\breact\b|رياكت", ["React", "components"]),
        new("python", "Python introduction · W3Schools", "https://www.w3schools.com/python/python_intro.asp",
            @"\bpython\b|بايثون", ["Python"]),
        new("star", "Interview examples and STAR · National Careers Service", "https://nationalcareers.service.gov.uk/careers-advice/interview-advice/the-star-method",
            @"\bstar\b|situation.*task|structur.*answer|دورك الشخصي|نتيجة.*(?:واضحة|قابلة)|مثال.*(?:محدد|واقعي)|ترتيب.*إجاب|هيكلة", ["star", "interview"]),
        new("delivery", "Speaking and preparing for interviews · National Careers Service", "https://nationalcareers.service.gov.uk/careers-advice/interview-advice/",
            @"delivery|pacing|paus|speaking|إلقاء|الإلقاء|وقفات|وتيرة|سرعة الكلام|نبرة", ["interview", "speaking"]),
        new("language-en", "Keeping a conversation going · British Council", "https://learnenglish.britishcouncil.org/free-resources/speaking/b1/keeping-conversation-going",
            @"english.*(?:language|speaking)|لغة.*إنجليزي|مفردات.*إنجليزي", ["english", "conversation"]),
        new("interview-behavior", "Real interview questions · National Careers Service", "https://nationalcareers.service.gov.uk/careers-advice/top-10-interview-questions",
            @"teamwork|conflict|leadership|prioriti[sz]|time management|confidence|behavioral|behavioural|salary|tell me about yourself|خلاف|قيادة|أولويات|ثقة|عرّف.*نفس|عرف.*نفس|راتب|عمل.*جماعي", ["interview", "questions", "skills"]),
        new("cv", "Writing a CV · National Careers Service", "https://nationalcareers.service.gov.uk/careers-advice/cv-sections",
            @"\bcv\b|résumé|\bresume\b|سيرة ذاتية|السيرة الذاتية", ["cv", "resume"]),
        new("research", "Find a lesson for this technical skill", "", "(?!)", [])
    }.Select(topic => topic with { OfficialAlternatives = topic.Id switch
    {
        "sql-joins" => ["https://learn.microsoft.com/en-us/training/modules/query-multiple-tables-with-joins/3b-outer-joins"],
        "sql-grouping" => ["https://learn.microsoft.com/en-us/sql/t-sql/queries/select-group-by-transact-sql"],
        "sql-table" or "sql-alter" => ["https://learn.microsoft.com/en-us/sql/t-sql/statements/create-table-transact-sql"],
        "sql-types" => ["https://learn.microsoft.com/en-us/sql/t-sql/data-types/data-types-transact-sql"],
        "sql-identity" => ["https://learn.microsoft.com/en-us/sql/t-sql/statements/create-table-transact-sql-identity-property"],
        "css-layout" => ["https://developer.mozilla.org/en-US/docs/Web/CSS/Guides/Grid_layout/Relationship_with_other_layout_methods"],
        "js-promises" => ["https://developer.mozilla.org/en-US/docs/Web/JavaScript/Guide/Using_promises"],
        "js-closures" => ["https://developer.mozilla.org/en-US/docs/Web/JavaScript/Guide/Closures"],
        "js-async" => ["https://developer.mozilla.org/en-US/docs/Web/JavaScript/Reference/Statements/async_function"],
        "react-state" => ["https://react.dev/learn/sharing-state-between-components"],
        "react" => ["https://react.dev/learn/your-first-component"],
        "git-merge" => ["https://git-scm.com/book/en/v2/Git-Branching-Basic-Branching-and-Merging"],
        "http-status" => ["https://developer.mozilla.org/en-US/docs/Web/HTTP/Reference/Status"],
        "python-errors" => ["https://docs.python.org/3/tutorial/errors.html"],
        "python-data" or "python-dicts" or "python-sets" or "python-tuples" => ["https://docs.python.org/3/tutorial/datastructures.html"],
        _ => null
    }}).ToArray();

    public static string[] TopicIds => Topics.Select(topic => topic.Id).ToArray();
    public static bool IsKnown(string? id) => Topics.Any(topic => topic.Id == id);
    public static LearningTopic? ById(string? id) => Topics.FirstOrDefault(topic => topic.Id == id);
    public static LearningTopic? Match(string? text) => Topics.FirstOrDefault(topic => Regex.IsMatch(text ?? "", topic.Match,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)));

    public static LearningTopic? ForTask(TrainingItem item)
        => ForTaskTopics(item).FirstOrDefault();

    public static bool IsLanguageTraining(TrainingItem item) => item.Category == "Language practice" || item.VideoTopic == "language-en" ||
        Regex.IsMatch(item.Title, @"\bterminology\b|مصطلحات", RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100)) &&
        Regex.IsMatch(item.Description ?? "", @"\b(?:rewrite|wording|phrases|unclear|vague)\b|صياغة|غامض", RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100));

    public static LearningTopic[] ForTaskTopics(TrainingItem item)
    {
        if (item.RelatedTasks is { Count: > 0 })
            return item.RelatedTasks.SelectMany(ForTaskTopics).DistinctBy(topic => topic.Url.Length > 0 ? topic.Url : topic.Id).ToArray();
        if (IsLanguageTraining(item)) return [ById("language-en")!];
        if (item.Category == "Speaking practice" && item.VideoTopic == "delivery") return [ById("delivery")!];
        var text = $"{item.Title} {item.Description?.Split('\n', 2)[0]}";
        var matched = Topics.Where(topic => Regex.IsMatch(text, topic.Match, RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100))).ToArray();
        var specific = matched.Where(topic => !topic.InterviewSkill && topic.Id is not ("sql" or "csharp" or "javascript" or "react" or "python" or "aspnet" or "java")).ToArray();
        if (specific.Any(topic => topic.Id == "dependency-lifetimes")) specific = specific.Where(topic => topic.Id != "dependency-injection").ToArray();
        if (specific.Length > 0) return specific.DistinctBy(topic => topic.Available ? TrainingLessons.CanonicalUrl(topic.Url) : topic.Id).ToArray();
        var inferred = matched.FirstOrDefault();
        var saved = ById(item.VideoTopic);
        // A broad legacy label must not replace a concrete skill such as JOINs.
        var chosen = saved is not null && saved.Id is not ("star" or "delivery" or "cv" or "sql" or "language-en") ? saved :
            inferred ?? saved ?? (item.Category == "Speaking practice" ? ById("delivery") : null);
        return chosen is null ? [] : [chosen];
    }

    public static bool IsInterviewTraining(TrainingItem item)
    {
        // Technical words inside a language/delivery exercise do not turn it into a coding assessment.
        if (IsLanguageTraining(item) ||
            item.Category == "Speaking practice" && item.VideoTopic == "delivery") return true;
        var topics = ForTaskTopics(item);
        return topics.Length > 0 ? topics.All(topic => topic.InterviewSkill) :
            item.Category is "Speaking practice" or "Language practice" || item.InterviewType is "hr" or "behavioral" ||
            item.InterviewType != "technical" && !Regex.IsMatch(string.Join(' ', item.Objectives),
                @"\b(?:code|coding|programming|database|api|algorithm|docker|kubernetes|typescript|node\.?js|sql|javascript|python|java|C#)\b|برمجة|كود|قواعد البيانات", RegexOptions.IgnoreCase);
    }

    public static TrainingVideo Resource(LearningTopic topic, string? language) => new(topic.Title, topic.Url,
        Language: "en", Reason: Localization.UiLanguage.IsArabic(language)
            ? (topic.Url.Contains("w3schools.com") ? "درس W3Schools عن نفس المهارة. المحتوى بالإنجليزية." : "مصدر عن نفس المهارة. المحتوى بالإنجليزية.")
            : (topic.Url.Contains("w3schools.com") ? "W3Schools lesson for this skill. Source content is in English." : "Learning resource for this skill. Source content is in English."));
}
