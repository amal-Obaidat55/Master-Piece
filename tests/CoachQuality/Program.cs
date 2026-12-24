// Runs the coach against the local Ollama model on a fixed set of real questions, so that a change to the
// instructions or the model can be compared with the run before it. Usage: dotnet run -- [number of questions | text to match]
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SpeakUp.Ai;
using SpeakUp.Models;

Console.OutputEncoding = Encoding.UTF8;
var cases = JsonSerializer.Deserialize<Case[]>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "questions.json")),
    new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
if (args.Length > 0) cases = int.TryParse(args[0], out var limit) ? cases.Take(limit).ToArray()
    : cases.Where(item => args.Any(text => item.Question.Contains(text, StringComparison.OrdinalIgnoreCase))).ToArray();

var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
{
    ["Ollama:Model"] = "qwen3.5:9b-q4_K_M", ["Ollama:FallbackModel"] = "qwen3.5:4b", ["Ollama:InterviewModel"] = "qwen3.5:4b"
}).Build();
HttpClient Local() => new() { BaseAddress = new Uri("http://127.0.0.1:11434/"), Timeout = TimeSpan.FromMinutes(4) };
using var cache = new MemoryCache(new MemoryCacheOptions());
// Model failures are printed, because the coach only reports them as "no reply".
using var logs = LoggerFactory.Create(builder => builder.AddSimpleConsole());
var ai = new PracticeAi(new OpenAiClient(Local(), configuration, NullLogger<OpenAiClient>.Instance),
    new OllamaClient(Local(), configuration, logs.CreateLogger<OllamaClient>()),
    new LocalTranscription(Local(), configuration, new Microsoft.Extensions.Hosting.Internal.HostingEnvironment(), NullLogger<LocalTranscription>.Instance));
var videos = new CoachVideoSearch(new HttpClient(), configuration, cache, NullLogger<CoachVideoSearch>.Instance);
var sources = new OfficialResourceService(new HttpClient(), cache, NullLogger<OfficialResourceService>.Instance);
var profile = new CoachCandidateProfile("Junior developer", null, false, null, null, null, null, 0, 0, null, null);

var passed = 0;
var report = new StringBuilder();
foreach (var item in cases)
{
    var clock = Stopwatch.StartNew();
    var reply = await ai.Coach(item.Question, "auto", item.Language, [], profile, false, [], videos, sources, CancellationToken.None);
    var problems = new List<string>();
    if (reply is null) problems.Add("no reply");
    else
    {
        var words = reply.Answer.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        if (reply.Language != item.Language) problems.Add("wrong language");
        // A declined or clarifying reply has no sections.
        if (item.Outside != (reply.Sections.Count == 0)) problems.Add(item.Outside ? "should have declined" : "declined or asked to clarify");
        if (item.Language == "ar" && ArabicInterviewText.HasDialect(reply.Answer)) problems.Add("replied in dialect");
        if (words > 220) problems.Add($"long ({words} words)");
    }
    if (problems.Count == 0) passed++;
    var line = $"{(problems.Count == 0 ? "PASS" : "FAIL")} {clock.Elapsed.TotalSeconds,5:0}s  {item.Question}  {string.Join(", ", problems)}";
    Console.WriteLine(line);
    report.AppendLine(line).AppendLine(reply?.Answer).AppendLine();
}
Console.WriteLine($"{passed}/{cases.Length} passed");
var path = Path.Combine(AppContext.BaseDirectory, "coach-report.txt");
File.WriteAllText(path, report.ToString(), Encoding.UTF8);
Console.WriteLine("Full replies: " + path);
return passed == cases.Length ? 0 : 1;

sealed record Case(string Question, string Language, bool Outside = false);
