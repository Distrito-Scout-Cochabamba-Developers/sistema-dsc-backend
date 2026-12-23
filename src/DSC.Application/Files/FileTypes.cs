namespace DSC.Application.Files;

/// <summary>Firma binaria (magic bytes) que debe tener el inicio del contenido de un tipo de archivo.</summary>
public enum FileSignature
{
    /// <summary><c>%PDF</c></summary>
    Pdf,

    /// <summary><c>PK\x03\x04</c>: contenedor ZIP, base de los formatos OOXML (docx, xlsx).</summary>
    Zip,

    /// <summary>Cabecera PNG de 8 bytes.</summary>
    Png,

    /// <summary><c>FF D8 FF</c></summary>
    Jpeg,
}

/// <summary>
/// Tipo de archivo admisible: sus extensiones, los Content-Type que lo declaran y la firma binaria que
/// debe tener el contenido. Los tres deben coincidir para aceptar un archivo.
/// </summary>
/// <param name="OoxmlMainPart">Content-Type de la parte principal si es un documento OOXML.</param>
public sealed record AllowedFileType(
    IReadOnlyList<string> Extensions,
    IReadOnlyList<string> ContentTypes,
    FileSignature Signature,
    string? OoxmlMainPart = null
)
{
    /// <summary>Bytes iniciales suficientes para comprobar cualquier <see cref="FileSignature"/>.</summary>
    public const int SignatureLength = 8;

    public bool MatchesSignature(ReadOnlySpan<byte> header) =>
        Signature switch
        {
            FileSignature.Pdf => header.StartsWith("%PDF"u8),
            FileSignature.Zip => header.StartsWith(new byte[] { 0x50, 0x4B, 0x03, 0x04 }),
            FileSignature.Png => header.StartsWith(
                new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }
            ),
            FileSignature.Jpeg => header.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }),
            _ => false,
        };

    /// <param name="content">Contenido completo; debe admitir búsqueda.</param>
    public bool MatchesStructure(Stream content) =>
        OoxmlMainPart is null || OoxmlPackage.HasMainPart(content, OoxmlMainPart);
}

/// <summary>
/// Catálogo de tipos reutilizable por los propósitos. Extensiones en minúsculas con punto. Solo OOXML
/// (docx/xlsx) para Word y Excel: los formatos binarios antiguos (.doc, .xls) no están admitidos.
/// </summary>
public static class FileTypes
{
    public static readonly AllowedFileType Pdf = new(
        [".pdf"],
        ["application/pdf"],
        FileSignature.Pdf
    );

    public static readonly AllowedFileType Word = new(
        [".docx"],
        ["application/vnd.openxmlformats-officedocument.wordprocessingml.document"],
        FileSignature.Zip,
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"
    );

    public static readonly AllowedFileType Excel = new(
        [".xlsx"],
        ["application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"],
        FileSignature.Zip,
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"
    );

    public static readonly AllowedFileType Png = new([".png"], ["image/png"], FileSignature.Png);

    public static readonly AllowedFileType Jpeg = new(
        [".jpg", ".jpeg"],
        ["image/jpeg"],
        FileSignature.Jpeg
    );

    /// <summary>PNG y JPEG.</summary>
    public static IReadOnlyList<AllowedFileType> Images { get; } = [Png, Jpeg];
}
