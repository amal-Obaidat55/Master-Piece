using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SpeakUp.Ai;
using SpeakUp.Models;
using static SpeakUp.Ai.EmployerInterviewResearch;

var passed=0;
void Check(bool condition,string message)
{
    if (!condition) throw new Exception(message);
    Console.WriteLine("PASS "+message); passed++;
}
const string question="How would you test an API that times out?";
var reports=new[] {
    new CvWebSource("Acme QA interview experience","https://reports.example/first","Acme QA candidate experience. We were asked: "+question,Kind:"interview_report"),
    new CvWebSource("Acme QA interview debrief","https://another.example/second","A different Acme QA interview described the question: "+question,Kind:"interview_report"),
    new CvWebSource("Acme QA interview snippet","https://linkedin.com/posts/acme-qa-interview","Acme QA interviewer asked "+question,Kind:"search_snippet")
};
var sources=reports.Select(r=>new ResearchSource(r.Title,r.Url)).ToArray();
InterviewQuestionDraft Draft(params QuoteEvidence[] quotes)=>new(question,"Explain your approach and tradeoffs.",quotes);
var normalized=Normalize([Draft(new QuoteEvidence(1,question),new(2,question))],reports,sources).Single();
Check(normalized.Evidence=="recurring" && normalized.SourceNumbers!.Length==2,"Multiple independent report pages establish repeated reporting");
Check(Normalize([Draft(new QuoteEvidence(1,question))],reports,sources).Single().Evidence=="reported","One report is labeled reported, never recurring");
Check(Normalize([Draft(new QuoteEvidence(3,question))],reports,sources).Single().Evidence=="predicted","A search snippet cannot confirm a past company question");
Check(Normalize([Draft(new QuoteEvidence(1,"This quote is entirely invented and absent from the source."))],reports,sources).Single().Evidence=="predicted","Reject invented evidence quotes");
Check(Normalize([Draft(new QuoteEvidence(99,question),new(-1,question))],reports,sources).Single().SourceNumbers!.Length==0,"Reject invalid source indexes");
Check(Normalize([Draft(new QuoteEvidence(1,question),new(1,question))],reports,sources).Single().Evidence=="reported","Duplicate citations do not create recurring evidence");
var variants=new[] { sources[0],new ResearchSource("Tracking variant",sources[0].Url+"?tracking=1") };
var variantReports=new[] { reports[0],reports[0] with { Url=variants[1].Url } };
Check(Normalize([Draft(new QuoteEvidence(1,question),new(2,question))],variantReports,variants).Single().Evidence=="reported","Tracking URLs for one page count as one source");
Check(Normalize([Draft(),Draft()],reports,sources).Length==1,"Deduplicate generated questions");
Check(Normalize([Draft(new QuoteEvidence(1,question)),Draft(new QuoteEvidence(2,question))],reports,sources).Single().Evidence=="recurring","Merge evidence when the same question appears in separate generated entries");
foreach (var bad in new[] { "What types of testing will the candidate perform?", "Which automation tools are expected to be used?",
    "What is the required experience level?", "How should the candidate handle defect reporting?", "ما مستوى الخبرة المطلوبة لهذه الوظيفة؟" })
    Check(!IsInterviewQuestion(bad),"Reject job-ad comprehension question "+bad);
Check(IsInterviewQuestion("How would you prioritize regression tests before a release?"),"Keep practical role-specific interview questions");

var handler=new FakeSources();
var web=new CvEmployerWebSources(new HttpClient(handler));
var request=new EmployerResearchRequest { CompanyName="Acme",JobTitle="QA Engineer",Language="en" };
var gathered=await web.GatherInterviewSources(request,CancellationToken.None);
Check(gathered.Count(s=>s.Kind=="interview_report")==2,"Fetch full interview pages from search results");
Check(gathered.Single(s=>s.Url.Contains("linkedin.com")).Kind=="search_snippet","Keep inaccessible LinkedIn content unverified");
Check(handler.GoogleQueries.Any(q=>q.Contains("site:linkedin.com/posts")) && handler.GoogleQueries.Any(q=>q.Contains("site:linkedin.com/pulse")),"Search Google for public LinkedIn experiences as well as the web");
Check(gathered.All(s=>!s.Url.Contains("unrelated.example")),"Reject sources about another employer");
Check(gathered.All(s=>!s.Url.Contains("developer.example")),"Reject sources about a different role");
var apiConfig=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> { ["Search:SerperApiKey"]="fixture-key" }).Build();
var apiHandler=new FakeSources();
var apiSources=await new CvEmployerWebSources(new HttpClient(apiHandler),apiConfig).GatherInterviewSources(request,CancellationToken.None);
Check(apiHandler.ApiCalls==3 && apiHandler.ApiAuthenticated,"Optional Google provider uses server-side authentication");
Check(apiSources.Count(s=>s.Kind=="interview_report")==2,"Verify full report pages discovered through the optional Google provider");
Check(apiHandler.GoogleQueries.Count==0,"Skip public Google HTML when the configured provider returns results");
var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> { ["Ollama:Model"]="local-test" }).Build();
var llm=new OllamaClient(new HttpClient(new FakeModel()) { BaseAddress=new Uri("http://localhost/") },config,NullLogger<OllamaClient>.Instance);
var service=new EmployerInterviewResearch(web,llm,config);
var brief=new EmployerResearch("Acme","Company overview",false,"",["API testing"],[],[],[],"");
var enriched=await service.Enrich(request,brief,CancellationToken.None);
Check(enriched.Topics is { Length:1 } && enriched.Topics[0].Title=="API testing","Generate concrete interview study topics");
Check(enriched.Questions.Single().Evidence=="recurring","Carry verified question evidence through the full enrichment flow");
Check(enriched.SearchLinks is { Length:3 } && enriched.SearchLinks.Any(s=>s.Url.Contains("google.com")),"Provide company-and-role Google and LinkedIn exploration links");
Check(enriched.Sources.Length==3 && enriched.InterviewResearchVersion==EmployerInterviewResearch.Version,"Preserve sources and version the enriched brief");
const string postingText = "Develop and maintain API regression tests, investigate defects, and collaborate with the QA team to improve release quality.";
async Task<CvWebSource[]> ReadPosting(string html) => await new CvEmployerWebSources(new HttpClient(new PostingPage(html)))
    .Gather(new EmployerResearchRequest { JobPostingUrl="https://www.linkedin.com/jobs/view/123456789", JobTitle="QA Engineer" }, CancellationToken.None);
