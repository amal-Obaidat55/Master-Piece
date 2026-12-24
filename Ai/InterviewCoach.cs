using System.Text.Json;
using System.Text;
using System.Text.RegularExpressions;
using SpeakUp.Localization;
using SpeakUp.Models;

namespace SpeakUp.Ai;

public sealed record CoachTurn(string? Question, string? Answer, string[]? VideoUrls = null, string? VideoTopic = null,
    string? ResourceLanguage = null);
public sealed record CoachSection(string Heading, IReadOnlyList<string> Points);
public sealed record CoachReply(string Answer, string Language, IReadOnlyList<TrainingVideo> Resources, IReadOnlyList<CoachSection> Sections,
    string? VideoSearchUrl = null, string? ResourceLanguage = null, string? VideoTopic = null,
    string? PracticeQuestion = null, CoachMockState? Mock = null);

public sealed partial class PracticeAi
{
    private static readonly JsonSerializerOptions CoachResponseJson = new(JsonSerializerDefaults.Web);
    private static readonly JsonElement CoachSchema = JsonDocument.Parse("""
        {
          "type": "object",
          "properties": {
            "area": {"type": "string", "enum": ["cv", "interview", "training", "job_search", "expert", "about", "clarify", "outside"]},
            "sections": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {"heading": {"type": "string"}, "points": {"type": "array", "items": {"type": "string"}}},
                "required": ["heading", "points"],
                "additionalProperties": false
              }
            },
            "topics": {"type": "array", "items": {"type": "string"}}
          },
          "required": ["area", "sections", "topics"],
          "additionalProperties": false
        }
        """).RootElement;

