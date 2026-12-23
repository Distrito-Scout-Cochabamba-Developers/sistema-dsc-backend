using System.Net;
using System.Net.Http.Json;
using DSC.UnitTests.Api;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Acceptance;

public abstract class ReviewerAcceptanceHost(RequirementsPostgres postgres)
    : ReviewAssignmentHttpHost(postgres)
{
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
