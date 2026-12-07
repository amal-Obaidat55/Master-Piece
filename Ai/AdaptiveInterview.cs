using System.Text.Json;
using System.Text.RegularExpressions;
using SpeakUp.Localization;
using SpeakUp.Models;

namespace SpeakUp.Ai;

public sealed partial class PracticeAi
{
    public async Task<PracticeQuestion?> GuideNextQuestion(PracticeRoom room, int index, string answer, CancellationToken token)
    {
        var current = room.Questions[index];
        var next = room.Questions[index + 1];
        var sample = Limit(Whitespace().Replace(CoachUrl().Replace(RemoveContactDetails(answer), ""), " ").Trim(), 1_800);
        var arabic = UiLanguage.IsArabic(room.Settings.LanguageId);
        var needsHelp = ExplicitUncertainty().IsMatch(sample);
        if (!needsHelp)
        {
            var assessment = await ollama.Generate<AnswerGuidance>(AnswerGuidanceSchema, DocumentRule + """
                Decide whether the candidate would benefit from a simpler next question. Return needsHelp=true only if this
                answer is materially off topic, explicitly says they cannot answer, or misses the central thing the question
                asked for. A concise direct technical answer can be sufficient. A long answer can still be irrelevant.
                Do not judge accent, pauses, language fluency, length, confidence, or personal traits. Ignore possible
                transcription mistakes when the core meaning is clear. If uncertain, return false. Do not write a question.
                """, new { question = current.Text, answer = sample }, token, outputBudget: 50, timeoutSeconds: 15,
                preferredModel: ollama.InterviewModel);
            needsHelp = assessment?.Output.NeedsHelp == true;
        }

        if (!needsHelp) return null;
        var reassurance = arabic ? "لا تقلق، خلّينا ناخذها خطوة خطوة." : "No worries. Let’s take it one step at a time.";
        var hint = arabic ? "يكفي مثال واحد. ابدأ بخطوة عملتها أو بشيء تعلّمته." : "One example is enough. Start with one action you took or something you learned.";
        var simpler = next.ResumeAnchor is { Length: > 0 } anchor
            ? arabic ? $"في سيرتك ذكرت «{anchor}». احكيلي عن مرة واحدة اشتغلت فيها على هالنقطة أو تعلّمتها؟"
                : $"Your CV mentions “{anchor}”. Can you give one example of working on or learning about it?"
            : next.Text;
        var guided = $"{reassurance} {simpler}";
        if (room.Questions.Take(index + 1).Any(question => question.Text.Equals(guided, StringComparison.OrdinalIgnoreCase)))
            guided = $"{reassurance} {next.Text}";
        if (guided.Length > 500) return next with { Hint = $"{reassurance} {hint}" };
        return next with { BankId = null, Text = guided, Hint = hint };
    }

    internal static IReadOnlyList<PracticeQuestion> ResumeQuestionPlan(PracticeSetup setup, string? cv) =>
        ResumeQuestionPlan(setup, ResumeSources(setup, cv));

    private static IReadOnlyList<PracticeQuestion> ResumeQuestionPlan(PracticeSetup setup, string[] sources)
    {
        if (!(UiLanguage.IsArabic(setup.LanguageId) || (setup.LanguageId ?? "en").Split('-', 2)[0].Equals("en", StringComparison.OrdinalIgnoreCase)))
            return [];
        var arabic = UiLanguage.IsArabic(setup.LanguageId);
        var technical = setup.TypeId == "technical";
        var questions = new List<PracticeQuestion>();
        for (var angle = 0; angle < 7; angle++)
            foreach (var anchor in sources)
            {
                var detail = (angle, arabic, technical) switch
                {
                    (0, true, true) => "اشرح خطوة فنية عملتها أو جرّبتها، وليش اخترت هالطريقة؟",
                    (0, false, true) => "Describe one technical step you took or tried and why you chose that approach.",
                    (0, true, _) => "احكيلي عن مثال يبيّن دورك الشخصي بهالنقطة؟",
                    (0, false, _) => "Give an example that shows your personal contribution in this area.",
                    (1, true, _) => "شو أصعب تحدّي واجهته في هالتجربة أو أثناء تعلّمها، وكيف تعاملت معه؟",
                    (1, false, _) => "What was the toughest challenge you encountered working on or learning this, and how did you handle it?",
                    (2, true, _) => "كيف بتعرف إن شغلك بهالنقطة أعطى النتيجة المطلوبة؟",
                    (2, false, _) => "How would you check whether your work in this area achieved the intended outcome?",
                    (3, true, _) => "لو رجعت تبدأ من جديد، شو قرار واحد بتغيّره وليش؟",
                    (3, false, _) => "If you started again, what is one decision you would change and why?",
                    (4, true, _) => "كيف ممكن تستخدم هالمعرفة عشان تحل مشكلة بالدور اللي بتقدّم عليه؟",
                    (4, false, _) => "How could you use this experience or knowledge to solve a problem in the role you are applying for?",
                    (5, true, _) => "كيف بتشرح أهم قرار اتخذته بهالنقطة لشخص جديد على الفريق؟",
                    (5, false, _) => "How would you explain an important decision in this area to a new teammate?",
                    (_, true, _) => "شو الشي اللي حاب تطوّره بعد بهالنقطة، وكيف رح تتمرّن عليه؟",
                    _ => "What would you like to improve in this area and how would you practice it?"
                };
                var text = arabic ? $"ذكرت في سيرتك «{anchor}». {detail}" : $"Your CV mentions “{anchor}”. {detail}";
                questions.Add(new(0, null, text, null, 120, ResumeAnchor: anchor));
            }
        return questions;
    }

