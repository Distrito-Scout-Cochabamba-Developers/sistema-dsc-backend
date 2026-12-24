using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Services;
using DSC.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace DSC.Seeder;

internal sealed partial class DemoSeeder
{
    private async Task CreateBookletsAsync()
    {
        var advisor = people["asesora"];
        var reviewer = people["revisor"];
        var approved = new ApprovedModulesQuery(db, new TrainingHistoryReadModel(db));
        foreach (
            var key in Batch.Concat(
                new[]
                {
                    "completo",
                    "faltantes",
                    "vencido",
                    "sin.revisor",
                    "sin.asesor",
                    "observado",
                }
            )
        )
        {
            var leader = people[key];
            var level = levels[key == "vencido" ? "IM III" : "IM I-II"];
            var firstDate = today.AddDays(
                key switch
                {
                    "vencido" => -16,
                    "sin.revisor" => -3,
                    "faltantes" => -365,
                    _ => -120,
                }
            );
            var started = At(firstDate.AddDays(-7));
            var booklet = Booklet.Start(leader.Id, level.Id, started);
            db.Booklets.Add(booklet);
            if (key == "sin.asesor")
                continue;

            var advisory = Advisory.Request(booklet, advisor.Id, started.AddHours(1));
            advisory.TryAccept(advisor.Id, advisor.ScoutLeader!.TrainingLevels, started.AddDays(1));
            var branch = leader.Affiliations.Single(a => a.IsCurrent).Branch;
            booklet.ConfirmBranch(
                branch.Id,
                KeyDateCalculator.Calculate(firstDate, level.Code, branch.Code, new KeyDateRules())
            );
            await db.SaveChangesAsync();

            async Task<Submission> Submit(DateOnly date, ModuleCheck? check = null)
            {
                var slot = booklet.NextSubmission!.Value;
                var submitted = At(date);
                var attachments = files.ForSubmission(
                    $"{key}-{slot.Number}",
                    advisor.User!.Id,
                    submitted
                );
                var submission = booklet.Submit(slot, advisor.Id, attachments, submitted, check);
                await db.SaveChangesAsync();
                return submission;
            }

            void Review(Submission submission, string? observation = null)
            {
                var pdf = submission.Files.Single(f => f.Kind == SubmissionFileKind.Booklet);
                booklet.FinishReview(
                    submission.Id,
                    reviewer.Id,
                    observation == null ? SubmissionStatus.Approved : SubmissionStatus.Observed,
                    observation == null ? [] : [new ObservedFile(pdf.Id, observation)],
                    submission.SubmittedAt.AddDays(1)
                );
            }

            var first = await Submit(firstDate);
            if (key == "sin.revisor")
                continue;
            var assignment = booklet.AssignReviewer(reviewer.Id, first.SubmittedAt);
            assignment.Accept(reviewer.Id, first.SubmittedAt.AddHours(1));
            if (key == "vencido")
                continue;

            Review(first, "Detallar la evaluación del ciclo en el segundo envío.");
            await db.SaveChangesAsync();
            Review(await Submit(firstDate.AddDays(45)));
            await db.SaveChangesAsync();
            if (key is "completo" or "faltantes")
                continue;

            var thirdDate = today.AddDays(-7);
            var check = ModuleCheck.Calculate(
                level,
                await approved.ListAsync(leader.Id),
                thirdDate
            );
            var third = await Submit(thirdDate, check);
            Review(third, key == "observado" ? "Faltan certificados de módulos en el PDF." : null);
            await db.SaveChangesAsync();
        }
    }
}
