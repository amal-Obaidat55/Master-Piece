using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace SpeakUp.Models;

public partial class JobSeekerStore
{
    public List<SavedCv> Resumes(int user) => Read("""
        SELECT ResumeId,FileName,UploadedAt,IsPrimary FROM dbo.Resumes WHERE UserId=@user ORDER BY IsPrimary DESC,UploadedAt DESC,ResumeId DESC
        """, r => new SavedCv(r.GetInt32(0), r.GetString(1), r.GetDateTime(2), r.GetBoolean(3)), ("@user", user));

    public string? ResumeText(int user, int id) => Read("""
        SELECT ExtractedText FROM dbo.Resumes WHERE UserId=@user AND ResumeId=@id
        """, r => Text(r, 0), ("@user", user), ("@id", id)).SingleOrDefault();

    public int SaveResume(int user, SeekerFile file, string text) => Scalar("""
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;
        DECLARE @owner INT=(SELECT UserId FROM dbo.JobSeekerProfiles WITH (UPDLOCK) WHERE UserId=@user);
        UPDATE dbo.Resumes SET IsPrimary=0 WHERE UserId=@owner AND IsPrimary=1;
        INSERT dbo.Resumes (UserId,FileName,ExtractedText,FileContent,FileType,IsPrimary)
        OUTPUT inserted.ResumeId VALUES (@owner,@name,@text,@content,@type,1);
        COMMIT;
        """, ("@user", user), ("@name", file.Name), ("@text", text), ("@content", file.Content), ("@type", file.Type));

    public bool DeleteResume(int user, int id) => Scalar("""
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;
        DECLARE @owner INT=(SELECT UserId FROM dbo.JobSeekerProfiles WITH (UPDLOCK) WHERE UserId=@user);
        IF NOT EXISTS (SELECT 1 FROM dbo.Resumes WHERE ResumeId=@id AND UserId=@owner)
        BEGIN
            COMMIT;
            SELECT 0;
            RETURN;
        END;
        UPDATE dbo.JobApplications SET ResumeId=NULL WHERE ResumeId=@id AND CandidateUserId=@owner;
        UPDATE dbo.InterviewSessions SET PracticeResumeId=NULL WHERE PracticeResumeId=@id AND CandidateUserId=@owner;
        DELETE dbo.Resumes WHERE ResumeId=@id AND UserId=@owner;
        IF NOT EXISTS (SELECT 1 FROM dbo.Resumes WHERE UserId=@owner AND IsPrimary=1)
            UPDATE TOP (1) dbo.Resumes SET IsPrimary=1 WHERE ResumeId=(SELECT TOP (1) ResumeId FROM dbo.Resumes
                WHERE UserId=@owner ORDER BY UploadedAt DESC, ResumeId DESC);
        COMMIT;
        SELECT 1;
        """, ("@user", user), ("@id", id)) > 0;

    public List<SavedDescription> Descriptions(int user) => Read("""
        SELECT DescriptionId,Title,Body FROM dbo.SavedJobDescriptions WHERE UserId=@user ORDER BY CreatedAt DESC,DescriptionId DESC
        """, r => new SavedDescription(r.GetInt32(0), r.GetString(1), r.GetString(2)), ("@user", user));

    public void SaveDescription(int user, string title, string body) => Write("""
        INSERT dbo.SavedJobDescriptions (UserId,Title,Body)
        SELECT @user,@title,@body WHERE NOT EXISTS
            (SELECT 1 FROM dbo.SavedJobDescriptions WITH (UPDLOCK,HOLDLOCK) WHERE UserId=@user AND Title=@title AND Body=@body)
        """, ("@user", user), ("@title", title), ("@body", body));

