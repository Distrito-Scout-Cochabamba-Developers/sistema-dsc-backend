using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.UnitTests.Application;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL 3")]
public class SubmissionFilesHttpTests(RequirementsPostgres postgres) : SubmissionHttpHost(postgres)
{
    private readonly SwitchableAssigner assigner = new();

    private sealed class SwitchableAssigner : IReviewerAssigner
    {
        public bool Fails { get; set; }
        public List<long> Booklets { get; } = [];

        public Task AssignAsync(Booklet booklet, CancellationToken cancellationToken)
        {
            if (Fails)
                throw new InvalidOperationException("Fallo al asignar el revisor.");
            Booklets.Add(booklet.Id);
            return Task.CompletedTask;
        }

        public Task ReassignAfterRejectionAsync(
            Booklet booklet,
            CancellationToken cancellationToken
        ) => Task.CompletedTask;

        public Task ReplaceUnavailableAsync(
            long bookletId,
            long reviewerPersonId,
            long? actorPersonId,
            CancellationToken cancellationToken
        ) => Task.CompletedTask;
    }

    protected override void Configure(WebApplicationBuilder builder)
    {
        base.Configure(builder);
        builder.Services.AddSingleton<IReviewerAssigner>(assigner);
    }

    public static TheoryData<string, string?, string[]> InvalidForms =>
        new()
        {
            { "ciclo de programa", "urn:dsc:submission:missing-file", ["pdf"] },
            { "cuadernillo", "urn:dsc:submission:missing-file", ["excel"] },
            { "Cuadernillo", null, ["word-as-booklet", "excel"] },
            { "Ciclo de programa", null, ["pdf", "pdf-as-cycle"] },
            { "Ciclo de programa", null, ["pdf", "word-renamed-as-cycle"] },
            { "Ciclo de programa", null, ["pdf", "truncated-cycle"] },
            { "Anexo", null, ["pdf", "excel", "excel-as-attachment"] },
        };

