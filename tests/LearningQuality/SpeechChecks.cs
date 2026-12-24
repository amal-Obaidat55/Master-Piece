using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using SpeakUp.Ai;
using SpeakUp.Models;

static class SpeechChecks
{
    private static void Check(bool value, string description)
    { if (!value) throw new Exception(description); Console.WriteLine("PASS " + description); }

    public static async Task Run(string[] args)
    {
        var environment = new HostingEnvironment { ContentRootPath = Environment.CurrentDirectory };
        var config = new ConfigurationBuilder().SetBasePath(Environment.CurrentDirectory).AddJsonFile("appsettings.json").Build();
        var speech = new EdgeTts(config, environment, NullLogger<EdgeTts>.Instance);
        JsonElement Options(string text, string language) => JsonSerializer.SerializeToElement(typeof(EdgeTts)
            .GetMethod("SpeechOptions", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(speech, [text, language]));
        const string mixed = "كيف تستخدم TypeScript للتحقق من نوع بيانات API؟ أعط مثالًا بسيطًا.";
        var options = Options(mixed, "ar");
        Check(options[0].GetProperty("Voice").GetString() == "ar-EG-SalmaNeural", "A native Arabic voice reads mixed questions first.");
        var audioText = options[0].GetProperty("Text").GetString()!;
        Check(audioText.Contains("تايب سكريبت") && audioText.Contains("إيه بي آي") && !System.Text.RegularExpressions.Regex.IsMatch(audioText, "[A-Za-z]"),
            "Technical names are spelled the way they sound.");
        Check(options.EnumerateArray().All(option => option.GetProperty("Text").GetString() == audioText), "Every voice attempt receives the entire question; English terms are never separate clips.");
        string Spoken(string text) => System.Text.RegularExpressions.Regex.Replace(Options(text, "ar")[0].GetProperty("Text").GetString()!, "[\u064B-\u0652]", "");
        Check(Spoken("ما الفرق بين INNER JOIN و LEFT JOIN في SQL Server؟") == "ما الفرق بين إنر جوين و لفت جوين في إس كيو إل سيرفر؟" &&
            Spoken("ما دور DNS في .NET؟") == "ما دور دي إن إس في دوت نت؟" && Spoken("ما Kubernetes؟") == "ما Kubernetes؟",
            "Multi-word terms and unlisted acronyms are spoken; unknown words are left alone.");
        Check(Options("حدّثنا عن موقف تعاونت فيه مع فريق.", "ar")[0].GetProperty("Voice").GetString() == "ar-EG-SalmaNeural", "Pure Arabic questions use the Arabic voice.");
        var vowelled = Options("حدّثنا عن مشروع عملت عليه. وكيف تعاملت مع فريقك؟", "ar")[0].GetProperty("Text").GetString()!;
        Check(vowelled.Contains("عَمِلْتَ") && vowelled.Contains("وَكَيْفَ") && vowelled.Contains("فَرِيقكَ") &&
            System.Text.RegularExpressions.Regex.Replace(vowelled, "[\u064B-\u0652]", "") == "حدثنا عن مشروع عملت عليه. وكيف تعاملت مع فريقك؟",
            "The audio gets diacritics without any letter or word changing.");
        Check(Options("Describe your contribution.", "en")[0].GetProperty("Voice").GetString() == "en-US-JennyNeural", "The English interview voice is unchanged.");
        var arabicQuestions = typeof(PracticeQuestion).Assembly.GetType("SpeakUp.Models.ArabicPracticeQuestions")!;
        foreach (var name in new[] { "Hr", "Technical", "JobSpecific", "All" })
        {
            var texts = (IReadOnlyList<string>)arabicQuestions.GetProperty(name)!.GetValue(null)!;
            Check(texts.All(ArabicInterviewText.IsFormal), name + " fallback questions use formal Arabic.");
        }
        Check(!ArabicInterviewText.IsFormal("كيف بتستخدم TypeScript وشو الفرق؟") && ArabicInterviewText.IsFormal(mixed), "Colloquial generated interviewer wording is rejected while English tool names remain valid.");
        var journey = new CandidateJourney(true, 7, 3, 0, true, LatestScore: 50);
        Check(journey.Step == CandidateJourneyStep.Apply && !journey.TrainingComplete && journey.NextPage.Contains("/JobSeeker/AiTrainingPlan"), "At 50%, opportunities unlock without falsely completing or removing training.");
        Check((journey with { Unlocked = false, LatestScore = 49 }).Step == CandidateJourneyStep.Training, "Below 50%, unfinished training remains the next required step.");
        var row = new PracticeRow(7, "Developer", "technical", "completed", 100, DateTime.UtcNow, null, null, null, 15, 60, true);
        var development = DevelopmentTraining.For(new(row, new() { LanguageId = "en", TypeId = "technical" },
            [new(9, null, "Explain SQL LEFT JOIN with unmatched rows.", null, 120)], 0, false, null));
        Check(development.Length > 0 && development.All(item => item.Category == "Development practice" && item.SourceQuestion == 0 && item.Evidence is null), "Strong results retain optional development without fabricating weakness evidence.");
        Check(!InterviewQuestionLogic.Natural("ذكرت في سيرتك «Contributed to sourcing features». ما الخيار التقني الآخر؟", "offer comparison"),
            "An Arabic CV quote opener is rejected even without a long English paragraph.");
        Check(!InterviewQuestionLogic.Natural("ما الفرق بين التحقق على مستوى العميل (Server-side validation) والخادم؟", "JavaScript"),
            "Arabic questions cannot label the browser as server-side validation.");
        Check(!InterviewQuestionLogic.Natural("في مشروع الإشعارات الذي ذكرته، هل استخدمت Push Notifications أم إشعارات داخلية؟", "JavaScript") &&
            !InterviewQuestionLogic.Natural("هل استخدمت Push Notifications أم إشعارات داخلية، وما هي الفروقات التي دفعتك لاتخاذ هذا القرار؟", "notifications"),
            "The notification question cannot invent a project or bundle a follow-up that assumes a decision.");
        Check(!InterviewQuestionLogic.CandidateHint("اسأل المرشح عن نوع الإشعار.") &&
            InterviewQuestionLogic.CandidateHint("ركّز على مكان ظهور الإشعار."),
            "Interview hints address the candidate, not the interviewer.");
        Check(InterviewQuestionLogic.SpecificScenario("Contributed to sourcing: offer comparison and supplier compliance checks.", 0,
            new() { LanguageId = "ar" }) == "ما أول معلومة تقارنها بين عرضين من موردين؟",
            "The Arabic sourcing fallback asks a concrete question without quoting the English CV.");

        var star = InterviewStar.Extract("عندما كنت في تدريبي تأخر المشروع. كانت مهمتي تنظيم الملفات. استخدمت قائمة مشتركة للمتابعة. تمكنا من التسليم في الموعد.");
        Check(star is { Situation: not null, Task: not null, Action: not null, Result: not null }, "A formal Arabic answer yields all four STAR parts.");
        var spoken = InterviewStar.Extract("لما كنا بتدريبي تأخر الشغل. كان لازم أرتب الملفات. سويت قائمة مشتركة للمتابعة. وبالآخر قدرنا نسلم على الموعد.");
        Check(spoken is { Situation: not null, Task: not null, Action: not null, Result: not null }, "A colloquial Arabic answer yields all four STAR parts.");
        Check(CvText.Terms("خبرة في العمل على قواعد البيانات التي تعتمد SQL") is var terms && terms.Contains("SQL") && !terms.Contains("التي") && !terms.Contains("العمل"),
            "Arabic filler words do not crowd out skills.");

        var asrCalls = 0;
        var asrText = "I did notification, because it is easy to communicate";
        using (var asrHttp = new HttpClient(new FixtureHandler(request =>
        {
            asrCalls++;
            var posted = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            Check(posted.Contains("name=language") && posted.Contains("\r\nar\r\n"), "Arabic is passed explicitly to the local transcriber.");
            return JsonSerializer.Serialize(new { text = asrText });
        })))
        using (var remoteHttp = new HttpClient(new FixtureHandler(_ => throw new InvalidOperationException("Must not forward rejected local audio"))))
        {
            var asrConfig = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
                { ["Whisper:Endpoint"] = "http://127.0.0.1:9052/transcriptions", ["OpenAI:ApiKey"] = "mock-key" }).Build();
            var localAsr = new LocalTranscription(asrHttp, asrConfig, environment, NullLogger<LocalTranscription>.Instance);
            var aiAsr = new PracticeAi(new OpenAiClient(remoteHttp, asrConfig, NullLogger<OpenAiClient>.Instance),
                new OllamaClient(asrHttp, asrConfig, NullLogger<OllamaClient>.Instance), localAsr);
            byte[] clip = [1, 2, 3]; // The fixture intercepts HTTP; no real audio or API credentials are sent.
            Check(await aiAsr.Transcribe(clip, "audio/wav", "ar-JO", default) is null,
                "A full English ASR response is not treated as the Arabic answer or forwarded remotely.");
            asrText = "أنا عملت Notifications عشان أوصّل الخبر بسرعة";
            Check(await aiAsr.Transcribe(clip, "audio/wav", "ar-JO", default) == asrText && asrCalls == 2,
                "The Arabic ASR path preserves dialect and English technology names verbatim.");
            Check(LocalTranscription.KeepsSpokenLanguage("I used JavaScript.", "en"),
                "English transcription still keeps spoken English.");
        }
        if (!args.Contains("--speech")) return;
        using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri("http://127.0.0.1:11434/"), Timeout = TimeSpan.FromMinutes(3) };
        var ollama = new OllamaClient(http, config, NullLogger<OllamaClient>.Instance);
        var ai = new PracticeAi(new OpenAiClient(http, config, NullLogger<OpenAiClient>.Instance), ollama,
            new LocalTranscription(http, config, environment, NullLogger<LocalTranscription>.Instance));
        var formal = await ai.FormalArabicQuestion(new(1, null, "شو الفرق بين TypeScript وJavaScript؟ اعطيني مثال بسيط.", null, 120), CancellationToken.None);
        Check(formal is not null && ArabicInterviewText.IsFormal(formal.Text) && formal.Text.Contains("TypeScript") && formal.Text.Contains("JavaScript"), "Live rephrasing converts a pending question to formal Arabic and preserves English names.");
        var output = Path.Combine(Path.GetTempPath(), "SpeakUp-speech-fusha");
        Directory.CreateDirectory(output);
        foreach (var (text, file) in new[] { (mixed, "mixed.mp3"), ("حدّثنا عن موقف تعاونت فيه مع فريق. ما مساهمتك، وما النتيجة؟", "arabic.mp3") })
        {
            var audio = await speech.Synthesize(text, "ar", CancellationToken.None);
            Check(audio is { Length: > 10000 }, "Live Arabic synthesis produces one playable MP3: " + file);
            await File.WriteAllBytesAsync(Path.Combine(output, file), audio!);
        }
        Console.WriteLine("Speech samples: " + output);
    }
}
