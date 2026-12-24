using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace SpeakUp.Models;

public partial class JobSeekerStore
{
    public List<SavedCv> Resumes(int user) => Read("""
        SELECT ResumeId,FileName,UploadedAt,IsPrimary,ReviewStatus FROM dbo.Resumes WHERE UserId=@user ORDER BY IsPrimary DESC,UploadedAt DESC,ResumeId DESC
        """, r => new SavedCv(r.GetInt32(0), r.GetString(1), r.GetDateTime(2), r.GetBoolean(3), Text(r, 4) ?? "Pending"), ("@user", user));

    public bool IsResumeApproved(int user, int resume) => Scalar("""
        SELECT COUNT(*) FROM dbo.Resumes WHERE UserId=@user AND ResumeId=@resume AND ReviewStatus='Reviewed'
        """, ("@user", user), ("@resume", resume)) == 1;

    public int? ReviewedCv(int user, int? resumeId = null) => Read("""
        SELECT TOP (1) r.ResumeId FROM dbo.Resumes r
        WHERE r.UserId=@user AND (@resume IS NULL OR r.ResumeId=@resume)
          AND EXISTS (SELECT 1 FROM dbo.CVAnalyses a WHERE a.ResumeId=r.ResumeId AND a.CandidateUserId=@user AND a.Status='completed')
        ORDER BY r.IsPrimary DESC,r.UploadedAt DESC,r.ResumeId DESC
        """, r => (int?)r.GetInt32(0), ("@user", user), ("@resume", resumeId)).SingleOrDefault();

    public string? ResumeText(int user, int id) => Read("""
        SELECT ExtractedText FROM dbo.Resumes WHERE UserId=@user AND ResumeId=@id
        """, r => Text(r, 0), ("@user", user), ("@id", id)).SingleOrDefault();

    public byte[]? ResumeContent(int user, int id) => Read("""
        SELECT FileContent FROM dbo.Resumes WHERE UserId=@user AND ResumeId=@id
        """, r => r.IsDBNull(0) ? null : (byte[])r[0], ("@user", user), ("@id", id)).SingleOrDefault();

    public CvDocument? ResumeDocument(int user, int id)
    {
        var saved = Read("""
            SELECT ExtractedText,FileContent,FileName FROM dbo.Resumes WHERE UserId=@user AND ResumeId=@id
            """, r => (Text: Text(r, 0), File: r.IsDBNull(1) ? null : (byte[])r[1], Name: r.GetString(2)),
            ("@user", user), ("@id", id)).SingleOrDefault();
        var inspected = saved.File is null ? null : CvText.Inspect(saved.File, Path.GetExtension(saved.Name).ToLowerInvariant());
        return !string.IsNullOrWhiteSpace(inspected?.Text) ? inspected
            : string.IsNullOrWhiteSpace(saved.Text) ? null : CvText.FromSavedText(saved.Text);
    }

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
        UPDATE dbo.CVAnalyses SET ResumeId=NULL WHERE ResumeId=@id AND CandidateUserId=@owner;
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

