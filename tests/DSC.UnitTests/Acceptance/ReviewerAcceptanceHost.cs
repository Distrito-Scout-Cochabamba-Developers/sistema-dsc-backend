using System.Net;
using System.Net.Http.Json;
using DSC.Api.BackgroundJobs;
using DSC.UnitTests.Api;
using DSC.UnitTests.Application;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DSC.UnitTests.Acceptance;

public abstract class ReviewerAcceptanceHost(RequirementsPostgres postgres)
    : ReviewAssignmentHttpHost(postgres)
{
    protected const string OutOfSequence = "urn:dsc:submission:out-of-sequence";

    protected override void Configure(WebApplicationBuilder builder)
    {
        base.Configure(builder);
        builder.Services.AddSingleton(sp =>
            ActivatorUtilities.CreateInstance<DailyAlertRunner>(sp, builder.Services)
        );
    }

    /// <summary>Corre el proceso diario a las 06:00 de Bolivia.</summary>
    protected Task RunDailyAlertsAsync(DateOnly day)
    {
        now = new(day.ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero);
        return app.Services.GetRequiredService<DailyAlertRunner>().RunAsync(CancellationToken.None);
    }

    /// <summary>Eva pasa a ser Responsable de Formación Distrital con un rol vigente, no solo en su token.</summary>
    protected Task AppointManagerAsync() =>
        db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO role (code, name) VALUES ({TrainingManager}, {TrainingManager}) ON CONFLICT DO NOTHING;
            INSERT INTO user_role (user_id, role_id, valid_from)
                SELECT {GrantingUser}, id, DATE '2026-01-01' FROM role WHERE code = {TrainingManager};
            """
        );

    /// <summary>Cuadernillo de Ana con el primer envío hecho y Hugo, invitado por la API, como revisor que aceptó.</summary>
    protected async Task<(BookletItem Booklet, SubmissionItem First)> FirstUnderReviewAsync()
    {
        await EnrollAsync(Hugo);
        var booklet = await AdvisedBookletAsync();
        var first = await SubmittedAsync(booklet.Id);
        await AnswerAsync(Hugo, "accept");
        return (booklet, first);
    }

    protected async Task<SubmissionItem[]> SubmissionsAsync(
        long bookletId,
        long personId,
        string role = "SCOUT_LEADER"
    )
    {
        Authenticate(personId, role);
        return await GetAsync<SubmissionItem[]>($"{Booklets}/{bookletId}/submissions");
    }

    protected async Task<long> EnrollAsync(
        long personId,
        string branch = "CUBS",
        bool sameGroup = false
    )
    {
        if (personId != beto && personId != Carla)
        {
            await GrantAsync(personId, "IM III");
            await GrantAsync(personId, "ASESOR_PERSONAL_FORMACION");
        }
        Authenticate(personId);
        await CreateAsync(Write(branch, scoutGroupId: sameGroup ? groupId : OtherGroup));
        const string invitations = "/api/v1/review-commission/invitations";
        Authenticate(Eva, TrainingManager, GrantingUser);
        using var invite = await client.PostAsJsonAsync(invitations, new { personId });
        var invitation = await ReadAsync<MembershipItem>(invite, HttpStatusCode.Created);
        var userId = personId == beto ? 1 : personId;
        if (personId != beto)
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO "user" (id, person_id, username, email, password, user_status_id)
                    SELECT {userId}, {personId}, {$"miembro{userId}"}, {$"miembro{userId}@example.test"}, 'hash', id
                    FROM user_status WHERE code = 'ACTIVE';
                """
            );
        Authenticate(personId, userId: userId);
        using var accept = await client.PostAsync($"{invitations}/{invitation.Id}/accept", null);
        var member = await ReadAsync<MembershipItem>(accept, HttpStatusCode.OK);
        Assert.Equal("ACCEPTED", member.Status);
        return member.Id;
    }

    protected async Task<SubmissionItem> SubmitForLeaderAsync(long leader, string branch)
    {
        var card = $"930{leader}";
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO person (id, id_card, first_name, first_last_name, person_status_id)
                SELECT {leader}, {card}, 'Dirigente', 'Ficticia', id FROM person_status WHERE code = 'ACTIVE';
            INSERT INTO scout_leader (person_id, is_speaker_eligible) VALUES ({leader}, false);
            """
        );
        Authenticate(leader);
        await CreateAsync(Write(branch));
        using var response = await client.PostAsJsonAsync(
            MyBooklets,
            new { advisorPersonId = beto }
        );
        var booklet = await ReadAsync<BookletItem>(response, HttpStatusCode.Created);
        await ActAsync(beto, booklet.Advisory!.Id, "accept");
        return await SubmittedAsync(booklet.Id, branch);
    }

    protected async Task AssertAssignedAsync(long reviewer, SubmissionItem submission)
    {
        Assert.Equal(reviewer, await ReviewerOfAsync(submission.BookletId));
        var assignment = Assert.Single(
            await AssignmentsAsync(reviewer),
            a => a.Booklet.Id == submission.BookletId
        );
        Assert.Equal("PENDING", assignment.Status);
        Assert.Equal(submission.Id, assignment.PendingSubmissionId);
        Assert.Contains(
            await NotificationsAsync(reviewer, "REVIEW_ASSIGNED"),
            n => n.Link == $"/formacion/revisiones?asignacion={assignment.Id}"
        );
    }
}