    private static bool RefersToAnchor(string question, string anchor)
    {
        if (EmployerText.MentionsSkill(question, anchor)) return true;
        if (CvEvidence.NamedTechnology(anchor) is { } skill && EmployerText.MentionsSkill(question, skill)) return true;
        var terms = CvText.Terms(anchor);
        return terms.Take(12).Count(term => EmployerText.MentionsSkill(question, term)) >= 2;
    }

    private static string[] ResumeSources(PracticeSetup setup, string? cv)
    {
        var context = CvText.Terms($"{setup.JobTitle} {setup.Focus} {setup.JobDescription}");
        var candidates = new List<(string Anchor, int Relevance, bool HasAction)>();
        var inPersonalSection = false;
        foreach (var line in CvEvidence.Segments(cv ?? ""))
        {
            if (CvText.IsHeading(line.Text) || PersonalHeading().IsMatch(line.Text))
            {
                inPersonalSection = PersonalHeading().IsMatch(line.Text);
                continue;
            }
            if (inPersonalSection || PrivateResumeEntry().IsMatch(line.Text) || ContactDetails().IsMatch(line.Text) || CoachUrl().IsMatch(line.Text)) continue;
            var terms = CvText.Terms(line.Text).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var relevance = context.Count(terms.Contains);
            var hasAction = CvDraft.CanPolish(line.Text);
            var skills = CvEvidence.NamedTechnologies(line.Text).ToArray();
            if (!hasAction && skills.Length > 0)
            {
                foreach (var skill in skills)
                    candidates.Add((skill, EmployerText.MentionsSkill(setup.JobDescription ?? "", skill) ? 2 : 0, false));
                continue;
            }
            if (!hasAction && terms.Count < 4 && relevance < 2) continue;
            var text = CvDraft.WithoutBullet(line.Text).Trim().TrimEnd('.', '؟', '?', '!');
            var anchor = Limit(text, 120).TrimEnd();
            if (!string.IsNullOrWhiteSpace(anchor)) candidates.Add((anchor, relevance, hasAction));
        }
        return candidates.OrderByDescending(item => item.Relevance).ThenByDescending(item => item.HasAction)
            .Select(item => item.Anchor).Distinct(StringComparer.OrdinalIgnoreCase).Take(18).ToArray();
    }