    public int SaveAnalysis(int user, int resume, int? job, string title, string description, CvReview review, string model)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        using var ownerLock = Command(connection, transaction,
            "SELECT UserId FROM dbo.JobSeekerProfiles WITH (UPDLOCK) WHERE UserId=@user", ("@user", user));
        if (ownerLock.ExecuteScalar() is null) return 0;
        var previousJourney = ReadJourney(connection, transaction, user);
        using var save = Command(connection, transaction, """
            INSERT dbo.CVAnalyses (ResumeId,CandidateUserId,ResumeFileName,TargetJobId,OverallScore,FindingsJson,JobTitle,JobDescription,AiModel)
            OUTPUT inserted.CVAnalysisId
            SELECT ResumeId,UserId,FileName,@job,@score,@findings,@title,@description,@model
            FROM dbo.Resumes WHERE ResumeId=@resume AND UserId=@user;
            """, ("@user", user), ("@resume", resume), ("@job", job), ("@score", review.Score), ("@title", title), ("@description", description),
            ("@findings", JsonSerializer.Serialize(new { review })), ("@model", model));
        if (save.ExecuteScalar() is not int analysis) return 0;
        NotifyJourneyProgress(connection, transaction, user, previousJourney);
        transaction.Commit();
        return analysis;
    }

    public List<CvAnalysis> Analyses(int user, int? id = null, int? job = null) => Read("""
        SELECT a.CVAnalysisId,a.ResumeId,a.ResumeFileName,COALESCE(a.JobTitle,j.Title),a.CreatedAt,a.OverallScore,
            a.JobDescription,a.FindingsJson,a.RecommendationsJson,a.AiModel
        FROM dbo.CVAnalyses a LEFT JOIN dbo.Jobs j ON j.JobId=a.TargetJobId
        WHERE a.CandidateUserId=@user AND a.Status='completed' AND (@id IS NULL OR a.CVAnalysisId=@id)
            AND (@job IS NULL OR a.TargetJobId=@job)
        ORDER BY a.CreatedAt DESC,a.CVAnalysisId DESC
        """, r =>
        {
            var json = CvText.ReadFindings(Text(r, 7));
            var review = CvText.Detail<CvReview>(json, "review");
            return new CvAnalysis(r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1), r.GetString(2), Text(r, 3), r.GetDateTime(4),
                review?.Score ?? Amount(r, 5), Text(r, 6), CvText.Findings(json, "matched", "strengths"), CvText.Findings(json, "missing", "gaps"),
                AdminReport.Lines(Text(r, 8)).ToArray(), Text(r, 9), CvText.Detail<CvMatch[]>(json, "evidence") ?? [],
                review);
        }, ("@user", user), ("@id", id), ("@job", job));

    public bool DeleteAnalysis(int user, int analysis) => Scalar("""
        DELETE FROM dbo.CVAnalyses WHERE CVAnalysisId=@analysis AND CandidateUserId=@user AND Status='completed';
        SELECT @@ROWCOUNT;
        """, ("@user", user), ("@analysis", analysis)) > 0;
}

public static class CvText
{
    private static readonly HashSet<string> Common = new(
        ("with from your this that will our their role have work about into skills must would strong within other years " +
        "experience looking candidate related using ability team required preferred help including " +
        // Arabic filler words; without these they crowd real skills out of the term list.
        "على إلى الى التي الذي الذين هذا هذه ذلك تلك كان كانت يكون تكون خلال بشكل أيضا أيضاً ضمن حيث عند بعد قبل مثل غير كما لدى لديه " +
        "لديها يجب القدرة خبرة الخبرة مطلوب المطلوب العمل عمل فريق الفريق مهارات المهارات نبحث مرشح المرشح سنوات").Split(' '), StringComparer.OrdinalIgnoreCase);

    public static string[] Terms(string value) => Regex.Matches(value, @"[\p{L}][\p{L}\p{N}+#.-]{2,}")
        .Select(match => match.Value.TrimEnd('.', '-')).Where(term => term.Length >= 3 && !Common.Contains(term))
        .Distinct(StringComparer.OrdinalIgnoreCase).Take(18).ToArray();

    public static JsonElement ReadFindings(string? json)
    {
        try { return json is null ? default : JsonSerializer.Deserialize<JsonElement>(json); }
        catch (JsonException) { return default; }
    }

    public static string[] Findings(JsonElement root, string name, string legacy)
    {
        if (root.ValueKind == JsonValueKind.Object && (root.TryGetProperty(name, out var values) || root.TryGetProperty(legacy, out values)))
            return AdminReport.Lines(values.GetRawText()).ToArray();
        return [];
    }