    public int Analyze(int user, int resume, int? job, string title, string description, string cv)
    {
        var known = Read("SELECT Name FROM dbo.Skills ORDER BY Name", r => r.GetString(0))
            .Where(skill => EmployerText.MentionsSkill(description, skill)).Take(20).ToArray();
        var terms = known.Length > 0 ? known : CvText.Terms(description);
        var matched = terms.Where(term => EmployerText.MentionsSkill(cv, term)).ToArray();
        var missing = terms.Except(matched, StringComparer.OrdinalIgnoreCase).ToArray();
        var tips = new List<string> { "Use a clear heading for your experience, education, and skills." };
        if (missing.Length > 0) tips.Add("Review the missing keywords. Add only skills or examples you actually have.");
        if (!Regex.IsMatch(cv, @"\d+\s*(%|people|users|hours|days)", RegexOptions.IgnoreCase))
            tips.Add("Include an accurate result or measurement where you can.");
        var score = terms.Length > 0 ? Math.Round(100m * matched.Length / terms.Length, 2) : (decimal?)null;
        return Scalar("""
            INSERT dbo.CVAnalyses (ResumeId,TargetJobId,OverallScore,FindingsJson,RecommendationsJson,JobTitle,JobDescription)
            OUTPUT inserted.CVAnalysisId
            SELECT ResumeId,@job,@score,@findings,@tips,@title,@description FROM dbo.Resumes WHERE ResumeId=@resume AND UserId=@user
            """, ("@user", user), ("@resume", resume), ("@job", job), ("@score", score), ("@title", title), ("@description", description),
            ("@findings", JsonSerializer.Serialize(new { matched, missing })), ("@tips", JsonSerializer.Serialize(tips)));
    }

    public List<CvAnalysis> Analyses(int user, int? id = null) => Read("""
        SELECT a.CVAnalysisId,r.ResumeId,r.FileName,COALESCE(a.JobTitle,j.Title),a.CreatedAt,a.OverallScore,
            a.JobDescription,a.FindingsJson,a.RecommendationsJson
        FROM dbo.CVAnalyses a JOIN dbo.Resumes r ON r.ResumeId=a.ResumeId LEFT JOIN dbo.Jobs j ON j.JobId=a.TargetJobId
        WHERE r.UserId=@user AND a.Status='completed' AND (@id IS NULL OR a.CVAnalysisId=@id)
        ORDER BY a.CreatedAt DESC,a.CVAnalysisId DESC
        """, r =>
        {
            var json = Text(r, 7);
            return new CvAnalysis(r.GetInt32(0), r.GetInt32(1), r.GetString(2), Text(r, 3), r.GetDateTime(4),
                Amount(r, 5), Text(r, 6), CvText.Findings(json, "matched", "strengths"), CvText.Findings(json, "missing", "gaps"),
                AdminReport.Lines(Text(r, 8)).ToArray());
        }, ("@user", user), ("@id", id));
}

public static class CvText
{
    private static readonly HashSet<string> Common = new(
        ("with from your this that will our their role have work about into skills must would strong within other years " +
        "experience looking candidate related using ability team required preferred help including").Split(' '), StringComparer.OrdinalIgnoreCase);

    public static string[] Terms(string value) => Regex.Matches(value, @"[\p{L}][\p{L}\p{N}+#.-]{2,}")
        .Select(match => match.Value.TrimEnd('.', '-')).Where(term => term.Length >= 3 && !Common.Contains(term))
        .Distinct(StringComparer.OrdinalIgnoreCase).Take(18).ToArray();

    public static string[] Findings(string? json, string name, string legacy)
    {
        try
        {
            using var document = JsonDocument.Parse(json ?? "{}");
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object && (root.TryGetProperty(name, out var values) || root.TryGetProperty(legacy, out values)))
                return AdminReport.Lines(values.GetRawText()).ToArray();
        }
        catch (JsonException) { }
        return [];
    }

    public static string? Extract(byte[] bytes, string extension)
    {
        if (extension == ".txt")
            return new System.Text.UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
        if (extension == ".pdf")
        {
            using var pdf = PdfDocument.Open(bytes);
            return string.Join("\n\n", pdf.GetPages().Take(25).Select(page => ContentOrderTextExtractor.GetText(page)));
        }
        if (extension != ".docx") return null;
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var entry = zip.GetEntry("word/document.xml");
        if (entry is null || entry.Length > 4_000_000) return null;
        using var reader = XmlReader.Create(entry.Open(), new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = 4_000_000
        });
        var document = System.Xml.Linq.XDocument.Load(reader);
        var word = (System.Xml.Linq.XNamespace)"http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        return string.Join("\n", document.Descendants(word + "p").Select(p => string.Concat(p.Descendants(word + "t").Select(t => t.Value))));
    }
}
