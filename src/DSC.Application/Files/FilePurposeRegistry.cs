using Microsoft.Extensions.DependencyInjection;

namespace DSC.Application.Files;

public interface IFilePurposeRegistry
{
    FilePurpose Get(string code);

    bool TryGet(string code, out FilePurpose purpose);

    IReadOnlyCollection<FilePurpose> All { get; }
}

public sealed class FilePurposeRegistry : IFilePurposeRegistry
{
    private readonly Dictionary<string, FilePurpose> purposes;

    public FilePurposeRegistry(IEnumerable<FilePurpose> purposes)
    {
        var all = purposes.ToList();
        var duplicate = all.GroupBy(p => p.Code).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
            throw new InvalidOperationException(
                $"El propósito de archivo '{duplicate.Key}' está registrado más de una vez."
            );
        this.purposes = all.ToDictionary(p => p.Code);
    }

    public IReadOnlyCollection<FilePurpose> All => purposes.Values;

    public bool TryGet(string code, out FilePurpose purpose) =>
        purposes.TryGetValue(code ?? string.Empty, out purpose!);

    public FilePurpose Get(string code) =>
        TryGet(code, out var purpose)
            ? purpose
            : throw new ArgumentException(
                $"El propósito de archivo '{code}' no está registrado.",
                nameof(code)
            );
}

public static class FilePurposeServiceCollectionExtensions
{
    public static IServiceCollection AddFilePurpose(
        this IServiceCollection services,
        FilePurpose purpose
    ) => services.AddSingleton(purpose);
}