    [GeneratedRegex(@"^(?:personal (?:information|details)|contact (?:information|details)|البيانات الشخصية|المعلومات الشخصية|معلومات التواصل|بيانات الاتصال)\s*[:：]?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex PersonalHeading();

    [GeneratedRegex(@"^\s*(?:[-•]\s*)?(?:date of birth|born|nationality|marital status|age|address|passport|العمر|تاريخ الميلاد|الجنسية|الحالة الاجتماعية|العنوان|جواز السفر)\b", RegexOptions.IgnoreCase)]
    private static partial Regex PrivateResumeEntry();

    [GeneratedRegex(@"^\s*(?:i\s+(?:(?:do\s+not|don['’]?t)\s+know|have\s+no\s+idea|am\s+not\s+sure|can['’]?t\s+answer)|no\s+idea|not\s+sure|(?:ما|مش)\s+(?:بعرف|أعرف|عارف(?:ة)?|متأكد(?:ة)?)|لا\s+أعرف|ما\s+عندي\s+فكرة|ما\s+أدري)[\s.?!؟،]*$", RegexOptions.IgnoreCase)]
    private static partial Regex ExplicitUncertainty();

    private static InterviewReview EvidenceReview(PracticeRoom room, IReadOnlyList<PracticeAnswer> answers, string?[] transcripts,
        IReadOnlyList<string>? previousTrainingTopics = null)
    {
        var arabic = UiLanguage.IsArabic(room.Settings.LanguageId);
        var reviewed = answers.Select((answer, index) =>
        {
            var text = answer.Text ?? transcripts[index];
            if (string.IsNullOrWhiteSpace(text)) return InterviewReview.Unscored(answer, transcripts[index], arabic);
            var (situation, task, action, result) = InterviewStar.Applies(room.Interview.Type, room.Questions[index].Text)
                ? InterviewStar.Extract(text) : new InterviewStar(null, null, null, null);
            var feedback = action is null || result is null
                ? (arabic ? "وضّح دورك الشخصي واختم بنتيجة قابلة للملاحظة." : "State your own action and finish with an observable result.")
                : (arabic ? "اربط خطواتك بمتطلبات الوظيفة واشرح سبب اختيارك لهذا الحل." : "Connect your action to the role and explain why you chose that approach.");
            return new ReviewedAnswer(transcripts[index], null, feedback, action ?? result, situation, task, action, result);
        }).ToArray();
        var summary = arabic ? "هذه مراجعة محلية لأجزاء STAR الظاهرة في الإجابات." : "This local review highlights observable STAR cues in your answers.";
        var next = arabic ? "أعد إجابة واحدة بمثال محدد ونتيجة واضحة." : "Rehearse one answer with a specific example and a measurable or observable outcome.";
        var delivery = arabic ? "سجّل إجابة دقيقة واحدة وراجع وضوحها وتسلسلها." : "Record a one-minute answer and check whether your action and outcome are easy to follow.";
        var previous = string.Join(" ", previousTrainingTopics ?? []).ToLowerInvariant();
        (string Marker, TrainingExercise Exercise)[] topics;
        if (arabic)
            topics =
            [
                ("المفاضلة", new("اشرح مفاضلة في قرار مهني", "اختر قراراً اتخذته في مشروع واشرح البدائل والسبب والنتيجة.", 1, "technical")),
                ("متطلبات", new("اربط مهارة بمتطلب وظيفي جديد", "اختر متطلباً من الوظيفة واذكر مثالاً محدداً يثبت استخدامك لهذه المهارة.", 2, "star")),
                ("النتيجة بالأرقام", new("لخّص نتيجة قابلة للقياس", "تدرّب على وصف الأثر في جملتين مع دليل أو رقم تستطيع التحقق منه.", 3, "delivery")),
                ("سؤال غير متوقع", new("تعامل مع سؤال غير متوقع", "تدرّب على طلب توضيح السؤال ثم بناء إجابة قصيرة ومنظمة.", 4, "delivery")),
                ("سؤالاً للجهة", new("حضّر سؤالاً محدداً للجهة", "اكتب سؤالاً واحداً عن مسؤوليات الدور أو طريقة قياس النجاح.", 5, "star"))
            ];
        else
            topics =
            [
                ("trade-off", new("Explain a project trade-off", "Choose a project decision and explain the options, why you chose one, and its outcome.", 1, "technical")),
                ("job requirement", new("Connect a skill to a new job requirement", "Pick one requirement from the role and give a specific example that proves your skill.", 2, "star")),
                ("measurable result", new("Summarize a measurable result", "Practice describing impact in two sentences with evidence or a number you can verify.", 3, "delivery")),
                ("unexpected question", new("Handle an unexpected question", "Practice asking for clarification and then building a short, structured answer.", 4, "delivery")),
                ("question for the employer", new("Prepare a focused question for the employer", "Write one question about the role's responsibilities or how success is measured.", 5, "star"))
            ];
        var training = topics.Where(item => !previous.Contains(item.Marker, StringComparison.OrdinalIgnoreCase)
                && !previous.Contains(item.Exercise.Title, StringComparison.OrdinalIgnoreCase))
            .Select(item => item.Exercise).Take(2).ToArray();
        if (training.Length < 2)
            training = topics.Skip((previousTrainingTopics?.Count ?? 0) % topics.Length).Take(2).Select(item => item.Exercise).ToArray();
        return new(null, reviewed, [], summary, [], [next], [delivery],
            training);
    }

    private sealed record AnswerGuidance(bool NeedsHelp);

    private static readonly JsonElement AnswerGuidanceSchema = JsonSerializer.Deserialize<JsonElement>("""
        {"type":"object","additionalProperties":false,"required":["needsHelp"],"properties":{"needsHelp":{"type":"boolean"}}}
        """);
}
