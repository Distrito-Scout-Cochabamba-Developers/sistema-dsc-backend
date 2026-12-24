using System.Net;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

/// <summary>
/// Host HTTP del tercer envío. IM I-II e IM III exigen 3 módulos y 2 obligatorios: Legal y Auxilios. Tierra y
/// Equipos son voluntarios. En Bolivia es el 06/03/2027.
/// </summary>
public abstract class ThirdSubmissionHttpHost(RequirementsPostgres postgres)
    : ReviewAssignmentHttpHost(postgres)
{
    protected const string NotPresentable = "urn:dsc:submission:module-not-presentable";
    protected const string Recent = "2026-05-10";
    protected const long Legal = 1001;
    protected const long Auxilios = 1002;
    protected const long Tierra = 1003;
    protected const long Equipos = 1004;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO training_module (id, name)
                VALUES (1001, 'Legal'), (1002, 'Auxilios'), (1003, 'Tierra'), (1004, 'Equipos');
            INSERT INTO training_module_line (training_module_id, training_line_id)
                SELECT m.id, line.id FROM training_module m, training_line line
                WHERE m.id BETWEEN 1001 AND 1004 AND line.code = 'PJ';
            INSERT INTO training_level_requirement
                (id, training_level_id, requirement_type, total_modules_count, min_mandatory_modules_count, version)
                VALUES (951, 951, 'MODULES', 3, 2, gen_random_uuid()), (952, 952, 'MODULES', 3, 2, gen_random_uuid());
            INSERT INTO training_level_mandatory_module (training_level_requirement_id, training_module_id)
                VALUES (951, 1001), (951, 1002), (952, 1001), (952, 1002);
            """
        );
    }

    /// <summary>Registra en el historial de Ana la aprobación de cada módulo.</summary>
    protected async Task ApproveAsync(string date, params long[] moduleIds)
    {
        foreach (var moduleId in moduleIds)
        {
            var path = Guid.NewGuid().ToString("N");
            await db.Database.ExecuteSqlAsync(
                $"""
                WITH certificate AS (
                    INSERT INTO file (original_name, storage_path, mime_type, purpose, file_size_bytes, created_at)
                    VALUES ('certificado.pdf', {path}, 'application/pdf', 'PRIOR_MODULE_CERTIFICATE', 1, now())
                    RETURNING id
                )
                INSERT INTO prior_module_record
                    (person_id, training_module_id, approval_date, certificate_file_id, registered_by_user_id, registered_at)
                SELECT {ana}, {moduleId}, {DateOnly.Parse(
                    date
                )}, id, {GrantingUser}, now() FROM certificate
                """
            );
        }
    }

    /// <summary>Ana obtiene el nivel y el módulo queda usado en él.</summary>
    protected async Task UseInLevelAsync(long moduleId, string levelCode)
    {
        await GrantAsync(ana, levelCode);
        await db.Database.ExecuteSqlAsync(
            $"""
            WITH closed AS (
                INSERT INTO booklet (leader_person_id, training_level_id, status, started_at, closed_at, closed_by_person_id)
                SELECT {ana}, id, 'LEVEL_CONFIRMED', now(), now(), {beto} FROM training_level WHERE code = {levelCode}
                RETURNING id, leader_person_id, training_level_id
            ), third AS (
                INSERT INTO submission (booklet_id, number, version, status, submitted_at, submitted_by_person_id)
                SELECT id, 3, 1, 'APPROVED', now(), {beto} FROM closed RETURNING id, booklet_id
            ), review AS (
                INSERT INTO submission_review (submission_id, reviewer_person_id, finished_at)
                SELECT id, {beto}, now() FROM third
            ), module_check AS (
                INSERT INTO submission_module_check (submission_id, as_of) SELECT id, CURRENT_DATE FROM third
            ), presented AS (
                INSERT INTO presented_module (submission_id, training_module_id, name, is_mandatory, approval_date)
                SELECT third.id, m.id, m.name, false, CURRENT_DATE FROM third, training_module m WHERE m.id = {moduleId}
            ), confirmation AS (
                INSERT INTO level_confirmation (submission_id, booklet_id, person_id, training_level_id, granted_level_id)
                SELECT third.id, closed.id, closed.leader_person_id, closed.training_level_id, g.id
                FROM third JOIN closed ON closed.id = third.booklet_id
                JOIN scout_leader_training_level g ON g.person_id = closed.leader_person_id
                    AND g.training_level_id = closed.training_level_id AND g.withdrawn_at IS NULL
            )
            INSERT INTO voluntary_module_use (submission_id, training_module_id) SELECT id, {moduleId} FROM third
            """
        );
    }

    /// <summary>Cuadernillo de Ana listo para el tercer envío, con Beto como asesor y Hugo como revisor.</summary>
    protected async Task<BookletItem> ReadyForThirdAsync()
    {
        var (booklet, first) = await UnderReviewByHugoAsync();
        return await ApproveSecondAsync(booklet.Id, first);
    }

    /// <summary>Otro cuadernillo de Ana, del siguiente nivel que le toca, listo para el tercer envío.</summary>
    protected async Task<BookletItem> AnotherReadyForThirdAsync()
    {
        var started = await StartAsync(beto);
        await ActAsync(beto, started.Advisory!.Id, "accept");
        var first = await SubmittedAsync(started.Id);
        await AnswerAsync(Hugo, "accept");
        return await ApproveSecondAsync(started.Id, first);
    }

    private async Task<BookletItem> ApproveSecondAsync(long bookletId, SubmissionItem first)
    {
        await ReviewedAsync(first);
        await ReviewedAsync(await SubmittedAsync(bookletId, number: 2), "APPROVED");
        return await BookletAsync(bookletId);
    }

    protected Task<HttpResponseMessage> SubmitThirdAsync(
        long bookletId,
        int version,
        params long[] moduleIds
    )
    {
        Authenticate(beto);
        return SubmitAsync(bookletId, null, 3, version, moduleIds);
    }

    protected async Task<SubmissionItem> ThirdAsync(
        long bookletId,
        int version,
        params long[] moduleIds
    )
    {
        using var response = await SubmitThirdAsync(bookletId, version, moduleIds);
        return await ReadAsync<SubmissionItem>(response, HttpStatusCode.Created);
    }

    /// <summary>Cuadernillo de Ana con el tercer envío aprobado y esos módulos presentados.</summary>
    protected async Task<BookletItem> ApprovedThirdAsync(params long[] moduleIds)
    {
        var booklet = await ReadyForThirdAsync();
        await ReviewedAsync(await ThirdAsync(booklet.Id, 1, moduleIds), "APPROVED");
        return await BookletAsync(booklet.Id);
    }

    protected async Task<ModuleCheckItem> PresentableAsync(long bookletId)
    {
        Authenticate(beto);
        return await GetAsync<ModuleCheckItem>($"{Booklets}/{bookletId}/presentable-modules");
    }

    protected static long[] IdsOf(ModuleCheckItem? check) =>
        [.. check!.Modules.Select(m => m.ModuleId).Order()];

    protected async Task AssertPresentableAsync(long bookletId, params long[] moduleIds) =>
        Assert.Equal(moduleIds, IdsOf(await PresentableAsync(bookletId)));

    protected async Task AssertNotPresentableAsync(long bookletId, params long[] moduleIds)
    {
        var files = StoredFiles;
        var before = (await BookletAsync(bookletId)).Submissions.Length;
        var version = (await BookletAsync(bookletId)).NextSubmission!.Version;
        using var response = await SubmitThirdAsync(bookletId, version, moduleIds);
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, NotPresentable);
        Assert.Equal(files, StoredFiles);
        Assert.Equal(before, (await BookletAsync(bookletId)).Submissions.Length);
    }
}