    public async Task<CoachReply?> Coach(string question, string preference, string defaultLanguage,
        IReadOnlyList<CoachTurn> history, CoachCandidateProfile candidate, bool wantsVideo, IReadOnlyList<string> planVideoUrls,
        CoachVideoSearch videoSearch, OfficialResourceService officialResources, CancellationToken token, Func<CoachSection, string, Task>? onSection = null,
        TrainingResearchService? research = null, CoachSession? session = null)
    {
        var safeQuestion = RemoveContactDetails(question);
        var language = ExplicitReplyLanguage(question) ?? DetectCoachLanguage(question.Split('\n', 2)[0]) ?? DetectCoachLanguage(question)
            ?? (preference is "ar" or "en" ? preference : defaultLanguage);
        var priorVideo = wantsVideo && AnotherVideo().IsMatch(question) ? history.LastOrDefault() : null;
        var videoLanguage = ExplicitVideoLanguage(question) ??
            (priorVideo?.ResourceLanguage is "ar" or "en" ? priorVideo.ResourceLanguage : language);
        // These are complete, known intents. Never infer one from a keyword in a longer request.
        var starter = question.Trim().TrimEnd('.', '!', '?', '؟').TrimEnd().ToLowerInvariant();
        if (starter is "hi" or "hello" or "مرحبا" or "مرحبًا" or "مرحباً" or "أهلًا" or "أهلا" or "اهلا" or "السلام عليكم")
            return CoachScopeReply("about", language);
        var role = CoachProfileText(candidate.TargetRole, 100);
        var mock = session?.Mock is { Question.Length: > 0 and <= 700 } active ? active : null;
        if (IsMockStart(starter)) return StartCoachMock(language, role, session?.Asked);
        if (mock is not null && IsMockStop(starter))
            return await SummarizeCoachMock(mock.Language == "en" ? "en" : "ar", MockTurns(mock), null, token);
        if (IsPracticeRequest(starter)) return CoachPractice(language, role, session?.Asked);
        if (starter is "explain the star method" or "اشرح طريقة star")
            return CoachStar(language);
        if (CvVideoRequest().IsMatch(question))
        {
            var videos = await videoSearch.Find(["cv"], videoLanguage,
                history.SelectMany(turn => turn.VideoUrls ?? []).Concat(planVideoUrls), MultipleVideos().IsMatch(question) ? 2 : 1, token);
            var practice = CoachStarter(language, "Practice with a CV video", "تدرّب مع فيديو عن السيرة الذاتية",
                "Pick one bullet from your CV. Rewrite it as an action, what you worked on, and the outcome you can verify. Compare the original and revised versions after watching.",
                "اختر نقطة من سيرتك الذاتية. أعد صياغتها بفعل واضح، وحدّد ما عملت عليه، والنتيجة التي تستطيع إثباتها. بعد الفيديو قارن بين الصياغتين: أيهما توضّح مساهمتك أسرع؟");
            return practice with { Resources = videos.Videos, VideoSearchUrl = videos.SearchUrl, ResourceLanguage = videoLanguage, VideoTopic = "cv" };
        }
        if (starter is "suggest a training video" or "اقترح فيديو للتدريب")
        {
            var selection = await videoSearch.Find(["interview-basics"], language,
                history.SelectMany(turn => turn.VideoUrls ?? []).Concat(planVideoUrls), 1, token);
            var exercise = CoachStarter(language, "Practice with the video", "تدرّب مع الفيديو",
                "Pause at the first interview question and answer aloud before comparing your answer with the example.",
                "أوقف الفيديو عند أول سؤال مقابلة، وأجب بصوتك قبل أن تقارن إجابتك بالمثال.");
            return exercise with { Resources = selection.Videos, VideoSearchUrl = selection.SearchUrl,
                ResourceLanguage = language, VideoTopic = "interview-basics" };
        }
        // Anything else typed during a practice interview is the answer to the open question.
        if (mock is not null && !wantsVideo) return await AnswerCoachMock(mock, question, role, session?.Asked, token);
        var recent = history.TakeLast(6).ToArray();
        var requestedTopic = LearningResources.Match(question);
        var codingQuestion = requestedTopic is { InterviewSkill: false } || Regex.IsMatch(safeQuestion,
            @"typescript|kubernetes|docker|node\.?js|rust|golang|\bcode\b|كود|برمجة", RegexOptions.IgnoreCase);
        var requestedResource = !wantsVideo && (RequestsResource().IsMatch(question) || codingQuestion);
        if (requestedResource && requestedTopic is null)
            requestedTopic = recent.Reverse().Select(turn => LearningResources.Match(turn.Question)).FirstOrDefault(topic => topic is not null);
        var reference = requestedResource && requestedTopic is not null ? await officialResources.Read(requestedTopic, token) : null;
        if (reference is null && requestedResource && research is not null && codingQuestion)
            reference = (await research.Resolve(new TrainingItem(-1, null, Limit(safeQuestion, 200), Limit(safeQuestion, 1400),
                "Technical practice", null, "not_started", "research", language, "technical"), token)).FirstOrDefault();
        var candidateContext = candidate with
        {
            TargetRole = CoachProfileText(candidate.TargetRole, 100),
            ProfileSummary = CoachProfileText(candidate.ProfileSummary, 300),
            LatestPracticeRole = CoachProfileText(candidate.LatestPracticeRole, 100),
            LatestWeaknesses = CoachProfileText(candidate.LatestWeaknesses, 1800),
            CurrentTraining = CoachProfileText(candidate.CurrentTraining, 2400),
            LatestLanguageLevel = candidate.LatestLanguageLevel is "strong" or "developing" or "insufficient"
                ? candidate.LatestLanguageLevel : null
        };
        var sentSections = 0;
        async Task StreamCompletedSections(string partial)
        {
            foreach (var section in CompletedCoachSections(partial).Skip(sentSections))
            {
                await onSection!(section, language);
                sentSections++;
            }
        }

        var result = await ollama.Generate<CoachOutput>(CoachSchema, InterviewCoachPolicy.Answer, new
        {
            replyLanguage = language, question = safeQuestion, candidate = candidateContext, videoRequest = wantsVideo, videoLanguage,
            supportedLearningTopics = LearningResources.TopicIds,
            referenceSource = reference is null ? null : new { title = reference.Topic.Title, url = reference.Topic.Url, content = reference.Text[..Math.Min(8000, reference.Text.Length)] },
            priorVideoTopic = CoachVideoSearch.IsKnownTopic(priorVideo?.VideoTopic) ? priorVideo!.VideoTopic : null,
            history = recent.Select(turn => new
            {
                question = Limit(RemoveContactDetails(turn.Question), 1_200),
                answer = Limit(RemoveContactDetails(turn.Answer), 1_600)
            })
        }, token, outputBudget: 1_650, timeoutSeconds: 105, preferredModel: ollama.CoachModel,
            onProgress: onSection is null || reference is not null ? null : StreamCompletedSections);
        if (reference is not null && result is not null)
        {
            result = await ollama.Generate<CoachOutput>(CoachSchema,
                InterviewCoachPolicy.Answer + "\nFact-check and correct the draft against referenceSource before replying. Preserve accurate sample answers. Correct any false analogy or unsupported claim. In SQL, LEFT JOIN is not UNION; unmatched right-side columns are NULL and joins can preserve duplicates. Return the corrected final reply only using the schema.",
                new { replyLanguage = language, question = safeQuestion, draft = result.Value.Output,
                    referenceSource = reference.Text, supportedLearningTopics = LearningResources.TopicIds },
                token, outputBudget: 1650, timeoutSeconds: 70, preferredModel: ollama.EvaluationModel);
        }
        var area = result?.Output.Area;
        if (area is "about" or "clarify" or "outside") return CoachScopeReply(area, language);
        if (!IsCareerArea(area)) return null;
        var sections = NormalizeCoachSections(result?.Output.Sections,
            string.Join(' ', history.TakeLast(6).Select(turn => turn.Question).Append(question)));
        var answer = CoachPlainText(sections);
        if (answer.Length == 0) return null;

        var topics = result?.Output.Topics ?? [];
        if (wantsVideo)
        {
            var videoTopics = requestedTopic is not null ? [requestedTopic.Id] : CoachVideoSearch.IsKnownTopic(priorVideo?.VideoTopic) ? [priorVideo!.VideoTopic!]
                : topics.Where(CoachVideoSearch.IsKnownTopic).ToArray();
            if (videoTopics.Length == 0) videoTopics = [area == "cv" ? "cv" : area == "job_search" ? "job-search" : "interview-basics"];
            var seenUrls = history.SelectMany(turn => (turn.VideoUrls ?? []).Take(3)).Concat(planVideoUrls);
            var videos = await videoSearch.Find(videoTopics, videoLanguage, seenUrls, MultipleVideos().IsMatch(question) ? 2 : 1, token);
            if (videos.Videos.Count == 0)
            {
                var fallback = language == "ar"
                    ? "لم أجد فيديو موثوقًا يطابق الموضوع واللغة. الرابط التالي للبحث، وليس توصية بفيديو محدّد."
                    : "No verified video matched the topic and language. The following link is a search, not a recommendation of a specific video.";
                sections = [.. sections, new CoachSection(language == "ar" ? "البحث عن فيديو" : "Find a video", [fallback])];
                answer = CoachPlainText(sections);
            }
            var videoResources = videos.Videos.ToList();
            if (requestedTopic is not null && await officialResources.Read(requestedTopic, token) is { } videoReference)
                videoResources.Add(LearningResources.Resource(videoReference.Topic, language));
            return new(answer, language, videoResources, sections, videos.SearchUrl, videoLanguage, videoTopics[0]);
        }

        var resources = new List<TrainingVideo>();
        if (reference is not null) resources.Add(LearningResources.Resource(reference.Topic, language));
        if (requestedResource)
        {
            var matches = requestedTopic is not null ? new[] { requestedTopic.Id } : topics.Where(LearningResources.IsKnown).Take(2);
            foreach (var id in matches.Distinct())
                if (LearningResources.ById(id) is { } topic && await officialResources.Read(topic, token) is { } verifiedReference)
                    if (resources.All(resource => resource.Url != verifiedReference.Topic.Url))
                        resources.Add(LearningResources.Resource(verifiedReference.Topic, language));
            if (resources.Count == 0)
            {
                sections = [.. sections, new CoachSection(language == "ar" ? "مصدر التعلّم" : "Learning source",
                    [language == "ar" ? "لم أتمكن من التحقق من درس يطابق هذا الطلب. في البرمجة نفضّل W3Schools، وإذا لم يغطِّ الموضوع نستخدم التوثيق الرسمي للأداة. حدّد اسم الأداة والمفهوم حتى نختار مصدرًا دقيقًا."
                        : "I could not verify a matching lesson. Coding uses W3Schools first, then the tool's official documentation. Specify the tool and concept for a precise match."] )];
                answer = CoachPlainText(sections);
            }
        }
        return new(answer, language, resources, sections);
    }

