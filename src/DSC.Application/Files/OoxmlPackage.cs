using System.Buffers.Binary;
using System.IO.Compression;
using System.Xml;

namespace DSC.Application.Files;

/// <summary>
/// Reconoce un documento OOXML por su estructura mínima. Solo lee el índice del ZIP y las dos partes que
/// declaran el tipo, con límites, para que un archivo malicioso no agote la memoria.
/// </summary>
internal static class OoxmlPackage
{
    private const int MaxEntries = 10_000;
    private const int MaxIndexBytes = 2 * 1024 * 1024;
    private const int MaxPartCharacters = 2 * 1024 * 1024;
    private const long MaxExpandedBytes = 1024L * 1024 * 1024;

    private const int EndRecordLength = 22;
    private const int MaxCommentLength = ushort.MaxValue;

    /// <param name="content">Debe admitir búsqueda: así el ZIP no se copia en memoria.</param>
    /// <param name="mainPartContentType">Tipo que debe declarar la parte principal.</param>
    public static bool HasMainPart(Stream content, string mainPartContentType)
    {
        if (!content.CanSeek)
            throw new ArgumentException("El contenido debe admitir búsqueda.", nameof(content));
        if (!HasBoundedIndex(content))
            return false;

        try
        {
            content.Position = 0;
            using var zip = new ZipArchive(content, ZipArchiveMode.Read, leaveOpen: true);
            return HasBoundedEntries(zip)
                && FindMainPart(zip) is { } mainPart
                && zip.Entries.Any(entry => IsSamePart(entry.FullName, mainPart))
                && ContentTypeOf(zip, mainPart) == mainPartContentType;
        }
        catch (Exception ex)
            when (ex is InvalidDataException or XmlException or EndOfStreamException)
        {
            return false;
        }
    }

    /// <summary>
    /// <see cref="ZipArchive"/> carga el índice entero y se fía de la cantidad que declara el archivo: se acota
    /// antes por los bytes que ocupa. Descarta ZIP64, innecesario con estos límites.
    /// </summary>
    private static bool HasBoundedIndex(Stream content)
    {
        var tail = new byte[Math.Min(content.Length, EndRecordLength + MaxCommentLength)];
        var tailStart = content.Length - tail.Length;
        content.Position = tailStart;
        content.ReadExactly(tail);

        var end = tail.AsSpan().LastIndexOf("PK\u0005\u0006"u8);
        if (end < 0 || tail.Length - end < EndRecordLength)
            return false;
        var record = tail.AsSpan(end);
        var disk = BinaryPrimitives.ReadUInt16LittleEndian(record[4..]);
        var entries = BinaryPrimitives.ReadUInt16LittleEndian(record[10..]);
        var indexStart = BinaryPrimitives.ReadUInt32LittleEndian(record[16..]);
        return disk == 0
            && entries <= MaxEntries
            && tailStart + end - indexStart is >= 0 and <= MaxIndexBytes;
    }

    private static bool HasBoundedEntries(ZipArchive zip)
    {
        if (zip.Entries.Count > MaxEntries)
            return false;
        var available = MaxExpandedBytes;
        foreach (var entry in zip.Entries)
        {
            if (entry.Length > available)
                return false;
            available -= entry.Length;
        }
        return true;
    }

    private static string? FindMainPart(ZipArchive zip)
    {
        var target = ReadElements(zip, "_rels/.rels", "Relationship")
            .FirstOrDefault(x =>
                x.GetValueOrDefault("Type")?.EndsWith("/officeDocument", StringComparison.Ordinal)
                == true
            )
            ?.GetValueOrDefault("Target");
        return Uri.TryCreate(new Uri("http://package/"), target, out var uri)
            ? Uri.UnescapeDataString(uri.AbsolutePath)
            : null;
    }

    /// <summary>El tipo propio de la parte o, si no tiene, el de su extensión.</summary>
    private static string? ContentTypeOf(ZipArchive zip, string part)
    {
        var types = ReadElements(zip, "[Content_Types].xml", "Override", "Default");
        var declared =
            types.FirstOrDefault(x =>
                x.GetValueOrDefault("PartName") is { } name && IsSamePart(name, part)
            )
            ?? types.FirstOrDefault(x =>
                string.Equals(
                    x.GetValueOrDefault("Extension"),
                    Path.GetExtension(part).TrimStart('.'),
                    StringComparison.OrdinalIgnoreCase
                )
            );
        return declared?.GetValueOrDefault("ContentType");
    }

    private static List<Dictionary<string, string>> ReadElements(
        ZipArchive zip,
        string part,
        params string[] names
    )
    {
        var elements = new List<Dictionary<string, string>>();
        if (zip.Entries.FirstOrDefault(x => IsSamePart(x.FullName, part)) is not { } entry)
            return elements;

        using var content = entry.Open();
        using var reader = XmlReader.Create(
            content,
            new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = MaxPartCharacters,
            }
        );
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || !names.Contains(reader.LocalName))
                continue;
            var attributes = new Dictionary<string, string>();
            while (reader.MoveToNextAttribute())
                attributes[reader.Name] = reader.Value;
            elements.Add(attributes);
        }
        return elements;
    }

    private static bool IsSamePart(string left, string right) =>
        string.Equals(
            left.TrimStart('/'),
            right.TrimStart('/'),
            StringComparison.OrdinalIgnoreCase
        );
}
