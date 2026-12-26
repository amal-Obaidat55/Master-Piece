using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using SpeakUp.Localization;

namespace SpeakUp.Models;

public sealed record CvPaperLine(string Kind, string Text);
public sealed record CvPaperSection(string? Title, bool Skills, CvPaperLine[] Lines);
public sealed record CvPaper(string? Name, string? Headline, string[] Contacts, CvPaperSection[] Sections, bool Arabic);

public static partial class CvWordExport
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
    private static readonly XNamespace Word = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace Relationships = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace OfficeRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private static readonly (SectionKind Kind, string English, string Arabic, string[] Aliases)[] Headings =
    [
        (SectionKind.Objective, "CAREER OBJECTIVE", "الهدف المهني",
            ["objective", "career summary", "summary", "professional summary", "profile", "about me", "نبذة عني", "الملخص المهني", "نبذة مهنية"]),
        (SectionKind.Skills, "Core Competencies", "المهارات والكفاءات",
            ["skills", "core skills", "competencies", "soft skills", "المهارات", "المهارات الشخصية"]),
        (SectionKind.TechnicalSkills, "Technical Knowledge", "المهارات التقنية",
            ["technical skills", "technologies"]),
        (SectionKind.Experience, "Professional Experience", "الخبرة المهنية",
            ["experience", "work experience", "work history", "employment", "employment history", "الخبرة", "الخبرات", "الخبرة العملية", "الخبرات العملية"]),
        (SectionKind.Training, "Internships & Professional Training", "التدريب والخبرة العملية",
            ["internship", "internships", "training", "training and internships", "training & internships", "professional training", "التدريب", "التدريب المهني", "الدورات التدريبية"]),
        (SectionKind.Projects, "Academic & Practical Projects", "المشاريع الأكاديمية والعملية",
            ["projects", "selected projects", "academic projects", "personal projects", "المشاريع", "المشروعات", "المشاريع الأكاديمية"]),
        (SectionKind.Education, "Education & Credentials", "التعليم والمؤهلات",
            ["education", "academic background", "qualifications", "التعليم", "المؤهلات العلمية", "المؤهلات الأكاديمية"]),
        (SectionKind.Credentials, "Certifications & Awards", "الشهادات والجوائز",
            ["certifications", "certificates", "courses", "licenses", "achievements", "awards", "honors", "الشهادات", "الشهادات المهنية", "الجوائز", "الإنجازات"]),
        (SectionKind.Personal, "Personal Information", "المعلومات الشخصية",
            ["personal details", "languages", "اللغات", "البيانات الشخصية"])
    ];

    public static byte[] Create(string text, string? original = null)
    {
        var lines = CvDraft.Lines(CvDraft.CleanXml(text)).Select(line => line.Trim())
            .Where(line => line.Length > 0).ToArray();
        var arabic = IsArabicCv(original ?? text);
        using var package = new MemoryStream();
        using var template = typeof(CvWordExport).Assembly.GetManifestResourceStream("SpeakUp.OptimizedCv.docx")
            ?? throw new InvalidOperationException("The optimized CV template is missing.");
        template.CopyTo(package);
        package.Position = 0;
        using (var zip = new ZipArchive(package, ZipArchiveMode.Update, leaveOpen: true))
        {
            var document = Load(zip, "word/document.xml");
            var header = Load(zip, "word/header1.xml");
            var documentLinks = Load(zip, "word/_rels/document.xml.rels");
            var headerLinks = Load(zip, "word/_rels/header1.xml.rels");
            var body = document.Root!.Element(Word + "body")!;
            var slots = body.Elements(Word + "p").ToDictionary(Marker, StringComparer.Ordinal);
            var table = body.Element(Word + "tbl")!;
            var settings = body.Element(Word + "sectPr")!;
            var name = NameOf(lines);
            FillHeader(header, name, lines.Skip(name is null ? 0 : 1), headerLinks,
                out var headline, out var remaining);

            body.RemoveNodes();
            if (headline is not null)
                body.Add(Paragraph(slots["[[headline]]"], headline, documentLinks, center: true));
            var sections = GroupSections(remaining)
                .Where(section => section.Lines.Count != 0)
                .OrderBy(section => section.Kind);
            foreach (var section in sections)
            {
                if (section.Label is not null)
                {
                    var label = SectionLabel(section, arabic || UiLanguage.HasArabicLetters(section.Label));
                    var headingSlot = section.Kind == SectionKind.Objective ? "[[objective-heading]]" : "[[section-heading]]";
                    if (body.HasElements) body.Add(Paragraph(slots["[[spacer]]"], "", documentLinks));
                    body.Add(Paragraph(slots[headingSlot], label, documentLinks, keepWithNext: true, heading: true));
                }

                if ((section.Kind is SectionKind.Skills or SectionKind.TechnicalSkills) && section.Lines.Count >= 3 &&
                    section.Lines.All(line => line.Length <= 45 && !line.Contains(':') && !CvDraft.IsBullet(line)))
                {
                    body.Add(SkillsTable(table, section.Lines, documentLinks, arabic));
                    continue;
                }

                for (var index = 0; index < section.Lines.Count; index++)
                {
                    var line = section.Lines[index];
                    var isBullet = CvDraft.IsBullet(line);
                    var isEntry = !isBullet && (section.Kind is SectionKind.Experience or SectionKind.Training
                        or SectionKind.Projects or SectionKind.Education) && line.Length <= 115
                        && (index == 0 || (index + 1 < section.Lines.Count && CvDraft.IsBullet(section.Lines[index + 1])));
                    var slot = isBullet ? "[[bullet]]" : isEntry ? "[[entry]]" :
                        section.Kind == SectionKind.Objective ? "[[objective]]" : "[[body]]";
                    body.Add(Paragraph(slots[slot], isBullet ? CvDraft.WithoutBullet(line) : line, documentLinks,
                        keepWithNext: isEntry && index + 1 < section.Lines.Count));
                }
            }
            if (!body.HasElements) body.Add(Paragraph(slots["[[body]]"], "", documentLinks));
            body.Add(settings);
            Save(zip, "word/document.xml", document);
            Save(zip, "word/header1.xml", header);
            Save(zip, "word/_rels/document.xml.rels", documentLinks);
            Save(zip, "word/_rels/header1.xml.rels", headerLinks);
        }
        return package.ToArray();
    }

    // The same reading of the text that builds the Word file, so the page on screen matches the download.
    public static CvPaper Layout(string text)
    {
        var lines = CvDraft.Lines(CvDraft.CleanXml(text)).Select(line => line.Trim()).Where(line => line.Length > 0).ToArray();
        var arabic = IsArabicCv(text);
        var name = NameOf(lines);
        var (headline, contacts, remaining) = ReadHeader(name, lines.Skip(name is null ? 0 : 1));
        var sections = GroupSections(remaining).Where(section => section.Lines.Count != 0).OrderBy(section => section.Kind)
            .Select(section => new CvPaperSection(
                section.Label is null ? null : SectionLabel(section, arabic || UiLanguage.HasArabicLetters(section.Label)),
                section.Kind is SectionKind.Skills or SectionKind.TechnicalSkills,
                section.Lines.Select((line, index) =>
                {
                    var isBullet = CvDraft.IsBullet(line);
                    var isEntry = !isBullet && (section.Kind is SectionKind.Experience or SectionKind.Training
                        or SectionKind.Projects or SectionKind.Education) && line.Length <= 115
                        && (index == 0 || (index + 1 < section.Lines.Count && CvDraft.IsBullet(section.Lines[index + 1])));
                    return new CvPaperLine(isBullet ? "bullet" : isEntry ? "entry" : "text", isBullet ? CvDraft.WithoutBullet(line) : line);
                }).ToArray())).ToArray();
        return new(name, headline, contacts, sections, arabic);
    }

    private static string? NameOf(string[] lines)
    {
        var title = lines.FirstOrDefault();
        return title is { Length: <= 90 } && !CvDraft.IsBullet(title) && FindHeading(title).Kind == SectionKind.Other
            && !IsContact(title) && !title.Any(char.IsDigit) && title.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 8
            && !title.Contains('|') && !title.EndsWith('.') ? title : null;
    }

    public static bool HasSummary(IEnumerable<string> lines) =>
        lines.Any(line => !CvDraft.IsBullet(line) && FindHeading(line.Trim()).Kind == SectionKind.Objective);

    public static int FirstSection(string[] lines)
    {
        return Array.FindIndex(lines, line => !CvDraft.IsBullet(line) && FindHeading(line.Trim()).Kind != SectionKind.Other);
    }

    public static bool IsEnglishHeading(string line) => !CvDraft.IsBullet(line) && FindHeading(line.Trim()).Kind != SectionKind.Other
        && !UiLanguage.HasArabicLetters(line.Split(':')[0]);

    private static void FillHeader(XDocument header, string? name, IEnumerable<string> content, XDocument links,
        out string? headline, out string[] remaining)
    {
        var headerSlots = header.Root!.Elements(Word + "p").Where(paragraph => Marker(paragraph).StartsWith("[["))
            .ToDictionary(Marker, StringComparer.Ordinal);
        (headline, var contacts, remaining) = ReadHeader(name, content);

        var contactLines = contacts.Where(line => !WebContact().IsMatch(line)).ToArray();
        var webLines = contacts.Where(line => WebContact().IsMatch(line)).ToArray();
        var contactText = string.Join(" • ", contactLines);
        ReplaceSlot(headerSlots["[[name]]"], name, links);
        // The original contact paragraph carries the blue rule. Keep that rule even when only a name is available.
        ReplaceSlot(headerSlots["[[contact]]"], contactText, links, keepEmpty: name is not null || webLines.Length > 0);
        var linkSlot = headerSlots["[[link]]"];
        foreach (var link in webLines) linkSlot.AddBeforeSelf(Paragraph(linkSlot, link, links, center: true));
        linkSlot.Remove();
    }

    private static (string? Headline, string[] Contacts, string[] Remaining) ReadHeader(string? name, IEnumerable<string> content)
    {
        string? headline; string[] remaining;
        var preamble = content.TakeWhile(line => FindHeading(line).Kind == SectionKind.Other && !CvText.IsHeading(line)).ToArray();
        var contactPositions = preamble.TakeWhile(line => !CvDraft.IsBullet(line) && line.Length <= 280)
            .Select((line, index) => (line, index)).Where(item => IsContact(item.line)).Select(item => item.index).ToHashSet();
        if (contactPositions.Count > 0)
        {
            var firstContact = contactPositions.Min();
            if (firstContact > 0 && Location().IsMatch(preamble[firstContact - 1]))
                contactPositions.Add(firstContact - 1);
        }
        var contacts = preamble.Where((_, index) => contactPositions.Contains(index)).ToArray();
        remaining = content.Where((_, index) => !contactPositions.Contains(index)).ToArray();
        var possibleHeadline = remaining.FirstOrDefault();
        headline = name is not null && possibleHeadline is { Length: <= 125 } && preamble.Contains(possibleHeadline)
            && !possibleHeadline.EndsWith('.') && !CvDraft.IsBullet(possibleHeadline) ? possibleHeadline : null;
        if (headline is not null) remaining = remaining[1..];

        return (headline, contacts, remaining);
    }

    private static void ReplaceSlot(XElement slot, string? value, XDocument links, bool keepEmpty = false)
    {
        if (string.IsNullOrWhiteSpace(value) && !keepEmpty) slot.Remove();
        else slot.ReplaceWith(Paragraph(slot, value ?? "", links, center: true));
    }

    private static List<CvSection> GroupSections(IEnumerable<string> lines)
    {
        var current = new CvSection(SectionKind.Preamble, null, []);
        var result = new List<CvSection> { current };
        foreach (var line in lines)
        {
            var heading = CvDraft.IsBullet(line) ? (SectionKind.Other, line, "") : FindHeading(line);
            if (heading.Item1 != SectionKind.Other || (!CvDraft.IsBullet(line) && CvText.IsHeading(line)))
            {
                current = new CvSection(heading.Item1, heading.Item2, []);
                result.Add(current);
                if (heading.Item3.Length > 0) current.Lines.Add(heading.Item3);
            }
            else current.Lines.Add(line);
        }
        return result;
    }

    private static (SectionKind Kind, string Label, string Value) FindHeading(string line)
    {
        var split = line.IndexOfAny([':', '：']);
        var label = (split < 0 ? line : line[..split]).Trim(' ', '#', '*', '–', '—');
        if (label.Equals("Languages", StringComparison.OrdinalIgnoreCase) || label == "اللغات")
        {
            if (split >= 0 && line[(split + 1)..].Trim().Length > 0)
                return (SectionKind.Personal, label == "اللغات" ? "المعلومات الشخصية" : "Personal Information", line);
        }
        foreach (var heading in Headings)
        {
            if (label.Equals(heading.English, StringComparison.OrdinalIgnoreCase) || label == heading.Arabic ||
                heading.Aliases.Contains(label, StringComparer.OrdinalIgnoreCase))
                return (heading.Kind, label, split < 0 ? "" : line[(split + 1)..].Trim());
        }
        return (SectionKind.Other, line, "");
    }

    private static string SectionLabel(CvSection section, bool arabic)
    {
        var definition = Headings.FirstOrDefault(heading => heading.Kind == section.Kind);
        // Keep specific source labels such as Languages or Awards where the label is needed to understand the entries.
        if (section.Label is not null && (section.Kind is SectionKind.Other or SectionKind.Credentials or SectionKind.Personal ||
            section.Label.Contains("summary", StringComparison.OrdinalIgnoreCase) || section.Label.Contains("الملخص")))
            return section.Label;
        return (arabic ? definition.Arabic : definition.English) ?? section.Label ?? "";
    }

    private static XElement SkillsTable(XElement source, IReadOnlyList<string> skills, XDocument links, bool arabic)
    {
        var table = new XElement(source);
        var cells = table.Descendants(Word + "tc").ToArray();
        var perCell = Math.DivRem(skills.Count, cells.Length, out var extra);
        table.Descendants(Word + "trHeight").Remove();
        for (var index = 0; index < cells.Length; index++)
        {
            var cell = cells[index];
            var prototype = cell.Element(Word + "p")!;
            var start = index * perCell + Math.Min(index, extra);
            var values = skills.Skip(start).Take(perCell + (index < extra ? 1 : 0)).DefaultIfEmpty("");
            prototype.ReplaceWith(values.Select(skill => Paragraph(prototype, skill, links)));
        }
        if (arabic && table.Element(Word + "tblPr") is { } properties)
        {
            var direction = new XElement(Word + "bidiVisual", new XAttribute(Word + "val", "1"));
            if (properties.Element(Word + "tblStyle") is { } tableStyle) tableStyle.AddAfterSelf(direction);
            else properties.AddFirst(direction);
        }
        return table;
    }

    private static XElement Paragraph(XElement prototype, string text, XDocument links,
        bool keepWithNext = false, bool center = false, bool heading = false)
    {
        var paragraph = new XElement(prototype);
        var properties = paragraph.Element(Word + "pPr")!;
        var font = paragraph.Element(Word + "r")?.Element(Word + "rPr");
        paragraph.Elements(Word + "r").Remove();
        if (keepWithNext) SetParagraphProperty(properties, "keepNext", "1");
        if (heading) SetParagraphProperty(properties, "outlineLvl", "0");
        var rtl = ArabicStart().IsMatch(text);
        if (rtl) SetParagraphProperty(properties, "bidi", "1");
        if (center || rtl) SetParagraphProperty(properties, "jc", center || heading ? "center" : "start");

        var offset = 0;
        foreach (Match match in LinkPattern().Matches(text))
        {
            var linkText = match.Value.TrimEnd('.', ',', '،', ';', '؛', ')', ']');
            if (linkText.Length == 0) continue;
            var url = linkText.Contains('@') && !linkText.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                && !linkText.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "mailto:" + linkText
                : linkText.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + linkText : linkText;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http" or "mailto")) continue;
            if (match.Index > offset) paragraph.Add(Run(text[offset..match.Index], font, rtl));
            var id = "cvLink" + (links.Root!.Elements().Count() + 1);
            links.Root.Add(new XElement(Relationships + "Relationship", new XAttribute("Id", id),
                new XAttribute("Type", OfficeRelationships.NamespaceName + "/hyperlink"), new XAttribute("Target", uri.AbsoluteUri),
                new XAttribute("TargetMode", "External")));
            paragraph.Add(new XElement(Word + "hyperlink", new XAttribute(OfficeRelationships + "id", id), Run(linkText, font, false)));
            offset = match.Index + linkText.Length;
        }
        if (offset < text.Length || !paragraph.Elements(Word + "r").Any() && !paragraph.Elements(Word + "hyperlink").Any())
            paragraph.Add(Run(text[offset..], font, rtl));
        return paragraph;
    }

    private static XElement Run(string text, XElement? font, bool rtl)
    {
        var properties = font is null ? new XElement(Word + "rPr") : new XElement(font);
        properties.SetElementValue(Word + "rtl", null);
        if (rtl) properties.Add(new XElement(Word + "rtl", new XAttribute(Word + "val", "1")));
        return new XElement(Word + "r", properties, new XElement(Word + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text));
    }

    private static void SetParagraphProperty(XElement properties, string name, string value)
    {
        var node = properties.Element(Word + name);
        if (node is null)
        {
            node = new XElement(Word + name);
            var next = name switch
            {
                "keepNext" => properties.Elements().FirstOrDefault(child => child.Name != Word + "pStyle"),
                "bidi" => properties.Elements().FirstOrDefault(child => child.Name.LocalName is "spacing" or "ind" or "jc" or "outlineLvl" or "rPr"),
                "jc" => properties.Elements().FirstOrDefault(child => child.Name.LocalName is "outlineLvl" or "rPr"),
                _ => properties.Element(Word + "rPr")
            };
            if (next is null) properties.Add(node);
            else next.AddBeforeSelf(node);
        }
        node.SetAttributeValue(Word + "val", value);
    }

    private static bool IsContact(string line) => LinkPattern().IsMatch(line) || Contact().IsMatch(line);
    private static bool IsArabicCv(string text)
    {
        var headings = CvDraft.Lines(text).Select(FindHeading).Where(heading => heading.Kind != SectionKind.Other).ToArray();
        var content = LinkPattern().Replace(text, "");
        var arabicLetters = ArabicLetters().Matches(content).Count;
        var arabicHeadings = headings.Count(heading => UiLanguage.HasArabicLetters(heading.Label));
        return arabicLetters > 0 && (arabicLetters * 2 >= content.Count(char.IsLetter) ||
            arabicHeadings >= 2 && arabicHeadings * 2 > headings.Length);
    }

    private static string Marker(XElement paragraph) => string.Concat(paragraph.Descendants(Word + "t").Select(node => node.Value));

    private static XDocument Load(ZipArchive zip, string path)
    {
        using var stream = zip.GetEntry(path)!.Open();
        return XDocument.Load(stream, LoadOptions.PreserveWhitespace);
    }

    private static void Save(ZipArchive zip, string path, XDocument document)
    {
        zip.GetEntry(path)!.Delete();
        using var stream = zip.CreateEntry(path, CompressionLevel.Optimal).Open();
        document.Save(stream, SaveOptions.DisableFormatting);
    }

    private enum SectionKind { Preamble, Objective, Skills, TechnicalSkills, Experience, Training, Projects, Education, Credentials, Personal, Other }
    private sealed record CvSection(SectionKind Kind, string? Label, List<string> Lines);

    [GeneratedRegex(@"^[^\p{L}]*[\u0620-\u063f\u0641-\u064a]")] private static partial Regex ArabicStart();
    [GeneratedRegex(@"[\u0620-\u063f\u0641-\u064a]")] private static partial Regex ArabicLetters();
    [GeneratedRegex(@"(?:https?://|www\.)[^\s<>|•]+|[\w.+-]+@[\w.-]+\.[a-z]{2,}", RegexOptions.IgnoreCase)]
    private static partial Regex LinkPattern();
    [GeneratedRegex(@"^\s*(?:linkedin|github|portfolio|website|email|phone|mobile|location|البريد|الهاتف|الموقع)\s*[:：]|(?:^|[•|])\s*\+?\d(?:[ ().-]*\d){7,14}(?!\d)", RegexOptions.IgnoreCase)]
    private static partial Regex Contact();
    [GeneratedRegex(@"https?://|www\.|^\s*(?:linkedin|github|portfolio|website)\s*[:：]", RegexOptions.IgnoreCase)]
    private static partial Regex WebContact();
    [GeneratedRegex(@"^[\p{L}][\p{L}\p{M} .'-]{1,35}[,،]\s*[\p{L}][\p{L}\p{M} .'-]{1,35}$")]
    private static partial Regex Location();
}
