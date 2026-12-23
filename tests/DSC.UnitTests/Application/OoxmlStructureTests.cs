using System.Buffers.Binary;
using DSC.Application.Files;
using static DSC.UnitTests.Application.OoxmlFiles;

namespace DSC.UnitTests.Application;

/// <summary>Un Word o Excel se reconoce por su estructura OOXML, no solo por ser un ZIP.</summary>
public class OoxmlStructureTests
{
    private const string TypesPart = "[Content_Types].xml";
    private const string RelationshipsPart = "_rels/.rels";
    private const string Workbook = "xl/workbook.xml";
    private static readonly string ExcelTypes = Types(Override("/" + Workbook, ExcelMain));

    private static bool IsWord(byte[] bytes) =>
        FileTypes.Word.MatchesStructure(new MemoryStream(bytes));

    private static bool IsExcel(byte[] bytes) =>
        FileTypes.Excel.MatchesStructure(new MemoryStream(bytes));

    private static byte[] ExcelWith(IEnumerable<(string, string)> extra) =>
        Zip([
            (TypesPart, ExcelTypes),
            (RelationshipsPart, Relationships(Workbook)),
            (Workbook, "<workbook/>"),
            .. extra,
        ]);

    [Fact]
    public void EachDocumentMatchesOnlyItsOwnType()
    {
        Assert.True(IsWord(Docx()));
        Assert.True(IsExcel(Xlsx()));
        Assert.False(IsExcel(Docx()));
        Assert.False(IsWord(Xlsx()));
    }

    [Fact]
    public void TheMainPartMayBeDeclaredByExtensionAndLinkedWithAnAbsolutePath() =>
        Assert.True(
            IsExcel(
                Zip([
                    (TypesPart, Types($"""<Default Extension="xml" ContentType="{ExcelMain}"/>""")),
                    (RelationshipsPart, Relationships("/" + Workbook)),
                    (Workbook, "<workbook/>"),
                ])
            )
        );

    [Fact]
    public void ATruncatedPackageIsRejectedAtAnyPoint()
    {
        var bytes = Xlsx();
        for (var length = 0; length < bytes.Length; length++)
            Assert.False(IsExcel(bytes[..length]), $"Aceptó los primeros {length} bytes.");
    }

    public static TheoryData<string, byte[]> Incomplete =>
        new()
        {
            { "ZIP cualquiera", Zip([("notas.txt", "hola")]) },
            {
                "sin tipos",
                Zip([(RelationshipsPart, Relationships(Workbook)), (Workbook, "<workbook/>")])
            },
            { "sin relaciones", Zip([(TypesPart, ExcelTypes), (Workbook, "<workbook/>")]) },
            {
                "sin parte principal",
                Zip([(TypesPart, ExcelTypes), (RelationshipsPart, Relationships(Workbook))])
            },
            {
                "XML mal formado",
                Zip([
                    (TypesPart, "<Types"),
                    (RelationshipsPart, Relationships(Workbook)),
                    (Workbook, "<workbook/>"),
                ])
            },
        };

    [Theory]
    [MemberData(nameof(Incomplete))]
    public void AnIncompletePackageIsRejected(string reason, byte[] bytes) =>
        Assert.False(IsExcel(bytes), reason);

    [Fact]
    public void APackageWithTooManyEntriesIsRejected() =>
        Assert.False(IsExcel(ExcelWith(Enumerable.Range(0, 10_001).Select(i => ($"x/{i}", "")))));

    [Fact]
    public void APackageWhoseIndexIsTooLargeIsRejectedWhateverCountItDeclares()
    {
        var bytes = ExcelWith(
            Enumerable.Range(0, 9_000).Select(i => ($"x/{i}{new string('n', 300)}", ""))
        );

        Assert.False(IsExcel(bytes));
    }

    [Fact]
    public void APackageThatDeclaresAHugeExpandedSizeIsRejected()
    {
        var bytes = Xlsx();
        var lastEntry = bytes.AsSpan().LastIndexOf("PK\u0001\u0002"u8);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(lastEntry + 24), 3_000_000_000);

        Assert.False(IsExcel(bytes));
    }

    [Fact]
    public void AContentTypesPartThatExpandsTooMuchIsRejected() =>
        Assert.False(
            IsExcel(
                Zip([
                    (TypesPart, ExcelTypes + new string(' ', 3_000_000)),
                    (RelationshipsPart, Relationships(Workbook)),
                    (Workbook, "<workbook/>"),
                ])
            )
        );
}
