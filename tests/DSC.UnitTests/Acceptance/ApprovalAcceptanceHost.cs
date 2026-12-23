using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using DSC.UnitTests.Application;

namespace DSC.UnitTests.Acceptance;

/// <summary>
/// Host de las historias de aprobación. IM I-II e IM III exigen 3 módulos, 2 de ellos obligatorios: Legal y
/// Auxilios. Tierra y Equipos son voluntarios. Módulos, requisitos e historial se preparan por la API.
/// </summary>
public abstract class ApprovalAcceptanceHost(RequirementsPostgres postgres)
    : ReviewerAcceptanceHost(postgres)
{
    protected const string Confirmations = "/api/v1/level-confirmations";
    protected const string Tracking = $"{Booklets}/tracking";
    protected const string Secretary = "DISTRICT_SECRETARY";
    protected long legal;
    protected long auxilios;
    protected long tierra;
    protected long equipos;
    private long nextLeader = 2100;

    private sealed record CreatedItem(long Id);

    protected sealed record PendingItem(
        long BookletId,
        PersonItem Leader,
        ModuleCheckItem ModuleCheck
    );

    protected sealed record LevelItem(
        string LevelCode,
        string GrantedOn,
        string Origin,
        PersonItem GrantedBy
    );

    private sealed record HistoryLevels(LevelItem[] Levels);

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        legal = await CreateModuleAsync("Legal");
        auxilios = await CreateModuleAsync("Auxilios");
        tierra = await CreateModuleAsync("Tierra");
        equipos = await CreateModuleAsync("Equipos");
        foreach (var level in new[] { "IM I-II", "IM III" })
        {
            using var response = await client.PutAsJsonAsync(
                $"/api/v1/admin/training-levels/{level}/requirements",
                new
                {
                    totalModulesCount = 3,
                    minMandatoryModulesCount = 2,
                    mandatoryModuleIds = new[] { legal, auxilios },
                }
            );
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    private async Task<long> CreateModuleAsync(string name)
    {
        Authenticate(Carla, Secretary);
        using var response = await client.PostAsJsonAsync(
            "/api/v1/admin/modules",
            new { name, trainingLineCodes = new[] { "PJ" } }
        );
        return (await ReadAsync<CreatedItem>(response, HttpStatusCode.Created)).Id;
    }

    protected void AsManager() => Authenticate(Eva, TrainingManager, GrantingUser);

    /// <summary>Eva registra, con su certificado, un módulo que Ana aprobó en esa fecha.</summary>
    protected async Task RegisterModuleAsync(long moduleId, string approvalDate = "2026-05-10")
    {
        AsManager();
        using var certificate = new ByteArrayContent(PdfBytes);
        certificate.Headers.ContentType = new MediaTypeHeaderValue(PdfType);
        using var form = new MultipartFormDataContent
        {
            { new StringContent("PRIOR_MODULE_CERTIFICATE"), "purpose" },
            { certificate, "file", "certificado.pdf" },
        };
        using var upload = await client.PostAsync("/api/v1/files", form);
        var certificateFileId = (await ReadAsync<CreatedItem>(upload, HttpStatusCode.Created)).Id;
        using var response = await client.PostAsJsonAsync(
            $"/api/v1/leaders/{ana}/prior-modules",
            new
            {
                moduleId,
                approvalDate,
                certificateFileId,
            }
        );
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    /// <summary>Cuadernillo de Ana, con esos módulos en su historial, listo para el tercer envío.</summary>
    protected async Task<long> ReadyForThirdAsync(params long[] moduleIds)
    {
        foreach (var moduleId in moduleIds)
            await RegisterModuleAsync(moduleId);
        var (booklet, first) = await FirstUnderReviewAsync();
        await ApproveSecondAsync(first);
        return booklet.Id;
    }

    protected async Task ApproveSecondAsync(SubmissionItem first)
    {
        await ReviewedAsync(first);
        await ReviewedAsync(await SubmittedAsync(first.BookletId, number: 2), "APPROVED");
    }

    protected async Task<SubmissionItem> ThirdAsync(
        long bookletId,
        int version,
        params long[] moduleIds
    )
    {
        Authenticate(beto);
        using var response = await SubmitAsync(bookletId, null, 3, version, moduleIds);
        return await ReadAsync<SubmissionItem>(response, HttpStatusCode.Created);
    }

    /// <summary>Cuadernillo de Ana con esos módulos presentados en un tercer envío aprobado.</summary>
    protected async Task<long> ApprovedThirdAsync(params long[] moduleIds)
    {
        var bookletId = await ReadyForThirdAsync(moduleIds);
        await ReviewedAsync(await ThirdAsync(bookletId, 1, moduleIds), "APPROVED");
        return bookletId;
    }

    /// <summary>Primer envío de un dirigente nuevo, asesorado por Beto y con Hugo como revisor que aceptó.</summary>
    protected async Task<SubmissionItem> OtherUnderReviewAsync(string branch = "CUBS")
    {
        var first = await SubmitForLeaderAsync(nextLeader++, branch);
        await AnswerAsync(Hugo, "accept");
        return first;
    }

    /// <summary>Cuadernillo de un dirigente nuevo con el tercer envío aprobado, sin módulos.</summary>
    protected async Task<BookletItem> OtherApprovedThirdAsync()
    {
        var first = await OtherUnderReviewAsync();
        await ApproveSecondAsync(first);
        await ReviewedAsync(await ThirdAsync(first.BookletId, 1), "APPROVED");
        AsManager();
        return await GetAsync<BookletItem>($"{Booklets}/{first.BookletId}");
    }

    protected Task<HttpResponseMessage> PostDecisionsAsync(
        params (long BookletId, string Decision)[] decisions
    ) =>
        client.PostAsJsonAsync(
            Confirmations,
            new { decisions = decisions.Select(d => new { d.BookletId, d.Decision }) }
        );

    protected async Task DecideAsync(params (long BookletId, string Decision)[] decisions)
    {
        AsManager();
        using var response = await PostDecisionsAsync(decisions);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    protected async Task<PendingItem[]> PendingAsync()
    {
        AsManager();
        return await GetAsync<PendingItem[]>($"{Confirmations}/pending");
    }

    protected async Task<LevelItem[]> LevelsAsync(long personId)
    {
        Authenticate(personId);
        return (await GetAsync<HistoryLevels>("/api/v1/me/training-history")).Levels;
    }

    protected async Task<ModuleCheckItem> PresentableAsync(long bookletId)
    {
        Authenticate(beto);
        return await GetAsync<ModuleCheckItem>($"{Booklets}/{bookletId}/presentable-modules");
    }

    /// <summary>Ana inicia el cuadernillo siguiente y Beto acepta asesorarla.</summary>
    protected async Task<BookletItem> StartNextAsync()
    {
        var next = await StartAsync(beto);
        await ActAsync(beto, next.Advisory!.Id, "accept");
        return next;
    }

    protected Task<HttpResponseMessage> CloseAsync(long bookletId, string? reason)
    {
        AsManager();
        return client.PostAsJsonAsync($"{Booklets}/{bookletId}/not-approved", new { reason });
    }

    protected static long[] IdsOf(ModuleCheckItem? check) =>
        [.. check!.Modules.Select(m => m.ModuleId).Order()];
}
