using DSC.Application;
using DSC.Application.Files;
using DSC.Application.Interfaces;
using DSC.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace DSC.UnitTests.Application;

/// <summary>Registro de propósitos y contrato de la regla de acceso a la descarga.</summary>
public class FilePurposeTests
{
    private static StoredFile File(long? uploadedBy, string purpose = "ACTAS") =>
        new(1, "a.pdf", "application/pdf", 10, new string('a', 64), purpose, uploadedBy);

    private sealed class FakeUser(long? id, params string[] roles) : ICurrentUser
    {
        public long? Id => id;
        public long? PersonId => null;
        public string? Username => null;
        public string? Email => null;
        public IEnumerable<string> Roles => roles;
        public bool IsAuthenticated => id is not null;

        public bool IsInRole(string role) => roles.Contains(role);
    }

    [Fact]
    public async Task DefaultRule_AllowsTheUploaderAndPrivilegedRolesOnly()
    {
        var rule = new FilePurpose("ACTAS", [FileTypes.Pdf]).AccessRule;

        Assert.True(await rule.CanReadAsync(File(uploadedBy: 5), new FakeUser(5)));
        Assert.True(await rule.CanReadAsync(File(uploadedBy: 5), new FakeUser(8, "ADMIN")));
        Assert.True(
            await rule.CanReadAsync(File(uploadedBy: 5), new FakeUser(8, "DISTRICT_SECRETARY"))
        );
        Assert.False(await rule.CanReadAsync(File(uploadedBy: 5), new FakeUser(8)));
        Assert.False(await rule.CanReadAsync(File(uploadedBy: 5), new FakeUser(8, "ROVER")));
        Assert.False(await rule.CanReadAsync(File(uploadedBy: 5), new FakeUser(null)));
    }

    [Fact]
    public async Task DefaultRule_DoesNotTreatAnUnknownUploaderAsAnyoneOwnFile()
    {
        var rule = new FilePurpose("ACTAS", [FileTypes.Pdf]).AccessRule;

        Assert.False(await rule.CanReadAsync(File(uploadedBy: null), new FakeUser(5)));
        Assert.True(await rule.CanReadAsync(File(uploadedBy: null), new FakeUser(5, "ADMIN")));
    }

    [Fact]
    public async Task APurposeCanBringItsOwnAccessRule()
    {
        var onlyTrainers = new RuleStub(user => user.IsInRole("TRAINER"));
        var purpose = new FilePurpose("ACTAS", [FileTypes.Pdf], onlyTrainers);

        Assert.True(await purpose.AccessRule.CanReadAsync(File(1), new FakeUser(9, "TRAINER")));
        Assert.False(await purpose.AccessRule.CanReadAsync(File(9), new FakeUser(9)));
    }

    private sealed class RuleStub(Func<ICurrentUser, bool> allow) : IFileAccessRule
    {
        public Task<bool> CanReadAsync(
            StoredFile file,
            ICurrentUser user,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(allow(user));
    }

    [Theory]
    [InlineData("")]
    [InlineData("actas")]
    [InlineData("1ACTAS")]
    [InlineData("ACTAS-2")]
    [InlineData("ACTAS DE REUNION")]
    public void PurposeCode_MustBeUppercaseStableCode(string code) =>
        Assert.Throws<ArgumentException>(() => new FilePurpose(code, [FileTypes.Pdf]));

    [Fact]
    public void Purpose_RequiresAtLeastOneAllowedType() =>
        Assert.Throws<ArgumentException>(() => new FilePurpose("ACTAS", []));

    [Fact]
    public void Registry_FindsPurposesByCodeAndRejectsDuplicates()
    {
        var registry = new FilePurposeRegistry([
            new FilePurpose("ACTAS", [FileTypes.Pdf]),
            new FilePurpose("FOTOS", FileTypes.Images),
        ]);

        Assert.Equal("FOTOS", registry.Get("FOTOS").Code);
        Assert.True(registry.TryGet("ACTAS", out _));
        Assert.False(registry.TryGet("OTRO", out _));
        Assert.Throws<ArgumentException>(() => registry.Get("OTRO"));
        Assert.Equal(2, registry.All.Count);
        Assert.Throws<InvalidOperationException>(() =>
            new FilePurposeRegistry([
                new FilePurpose("ACTAS", [FileTypes.Pdf]),
                new FilePurpose("ACTAS", [FileTypes.Excel]),
            ])
        );
    }

    [Fact]
    public async Task DependencyInjection_ExposesStorageWithPurposesRegisteredByEachStory()
    {
        var root = Path.Combine(Path.GetTempPath(), "dsc-files-" + Guid.NewGuid().ToString("N"));
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(
            new ConfigurationBuilder()
                .AddInMemoryCollection(
                    new Dictionary<string, string?>
                    {
                        ["FileStorage:RootPath"] = root,
                        ["FileStorage:MaxFileSizeBytes"] = "1048576",
                    }
                )
                .Build()
        );
        services.AddApplication();
        services.AddInfrastructure();
        services.AddFilePurpose(new FilePurpose("ACTAS", [FileTypes.Pdf]));
        services.AddFilePurpose(new FilePurpose("FOTOS", FileTypes.Images));

        try
        {
            await using var provider = services.BuildServiceProvider(validateScopes: true);
            await using var scope = provider.CreateAsyncScope();

            var storage = scope.ServiceProvider.GetRequiredService<IFileStorage>();
            var stored = await storage.SaveAsync(
                new MemoryStream("%PDF-1.4 x"u8.ToArray()),
                "acta.pdf",
                "application/pdf",
                "ACTAS",
                3
            );

            Assert.Equal("ACTAS", stored.Purpose);
            Assert.Equal(
                2,
                scope.ServiceProvider.GetRequiredService<IFilePurposeRegistry>().All.Count
            );
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }
}