    private static bool IsCareerArea(string? area) => area is "cv" or "interview" or "training" or "job_search" or "expert";

    private static CoachSection[] CompletedCoachSections(string partial)
    {
        var sections = new List<CoachSection?>();
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(partial), isFinalBlock: false, state: default);
        var inSections = false;
        string? area = null;
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.PropertyName && reader.CurrentDepth == 1)
            {
                var name = reader.GetString();
                if (!reader.Read()) break;
                inSections = name == "sections" && reader.TokenType == JsonTokenType.StartArray;
                if (name == "area" && reader.TokenType == JsonTokenType.String) area = reader.GetString();
            }
            else if (inSections && reader.CurrentDepth == 2 && reader.TokenType == JsonTokenType.StartObject)
            {
                if (!JsonDocument.TryParseValue(ref reader, out var complete)) break;
                using (complete)
                    sections.Add(complete.RootElement.Deserialize<CoachSection>(CoachResponseJson));
            }
        }
        return IsCareerArea(area) ? NormalizeCoachSections(sections) : [];
    }

    // The model still writes results such as "cut errors by 30%" into sample answers despite being told not to.
    // A percentage the candidate never mentioned becomes a blank for them to fill with a true one.
    private static string HideInventedFigures(string point, string said) =>
        System.Text.RegularExpressions.Regex.Replace(point, @"\d+(?:[.,٫]\d+)?\s*[%٪]", figure =>
            said.Contains(figure.Value, StringComparison.Ordinal) ? figure.Value
                : UiLanguage.HasArabicLetters(point) ? "[النسبة]" : "[percentage]");

    private static CoachReply CoachStarter(string language, string heading, string arabicHeading, string point, string arabicPoint)
    {
        CoachSection[] sections = [new(language == "ar" ? arabicHeading : heading, [language == "ar" ? arabicPoint : point])];
        return new(CoachPlainText(sections), language, [], sections);
    }

    private static CoachReply CoachStar(string language)
    {
        CoachSection[] sections = language == "ar" ?
        [
            new("طريقة STAR", ["الموقف: اذكر أين حدثت القصة ولماذا كانت مهمة. المهمة: وضّح ما كان مطلوبًا منك. الإجراء: اشرح ما فعلته أنت ولماذا. النتيجة: اذكر ما تغيّر، وأضف رقمًا موثوقًا إن وُجد."]),
            new("مثال افتراضي", ["اقترب موعد تسليم مشروع الفريق وكانت ملفاتنا متفرّقة. كان دوري توحيد النسخة النهائية. أعددت قائمة بالملفات الناقصة ووزّعت مسؤولية مراجعتها، ثم راجعت النسخة النهائية مع الفريق. سلّمنا نسخة واحدة في الموعد."]),
            new("جرّبها", ["اختر موقفًا حقيقيًا من العمل أو الجامعة أو التطوّع. قدّم إجابتك خلال دقيقة، وخصّص معظم الوقت للخطوات التي اتخذتها شخصيًا."])
        ] :
        [
            new("The STAR method", ["Situation: give the context. Task: say what you owned. Action: explain what you personally did and why. Result: describe what changed. Use a number if you can verify it."]),
            new("Hypothetical example", ["Our team's project deadline was approaching, and files were scattered. I was responsible for the final submission. I listed the missing files, assigned a reviewer to each, and checked the combined version with the team. We submitted one consolidated version on time."]),
            new("Try it", ["Pick a real experience from work, school, or volunteering. Give yourself one minute and spend most of it explaining your own actions."])
        ];
        return new(CoachPlainText(sections), language, [], sections);
    }

    private static CoachSection[] NormalizeCoachSections(IReadOnlyList<CoachSection?>? sections, string said = "") => (sections ?? [])
        .OfType<CoachSection>()
        .Select(section => new CoachSection(CleanCoachText(section.Heading, 80),
            (section.Points ?? []).Select(point => HideInventedFigures(CleanCoachText(point, 720), said)).Where(point => point.Length > 0).Take(4).ToArray()))
        .Where(section => section.Points.Count > 0)
        // The model sometimes leaves a heading empty; the advice under it is still worth showing.
        .Select(section => section.Heading.Length > 0 ? section
            : section with { Heading = UiLanguage.HasArabicLetters(section.Points[0]) ? "نصيحة" : "Advice" })
        .Take(5).ToArray();

    private static string CleanCoachText(string? text, int maximum) =>
        Limit(CoachMarker().Replace(Whitespace().Replace(CoachUrl().Replace(RemoveContactDetails(text), "").Replace("**", ""), " ").Trim(), ""),
            maximum);

    private static string? CoachProfileText(string? text, int maximum)
    {
        var cleaned = Limit(Whitespace().Replace(CoachUrl().Replace(ContactDetails().Replace(text ?? "", ""), ""), " ").Trim(), maximum);
        return cleaned.Length == 0 ? null : cleaned;
    }

    private static string CoachPlainText(IEnumerable<CoachSection> sections) =>
        string.Join("\n\n", sections.Select(section => section.Heading + "\n" +
            string.Join("\n", section.Points.Select(point => "- " + point))));

    private static string? DetectCoachLanguage(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = CoachUrl().Replace(ContactDetails().Replace(text, ""), "");
        var arabic = text.Count(character => character is >= '\u0620' and <= '\u063f' or >= '\u0641' and <= '\u064a');
        var latin = text.Count(character => character is >= 'A' and <= 'Z' or >= 'a' and <= 'z');
        // Short English terms like STAR or SQL frequently appear inside Arabic questions.
        return arabic >= 2 && arabic * 2 >= latin ? "ar" : latin > 0 ? "en" : arabic > 0 ? "ar" : null;
    }

    private static CoachReply CoachScopeReply(string area, string language)
    {
        var arabic = language == "ar";
        var answer = (area, arabic) switch
        {
            ("clarify", true) => "ما الجزء الذي تحتاج إلى مساعدة فيه في رحلتك المهنية؟ مثلًا: السيرة الذاتية، أو مقابلة، أو متابعة طلب توظيف.",
            ("clarify", false) => "Which part of your job search would you like help with? For example, your CV, an interview, or following up on an application.",
            ("about", true) => "أهلًا! أستطيع مساعدتك في السيرة الذاتية والتقديم، والتدريب على المقابلات، وخطة التدريب، والبحث عن عمل، والتحضير لجلسة مع خبير.",
            ("about", false) => "Hi! I can help with CVs and applications, interview practice, training plans, job searches, and preparing for an expert session.",
            (_, true) => "هذا الطلب خارج نطاق SpeakUp. أستطيع مساعدتك في السيرة الذاتية والتقديم، والمقابلات، والتدريب، والبحث عن عمل، والتحضير لجلسة مع خبير.",
            _ => "This request is outside SpeakUp’s scope. I can help with CVs and applications, interviews, training, job searches, or preparing for an expert session."
        };
        return new(answer, language, [], []);
    }

    private sealed record CoachOutput(string? Area, CoachSection?[]? Sections, string[]? Topics);

    internal static bool WantsCoachVideo(string question, IReadOnlyList<CoachTurn> history) => VideoRequest().IsMatch(question) ||
        (AnotherVideo().IsMatch(question) && history.LastOrDefault()?.VideoUrls?.Any(url => CoachVideoSearch.ResourceKey(url) is not null) == true);

    private static string? ExplicitVideoLanguage(string question)
    {
        var match = VideoLanguageMention().Matches(question).LastOrDefault();
        return match is null ? null : match.Groups["arabic"].Success ? "ar" : "en";
    }

    private static string? ExplicitReplyLanguage(string question)
    {
        var match = ReplyLanguageMention().Matches(question).LastOrDefault();
        return match is null ? null : match.Groups["arabic"].Success ? "ar" : "en";
    }

    [GeneratedRegex(@"\b(?:videos?|youtube|clips?)\b|فيديو|يوتيوب|مقطع", RegexOptions.IgnoreCase)]
    private static partial Regex VideoRequest();

    [GeneratedRegex(@"^\s*(?:(?:(?:بدي|ممكن|اعطيني|أعطيني|هات)\s+)?(?:كمان\s+)?(?:فيديو(?:هات|ين)?|مقطع|مقاطع)\s+(?:(?:بس\s+)?(?:تكون|يكون)\s+)?(?:عن\s+|في\s+|بال\s*|على\s+)?(?:[Cc][Vv]|السيرة الذاتي[ةه]|السيفي|السي في)|(?:please\s+)?(?:suggest\s+|give me\s+)?(?:more\s+)?videos?\s+(?:on|about|for)\s+(?:my\s+|a\s+)?(?:cv|résumé|resume)(?:\s+writing)?)(?:\s+(?:please|in (?:Arabic|English)|بالعربي(?:ة)?|بال[إأا]نجليزي(?:ة)?))?[\s.!?؟]*$", RegexOptions.IgnoreCase)]
    private static partial Regex CvVideoRequest();

    [GeneratedRegex(@"\b(?:videos|clips)\b|فيديوهات|فيديوين|مقاطع|فيديوات", RegexOptions.IgnoreCase)]
    private static partial Regex MultipleVideos();

    [GeneratedRegex(@"^\s*(?:(?:(?:طيب|تمام)\s+)?(?:اعطيني|هات|بدي)\s+)?(?:غيره|غيرها|واحد ثاني|واحد تاني|كمان واحد|شي ثاني|شي تاني|شيء آخر|another(?: one)?|one more|a different one|something else)(?:\s+(?:please|(?:باللغة\s+)?ب?العربي(?:ة)?|ب?ال[إأا]نجليزي(?:ة)?|in (?:Arabic|English)))?[\s؟?.!]*$", RegexOptions.IgnoreCase)]
    private static partial Regex AnotherVideo();

    [GeneratedRegex(@"(?<arabic>\bin Arabic\b|\bArabic[- ]language\b|\bArabic\s+(?:videos?|clips?)\b|بالعربي(?:ة)?|باللغة العربية|فيديو\s+عربي)|(?<english>\bin English\b|\bEnglish[- ]language\b|\bEnglish\s+(?:videos?|clips?)\b|بال[إأا]نجليزي(?:ة)?|باللغة ال[إأا]نجليزية|فيديو\s+[إأا]نجليزي)", RegexOptions.IgnoreCase)]
    private static partial Regex VideoLanguageMention();

    [GeneratedRegex(@"(?:\b(?:answer|reply|respond|explain)\s+(?:me\s+)?in\s+|(?:جاوبني|ردّ?|اشرحلي)\s+)(?:(?<arabic>Arabic|بالعربي(?:ة)?)|English|بال[إأا]نجليزي(?:ة)?)", RegexOptions.IgnoreCase)]
    private static partial Regex ReplyLanguageMention();

    [GeneratedRegex(@"(?:videos?|links?|resources?|guides?|documentation|documents?|docs?|references?|youtube)\b|فيديو|يوتيوب|روابط|رابط|مصادر|شاهد|أحضر|احضر|اتفرج|دليل|توثيق|وثائق|دكيومنت|دوكيومنت|مصدر|مرجع", RegexOptions.IgnoreCase)]
    private static partial Regex RequestsResource();

    [GeneratedRegex(@"(?:https?://|www\.)\S+", RegexOptions.IgnoreCase)]
    private static partial Regex CoachUrl();

    [GeneratedRegex(@"^(?:#{1,6}|[-*•]|\d+[.)])\s+")]
    private static partial Regex CoachMarker();
}
