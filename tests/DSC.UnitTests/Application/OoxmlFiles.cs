using System.IO.Compression;
using System.Text;

namespace DSC.UnitTests.Application;

/// <summary>Documentos OOXML mínimos: solo las partes que identifican su tipo.</summary>
public static class OoxmlFiles
{
    public const string WordMain =
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml";
    public const string ExcelMain =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";

    public static byte[] Docx() => Package("word/document.xml", WordMain);

    public static byte[] Xlsx() => Package("xl/workbook.xml", ExcelMain);

    private static byte[] Package(string mainPart, string mainContentType) =>
        Zip([
            ("[Content_Types].xml", Types(Override("/" + mainPart, mainContentType))),
            ("_rels/.rels", Relationships(mainPart)),
            (mainPart, "<main/>"),
        ]);

    public static string Types(string content) =>
        $"""<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">{content}</Types>""";

    public static string Override(string part, string contentType) =>
        $"""<Override PartName="{part}" ContentType="{contentType}"/>""";

    public static string Relationships(string target) =>
        $"""
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
            <Relationship Id="rId1" Target="{target}"
                Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"/>
            </Relationships>
            """;

    public static byte[] Zip(IEnumerable<(string Name, string Content)> entries)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, content) in entries)
            {
                using var entry = zip.CreateEntry(name).Open();
                entry.Write(Encoding.UTF8.GetBytes(content));
            }
        return output.ToArray();
    }
}
