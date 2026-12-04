using System.Text.RegularExpressions;
using DSC.Domain.Exceptions;

namespace DSC.Application.Files;

public sealed partial class FilePurpose
{
    public const int MaxCodeLength = 50;

    public FilePurpose(
        string code,
        IReadOnlyCollection<AllowedFileType> allowedTypes,
        IFileAccessRule? accessRule = null
    )
    {
        if (!CodePattern().IsMatch(code) || code.Length > MaxCodeLength)
            throw new ArgumentException(
                $"El código de propósito debe estar en MAYÚSCULAS (A-Z, 0-9, _) y tener hasta {MaxCodeLength} caracteres.",
                nameof(code)
            );
        if (allowedTypes.Count == 0)
            throw new ArgumentException(
                "Un propósito necesita al menos un tipo de archivo permitido.",
                nameof(allowedTypes)
            );
        Code = code;
        AllowedTypes = allowedTypes;
        AccessRule = accessRule ?? UploaderOrPrivilegedRolesAccessRule.Default;
    }

    public string Code { get; }
    public IReadOnlyCollection<AllowedFileType> AllowedTypes { get; }

    public IFileAccessRule AccessRule { get; }

    /// <returns>El Content-Type normalizado.</returns>
    /// <exception cref="InvalidFileException">Extensión, Content-Type y firma no coinciden o no están permitidos.</exception>
    public string Validate(string extension, string contentType, ReadOnlySpan<byte> header)
    {
        var normalizedContentType = NormalizeContentType(contentType);
        var type = AllowedTypes.FirstOrDefault(t =>
            t.Extensions.Contains(extension.ToLowerInvariant())
            && t.ContentTypes.Contains(normalizedContentType)
        );
        if (type is null || !type.MatchesSignature(header))
            throw new InvalidFileException(
                "El archivo no es de un tipo permitido o su contenido no corresponde a su extensión."
            );
        return normalizedContentType;
    }

    public static string NormalizeContentType(string? contentType) =>
        (contentType ?? string.Empty).Split(';')[0].Trim().ToLowerInvariant();

    [GeneratedRegex("^[A-Z][A-Z0-9_]*$")]
    private static partial Regex CodePattern();
}
