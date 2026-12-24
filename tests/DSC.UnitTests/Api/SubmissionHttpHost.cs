using System.Net;
using System.Net.Http.Headers;
using DSC.Infrastructure.Persistence;
using DSC.UnitTests.Application;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

/// <summary>
/// Host HTTP de envíos: Beto asesora a Ana, el límite es 1 MB por archivo y en Bolivia es el 06/03/2027.
/// </summary>
public abstract class SubmissionHttpHost(RequirementsPostgres postgres) : BookletHttpHost(postgres)
{
    protected const string PdfType = "application/pdf";
    protected const string DocxType =
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
    protected const string XlsxType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    protected static readonly byte[] PdfBytes = "%PDF-1.7\ncuadernillo de prueba"u8.ToArray();
    protected static readonly byte[] DocxBytes = OoxmlFiles.Docx();
    protected static readonly byte[] XlsxBytes = OoxmlFiles.Xlsx();

    private readonly string root = Path.Combine(
        Path.GetTempPath(),
        "dsc-submissions-http-" + Guid.NewGuid().ToString("N")
    );

    protected sealed record FileItem(
        long Id,
        long FileId,
        string Kind,
        string Name,
        long SizeBytes,
        string? Observation
    );

    protected sealed record SubmissionItem(
        long Id,
        long BookletId,
        int Number,
        int Version,
        string Status,
        DateTime SubmittedAt,
        PersonItem SubmittedBy,
        bool IsLate,
        FileItem[] Files,
        ReviewItem? Review,
        ModuleCheckItem? ModuleCheck = null
    );

    protected sealed record RequirementItem(int MinMandatory, int Total);

    protected sealed record ModuleItem(
        long ModuleId,
        string Name,
        string Kind,
        string ApprovalDate
    );

    protected sealed record ModuleCheckItem(
        string AsOf,
        string LevelCode,
        RequirementItem? Requirement,
        ModuleItem[] Modules,
        int MandatoryCount,
        int TotalCount,
        bool? MeetsRequirement
    );

    protected sealed record ReviewItem(string Result, PersonItem Reviewer, DateTime FinishedAt);

    protected sealed record Part(string Field, string Name, string Type, byte[] Content);

    protected static readonly Part Pdf = new("booklet", "cuadernillo.pdf", PdfType, PdfBytes);
    protected static readonly Part Excel = new("programCycle", "ciclo.xlsx", XlsxType, XlsxBytes);

    protected int StoredFiles => Directory.Exists(root) ? Directory.GetFiles(root).Length : 0;

    protected override void Configure(WebApplicationBuilder builder)
    {
        builder.Configuration["FileStorage:RootPath"] = root;
        builder.Configuration["FileStorage:MaxFileSizeBytes"] = "1048576";
    }

    public override async Task InitializeAsync()
    {
        // 02:00 UTC del 7 de marzo = 22:00 del 6 de marzo en Bolivia.
        now = new(2027, 3, 7, 2, 0, 0, TimeSpan.Zero);
        await base.InitializeAsync();
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "user" (id, person_id, username, email, password, user_status_id)
                SELECT 1, {beto}, 'beto', 'beto@example.test', 'hash', id FROM user_status WHERE code = 'ACTIVE'
            """
        );
    }

    public override async Task DisposeAsync()
    {
        await base.DisposeAsync();
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }

    /// <summary>Cuadernillo de Ana en curso con Beto como asesor; sin <paramref name="branchCode"/>, Ana no tiene rama.</summary>
    protected async Task<BookletItem> AdvisedBookletAsync(string? branchCode = "CUBS")
    {
        if (branchCode is not null)
            await SetBranchAsync(branchCode);
        var booklet = await StartAsync(beto);
        await ActAsync(beto, booklet.Advisory!.Id, "accept");
        return await BookletAsync(booklet.Id);
    }

    protected async Task SetBranchAsync(string branchCode)
    {
        await db.Database.ExecuteSqlAsync($"DELETE FROM scout_affiliation WHERE person_id = {ana}");
        Authenticate(ana);
        await CreateAsync(Write(branchCode));
    }

    /// <summary>Deja observados, con su revisión y una observación, los envíos en revisión.</summary>
    protected static Task ObserveSubmissionsAsync(ScoutDbContext context, long reviewerPersonId) =>
        context.Database.ExecuteSqlAsync(
            $"""
            WITH observed AS (
                UPDATE submission SET status = 'OBSERVED' WHERE status = 'UNDER_REVIEW' RETURNING id
            ), review AS (
                INSERT INTO submission_review (submission_id, reviewer_person_id, finished_at)
                SELECT id, {reviewerPersonId}, now() FROM observed RETURNING id, submission_id
            )
            INSERT INTO file_observation (review_id, submission_id, submission_file_id, text)
            SELECT DISTINCT ON (r.id) r.id, r.submission_id, f.id, 'Falta la evaluación.'
            FROM review r JOIN submission_file f ON f.submission_id = r.submission_id
            ORDER BY r.id, f.id
            """
        );

    protected Task<HttpResponseMessage> SubmitAsync(
        long bookletId,
        string? branch = "CUBS",
        int? number = 1,
        int? version = 1,
        params Part[] parts
    ) => SubmitAsync(bookletId, branch, number, version, [], parts);

    protected Task<HttpResponseMessage> SubmitAsync(
        long bookletId,
        string? branch,
        int? number,
        int? version,
        IReadOnlyCollection<long> presentedModuleIds,
        params Part[] parts
    )
    {
        var form = new MultipartFormDataContent();
        AddField("expectedNumber", number?.ToString());
        AddField("expectedVersion", version?.ToString());
        AddField("confirmedBranchCode", branch);
        foreach (var moduleId in presentedModuleIds)
            AddField("presentedModuleIds", moduleId.ToString());
        foreach (var part in parts.Length == 0 ? [Pdf, Excel] : parts)
        {
            var content = new ByteArrayContent(part.Content);
            content.Headers.ContentType = new MediaTypeHeaderValue(part.Type);
            form.Add(content, part.Field, part.Name);
        }
        return client.PostAsync($"{Booklets}/{bookletId}/submissions", form);

        void AddField(string name, string? value)
        {
            if (value is not null)
                form.Add(new StringContent(value), name);
        }
    }

    protected async Task<SubmissionItem> SubmittedAsync(
        long bookletId,
        string branch = "CUBS",
        int number = 1,
        int version = 1
    )
    {
        Authenticate(beto);
        using var response = await SubmitAsync(bookletId, branch, number, version);
        return await ReadAsync<SubmissionItem>(response, HttpStatusCode.Created);
    }

    /// <summary>La petición se rechazó sin dejar envío, registro de archivo ni bytes en disco.</summary>
    protected async Task AssertNothingStoredAsync()
    {
        Assert.Equal(0, await ScalarAsync("SELECT count(*) AS \"Value\" FROM submission"));
        Assert.Equal(0, await ScalarAsync("SELECT count(*) AS \"Value\" FROM file"));
        Assert.Equal(0, StoredFiles);
    }
}