var publicPosting = await ReadPosting($"<title>Acme hiring QA Engineer</title><div class='show-more-less-html__markup'><div><p>{postingText}</p></div><p>Document test coverage.</p></div><div>Unrelated recommended jobs</div>");
Check(publicPosting.Single().ExactPosting && publicPosting[0].PostingDescription!.Contains("Document test coverage."), "Import the complete nested public LinkedIn description without JSON-LD");
Check(!publicPosting[0].PostingDescription!.Contains("Unrelated recommended jobs"), "Exclude recommended jobs outside the posting container");
Check((await ReadPosting("<title>Sign in | LinkedIn</title><p>Join LinkedIn to view this job and other opportunities.</p>")).Length == 0, "Do not treat a LinkedIn sign-in page as a job description");
Check((await ReadPosting($"<title>Acme hiring Accountant</title><div class='show-more-less-html__markup'>{postingText.Replace("QA", "finance")}</div>")).Length == 0, "Reject public posting content for a different requested role");
var structuredPosting = await ReadPosting("<script type='application/ld+json'>" + JsonSerializer.Serialize(new Dictionary<string,object> {
    ["@type"]=new[] { "Thing", "JobPosting" }, ["title"]="QA Engineer", ["description"]=postingText
}) + "</script>");
Check(structuredPosting.Single().ExactPosting, "Accept a JobPosting in a JSON-LD type array");
Console.WriteLine($"Passed {passed} checks. No live providers or database were used.");
if (args.Contains("--live"))
{
    using var liveHttp=new HttpClient(CvEmployerWebSources.CreateHandler()) { Timeout=TimeSpan.FromSeconds(12) };
    var live=await new CvEmployerWebSources(liveHttp).GatherInterviewSources(
        new EmployerResearchRequest { CompanyName="Microsoft",JobTitle="Software Engineer" },CancellationToken.None);
    Console.WriteLine($"Live search returned {live.Length} sources, including {live.Count(s=>s.Kind=="interview_report")} readable interview reports.");
    foreach (var source in live) Console.WriteLine($"{source.Kind} {source.Title} {source.Url}");
}

sealed class PostingPage(string html):HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content=new StringContent(html,System.Text.Encoding.UTF8,"text/html") });
}

sealed class FakeSources:HttpMessageHandler
{
    public List<string> GoogleQueries { get; }=[];
    public int ApiCalls { get; private set; }
    public bool ApiAuthenticated { get; private set; }=true;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)
    {
        var url=request.RequestUri!;
        if (url.Host=="google.serper.dev")
        {
            ApiCalls++;
            ApiAuthenticated &= request.Headers.TryGetValues("X-API-KEY",out var keys) && keys.Single()=="fixture-key";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content=JsonContent.Create(new { organic=new[] {
                new { title="Acme QA interview experience",link="https://reports.example/first",snippet="Acme QA interview questions" },
                new { title="Acme QA interview debrief",link="https://another.example/second",snippet="Acme QA interview questions" }
            } }) });
        }
        string content;
        if (url.Host=="www.google.com")
        {
            GoogleQueries.Add(Uri.UnescapeDataString(url.Query));
            content="""
                <a href="https://reports.example/first"><h3>Acme QA interview experience</h3></a>
                <a href="https://another.example/second"><h3>Acme QA interview debrief</h3></a>
                <a href="https://linkedin.com/posts/acme-qa-interview">Acme QA interview experience post</a>
                <a href="https://unrelated.example/interview">DifferentCompany QA interview questions</a>
                <a href="https://developer.example/interview">Acme Java developer interview questions</a>
                """;
        }
        else if (url.Host=="linkedin.com") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
        else if (url.Host=="www.bing.com") content="<rss><channel /></rss>";
        else content=$"<title>Acme QA interview experience</title><p>Acme QA candidate report from {url.Host}.</p><p>How would you test an API that times out?</p><p>We discussed retries and checking error messages.</p>";
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content=new StringContent(content,System.Text.Encoding.UTF8,url.Host=="www.bing.com" ? "application/xml" : "text/html") });
    }
}
sealed class FakeModel:HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)
    {
        var draft=new { questions=new[] { new { question="How would you test an API that times out?",rationale="Explain error cases and retry behavior.",
            evidenceQuotes=new[] { new { sourceNumber=1,quote="How would you test an API that times out?" },new { sourceNumber=2,quote="How would you test an API that times out?" } } } },
            topics=new[] { new { title="API testing",focus="Practice timeouts, status codes and negative cases.",sourceNumbers=new[] {1,2} } } };
        var result=new { done=true,done_reason="stop",message=new { content=JsonSerializer.Serialize(draft) } };
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content=JsonContent.Create(result) });
    }
}