    public static T? Detail<T>(JsonElement root, string name) where T : class
    {
        try
        {
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value))
                return value.Deserialize<T>();
        }
        catch (JsonException) { }
        return null;
    }

    private const int MaximumTextLength = 100_000;
    private const int MaximumPdfPages = 25;
    private static readonly (string Section, string[] Headings)[] SectionHeadings =
    [
        ("Experience", ["experience", "work experience", "professional experience", "employment history", "employment", "الخبرة", "الخبرات", "الخبرة العملية", "الخبرات العملية", "الخبرة المهنية"]),
        ("Education", ["education", "academic background", "التعليم", "المؤهلات العلمية", "المؤهلات الأكاديمية"]),
        ("Skills", ["skills", "technical skills", "core skills", "competencies", "المهارات", "المهارات التقنية"]),
        ("Projects", ["projects", "selected projects", "المشاريع", "المشروعات"]),
        ("Training", ["training", "internships", "training and internships", "training & internships", "التدريب"]),
        ("Certifications", ["certifications", "certificates", "الشهادات", "الشهادات المهنية"])
    ];

    public static CvDocument FromSavedText(string text) => Build(text, new(null, null, null, null, false, false, false, false, []));

    public static CvDocument? Inspect(byte[] bytes, string extension)
    {
        try { return Extract(bytes, extension); }
        catch (Exception error) when (error is not OutOfMemoryException and not OperationCanceledException) { return null; }
    }

    private static CvDocument? Extract(byte[] bytes, string extension)
    {
        if (extension == ".txt")
        {
            var text = new System.Text.UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
            return Build(text, new("TXT", null, null, null, false, false, false, false, []));
        }
        if (extension == ".pdf")
        {
            using var pdf = PdfDocument.Open(bytes);
            var pages = pdf.GetPages().Take(MaximumPdfPages).Select(page => ContentOrderTextExtractor.GetText(page)).ToArray();
            return Build(string.Join("\n\n", pages), new("PDF", pdf.NumberOfPages, pages.Length,
                pages.Count(page => page.Any(char.IsLetterOrDigit)), false, false, false, pdf.NumberOfPages > pages.Length, []));
        }
        if (extension != ".docx") return null;
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        const string main = "word/document.xml";
        XNamespace word = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        XNamespace relationship = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        var inspectedBytes = 0L;
        var document = ReadPart(main);
        if (document is null) return null;
        var body = document.Root?.Element(word + "body");
        if (body is null) return null;
        var mainLinks = ReadRelationships(main);
        var references = body.Descendants(word + "sectPr").Elements()
            .Where(node => node.Name == word + "headerReference" || node.Name == word + "footerReference").ToArray();
        var mainText = Paragraphs(body, mainLinks).ToArray();
        var existing = mainText.Select(line => line.Trim()).ToHashSet(StringComparer.Ordinal);
        var headers = AdditionalText("headerReference");
        var footers = AdditionalText("footerReference");
        return Build(string.Join("\n", headers.Concat(mainText).Concat(footers)), new("DOCX", null, null, null,
            body.Descendants(word + "tbl").Any(), body.Descendants(word + "txbxContent").Any(),
            body.Descendants(word + "cols").Any(columns => (int?)columns.Attribute(word + "num") > 1 ||
                columns.Elements(word + "col").Skip(1).Any()), false, []));

        string[] AdditionalText(string referenceType)
        {
            var lines = new List<string>();
            var seenParts = new HashSet<string>(StringComparer.Ordinal);
            foreach (var reference in references.Where(node => node.Name == word + referenceType))
            {
                var id = (string?)reference.Attribute(relationship + "id");
                if (id is null || !mainLinks.TryGetValue(id, out var link) ||
                    !link.Type.EndsWith("/" + referenceType.Replace("Reference", ""), StringComparison.Ordinal) ||
                    !Uri.TryCreate(new Uri("https://document.invalid/word/document.xml"), link.Target, out var uri) ||
                    uri.Host != "document.invalid" || !uri.AbsolutePath.StartsWith("/word/", StringComparison.Ordinal)) continue;
                var part = uri.AbsolutePath.TrimStart('/');
                if (!seenParts.Add(part) || ReadPart(part)?.Root is not { } root) continue;
                lines.AddRange(Paragraphs(root, ReadRelationships(part)).Select(line => line.Trim())
                    .Where(line => line.Length > 0 && existing.Add(line)));
            }
            return lines.ToArray();
        }

        IEnumerable<string> Paragraphs(XElement root, Dictionary<string, (string Type, string Target)> links)
        {
            foreach (var paragraph in root.Descendants(word + "p"))
            {
                // Page-number fields in headers and footers are decoration in the source CV.
                if (root.Name != word + "body" && (paragraph.Descendants(word + "instrText").Any(IsPageField) ||
                    paragraph.Descendants(word + "fldSimple").Any(field => IsPageFieldValue((string?)field.Attribute(word + "instr")))))
                    continue;
                var text = new System.Text.StringBuilder();
                foreach (var node in paragraph.Descendants().Where(node => node.Ancestors(word + "p").FirstOrDefault() == paragraph))
                {
                    if (node.Name == word + "tab") text.Append(' ');
                    else if (node.Name == word + "br" || node.Name == word + "cr") text.Append('\n');
                    else if (node.Name == word + "t") text.Append(node.Value);
                    else if (node.Name == word + "hyperlink" && (string?)node.Attribute(relationship + "id") is { } id &&
                        links.TryGetValue(id, out var link) && link.Type.EndsWith("/hyperlink", StringComparison.Ordinal) &&
                        Uri.TryCreate(link.Target, UriKind.Absolute, out var target) && target.Scheme is "https" or "http" or "mailto")
                    {
                        var label = string.Concat(node.Descendants(word + "t").Select(run => run.Value));
                        var display = target.Scheme == "mailto" ? target.AbsoluteUri["mailto:".Length..].Split('?')[0] : target.AbsoluteUri;
                        if (!label.Contains(display.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
                            text.Append(display).Append(" — ");
                    }
                }
                if (paragraph.Element(word + "pPr")?.Element(word + "numPr") is not null && text.Length > 0)
                    text.Insert(0, "• ");
                yield return text.ToString();
            }
        }

        Dictionary<string, (string Type, string Target)> ReadRelationships(string part)
        {
            var split = part.LastIndexOf('/') + 1;
            var path = part[..split] + "_rels/" + part[split..] + ".rels";
            var result = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
            foreach (var link in ReadPart(path)?.Root?.Elements() ?? [])
            {
                if ((string?)link.Attribute("Id") is { } id && (string?)link.Attribute("Type") is { } type &&
                    (string?)link.Attribute("Target") is { } target)
                    result.TryAdd(id, (type, target));
            }
            return result;
        }

        XDocument? ReadPart(string path)
        {
            const int limit = 4_000_000;
            var entry = zip.GetEntry(path);
            if (entry is null || entry.Length > limit - inspectedBytes) return null;
            inspectedBytes += entry.Length;
            using var stream = entry.Open();
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = limit
            });
            return XDocument.Load(reader);
        }

        static bool IsPageField(XElement field) => IsPageFieldValue(field.Value);
        static bool IsPageFieldValue(string? value) => Regex.IsMatch(value ?? "", @"^\s*(?:PAGE|NUMPAGES)\b", RegexOptions.IgnoreCase);
    }

    private static CvDocument Build(string text, CvReadability readability)
    {
        text = text.Trim();
        var truncated = text.Length > MaximumTextLength;
        if (truncated) text = text[..MaximumTextLength];
        var headings = text.Split('\n').Select(HeadingKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return new(text, readability with
        {
            Truncated = readability.Truncated || truncated,
            Sections = SectionHeadings.Where(section => section.Headings.Any(headings.Contains)).Select(section => section.Section).ToArray()
        });
    }

    public static IEnumerable<(string Text, string[] Names)> SkillLists(string text)
    {
        var inSkills = false;
        foreach (var raw in text.Split('\n'))
        {
            var line = HeadingKey(raw);
            var separator = line.IndexOf(':');
            var heading = separator < 0 ? line : line[..separator].Trim();
            var section = SectionHeadings.FirstOrDefault(item => item.Headings.Contains(heading, StringComparer.OrdinalIgnoreCase)).Section;
            if (section is not null)
            {
                inSkills = section == "Skills";
                if (separator < 0) continue;
                line = line[(separator + 1)..].Trim();
            }
            else if (inSkills && separator >= 0 && Regex.IsMatch(heading,
                @"^(?:programming languages?|front[- ]?end(?: development)?|back[- ]?end(?: development)?|databases?|development tools|tools|frameworks?|لغات البرمجة|قواعد البيانات|أدوات التطوير)$",
                RegexOptions.IgnoreCase))
            {
                line = line[(separator + 1)..].Trim();
            }
            if (!inSkills || line.Length == 0) continue;
            var normalized = Regex.Replace(line, @"\s+", " ");
            if (normalized.Contains(':')) continue;
            var names = Regex.Split(normalized, @"[,،;؛|•]|\s+و\s+")
                .Select(entry => entry.Trim().TrimEnd('.')).Where(entry => entry.Length > 0).ToArray();
            var maxWords = names.Length > 1 ? 4 : 2;
            if (names.Length > 0 && names.All(entry => entry.Split(' ').Length <= maxWords))
                yield return (normalized, names);
        }
    }

    public static bool IsHeading(string line)
    {
        var key = HeadingKey(line);
        return ExportHeadings.Contains(key) ||
            SectionHeadings.Any(section => section.Headings.Contains(key, StringComparer.OrdinalIgnoreCase));
    }

    private static readonly HashSet<string> ExportHeadings = new(StringComparer.OrdinalIgnoreCase)
    {
        "Career Objective", "Core Competencies", "Technical Knowledge", "Internships & Professional Training",
        "Academic & Practical Projects", "Education & Credentials", "Personal Information"
    };

    private static string HeadingKey(string line) => line.Trim(' ', '\r', '\t', ':', '#', '*', '-', '–', '•');
}
