using System.Security.Cryptography;
using DSC.Application.Files;
using DSC.Domain.Entities;
using DSC.Domain.Enums;

namespace DSC.Seeder;

/// <summary>Copias descargables de los dos archivos de prueba, sin datos personales.</summary>
internal sealed class DemoFiles(string root)
{
    internal static string ResolveRoot()
    {
        var configured =
            Environment.GetEnvironmentVariable("FileStorage__RootPath") ?? "storage/files";
        if (Path.IsPathFullyQualified(configured))
            return configured;

        // dotnet run de la API resuelve su almacenamiento desde src/DSC.Api.
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var api = Path.Combine(dir.FullName, "src", "DSC.Api");
            if (Directory.Exists(api))
                return Path.GetFullPath(configured, api);
        }
        throw new InvalidOperationException(
            "Define FileStorage__RootPath con la ruta absoluta de la API."
        );
    }

    internal FileAsset Pdf(string name, string purpose, long userId, DateTime createdAt) =>
        Asset("cuadernillo.pdf", $"{name}.pdf", "application/pdf", purpose, userId, createdAt);

    internal SubmissionFile[] ForSubmission(string key, long userId, DateTime createdAt) =>
        [
            SubmissionFile.Create(
                SubmissionFileKind.Booklet,
                Pdf(
                    key,
                    SubmissionFiles.PurposeCodeOf(SubmissionFileKind.Booklet),
                    userId,
                    createdAt
                )
            ),
            SubmissionFile.Create(
                SubmissionFileKind.ProgramCycle,
                Asset(
                    "ciclo-programa.xlsx",
                    $"{key}.xlsx",
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    SubmissionFiles.PurposeCodeOf(SubmissionFileKind.ProgramCycle),
                    userId,
                    createdAt
                )
            ),
        ];

    private FileAsset Asset(
        string template,
        string name,
        string mime,
        string purpose,
        long userId,
        DateTime createdAt
    )
    {
        var source = Path.Combine(AppContext.BaseDirectory, template);
        var bytes = File.ReadAllBytes(source);
        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var key = $"demo-{hash}-{name}";
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, key);
        if (!File.Exists(path))
            File.Copy(source, path);
        else if (!File.ReadAllBytes(path).SequenceEqual(bytes))
            throw new InvalidOperationException(
                $"El archivo de demo {name} ya existe con otro contenido."
            );
        return new FileAsset
        {
            StoragePath = key,
            OriginalName = name,
            FileSizeBytes = bytes.Length,
            MimeType = mime,
            Sha256Hash = hash,
            Purpose = purpose,
            UploadedByUserId = userId,
            CreatedAt = createdAt,
        };
    }
}