    [Theory]
    [MemberData(nameof(InvalidForms))]
    public async Task MissingOrInvalidFilesAreRejectedNamingTheFile(
        string expected,
        string? type,
        string[] parts
    )
    {
        var booklet = await AdvisedBookletAsync();
        Authenticate(beto);

        using var response = await SubmitAsync(booklet.Id, parts: parts.Select(PartOf).ToArray());

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, type);
        Assert.Contains(expected, await DetailAsync(response));
        await AssertNothingStoredAsync();
    }

    private static Part PartOf(string name) =>
        name switch
        {
            "pdf" => Pdf,
            "excel" => Excel,
            "word-as-booklet" => new("booklet", "cuadernillo.docx", DocxType, DocxBytes),
            "word-renamed-as-cycle" => Excel with { Content = DocxBytes },
            "truncated-cycle" => Excel with { Content = XlsxBytes[..^30] },
            "pdf-as-cycle" => new("programCycle", "ciclo.pdf", PdfType, PdfBytes),
            _ => new("attachments", "anexo.xlsx", XlsxType, XlsxBytes),
        };

    [Theory]
    [InlineData(1024 * 1024 + 1)]
    [InlineData(5 * 1024 * 1024)]
    public async Task AFileOverTheLimitIsRejectedWithTheLimit(int size)
    {
        var booklet = await AdvisedBookletAsync();
        Authenticate(beto);

        using var response = await SubmitAsync(
            booklet.Id,
            parts: [Pdf, Excel, new Part("attachments", "grande.pdf", PdfType, PdfOf(size))]
        );

        await AssertProblemAsync(response, HttpStatusCode.RequestEntityTooLarge, null);
        Assert.Contains("1 MB", await DetailAsync(response));
        await AssertNothingStoredAsync();
    }

    [Fact]
    public async Task ARequestOverTheTotalLimitIsRejected()
    {
        var booklet = await AdvisedBookletAsync();
        Authenticate(beto);
        // El servidor corta sin leer el cuerpo: el cliente espera su respuesta antes de mandarlo.
        client.DefaultRequestHeaders.ExpectContinue = true;
        var full = PdfOf(1024 * 1024);

        using var response = await SubmitAsync(
            booklet.Id,
            parts:
            [
                Pdf,
                Excel,
                .. Enumerable
                    .Range(1, 14)
                    .Select(i => new Part("attachments", $"anexo{i}.pdf", PdfType, full)),
            ]
        );

        await AssertProblemAsync(response, HttpStatusCode.RequestEntityTooLarge, null);
        Assert.Contains("1 MB", await DetailAsync(response));
        await AssertNothingStoredAsync();
    }

    [Fact]
    public async Task TheLimitIsPerFileNotPerRequest()
    {
        var booklet = await AdvisedBookletAsync();
        Authenticate(beto);
        var full = PdfOf(1024 * 1024);

        using var response = await SubmitAsync(
            booklet.Id,
            parts:
            [
                Pdf with
                {
                    Content = full,
                },
                Excel,
                .. Enumerable
                    .Range(1, 4)
                    .Select(i => new Part("attachments", $"anexo{i}.pdf", PdfType, full)),
            ]
        );

        Assert.Equal(
            6,
            (await ReadAsync<SubmissionItem>(response, HttpStatusCode.Created)).Files.Length
        );
    }

    [Fact]
    public async Task WhenTheTransactionFailsNothingRemains()
    {
        var booklet = await AdvisedBookletAsync();
        assigner.Fails = true;
        Authenticate(beto);

        using (var failed = await SubmitAsync(booklet.Id))
            Assert.Equal(HttpStatusCode.Conflict, failed.StatusCode);

        await AssertNothingStoredAsync();
        var after = await BookletAsync(booklet.Id);
        Assert.Null(after.Branch);
        Assert.Null(after.KeyDates);
        Assert.DoesNotContain(await NotificationsAsync(ana), n => n.Type == "SUBMISSION_MADE");

        assigner.Fails = false;
        var made = await SubmittedAsync(booklet.Id);
        Assert.Equal([made.BookletId], assigner.Booklets);
    }

    [Fact]
    public async Task FilesAreReadByLeaderAcceptedAdvisorAndSupervision()
    {
        var booklet = await AdvisedBookletAsync();
        var file = (await SubmittedAsync(booklet.Id)).Files[0];
        var path = $"/api/v1/files/{file.FileId}";

        Authenticate(ana);
        Assert.Equal(PdfBytes, await client.GetByteArrayAsync(path));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(beto));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(Eva, TrainingManager));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(Eva, AdultsCoordinator));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(Carla));

        await ActAsync(ana, booklet.Advisory!.Id, "terminate");
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(beto));

        async Task<HttpStatusCode> StatusAsync(long personId, string role = "SCOUT_LEADER")
        {
            Authenticate(personId, role);
            using var response = await client.GetAsync(path);
            return response.StatusCode;
        }
    }

    [Theory]
    [InlineData("SUBMISSION_BOOKLET")]
    [InlineData("SUBMISSION_PROGRAM_CYCLE")]
    [InlineData("SUBMISSION_ATTACHMENT")]
    public async Task SubmissionFilesCannotBeUploadedOnTheirOwn(string purpose)
    {
        Authenticate(beto);
        var cycle = purpose == "SUBMISSION_PROGRAM_CYCLE";
        var content = new ByteArrayContent(cycle ? XlsxBytes : PdfBytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(cycle ? XlsxType : PdfType);
        using var form = new MultipartFormDataContent
        {
            { new StringContent(purpose), "purpose" },
            { content, "file", cycle ? "a.xlsx" : "a.pdf" },
        };

        using var response = await client.PostAsync("/api/v1/files", form);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, null);
        await AssertNothingStoredAsync();
    }

    private static byte[] PdfOf(int size)
    {
        var bytes = new byte[size];
        PdfBytes.CopyTo(bytes, 0);
        return bytes;
    }

    private static async Task<string> DetailAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("detail").GetString()!;
    }
}
