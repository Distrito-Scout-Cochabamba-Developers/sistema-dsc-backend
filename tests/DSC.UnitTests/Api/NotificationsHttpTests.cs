using System.Net;
using System.Net.Http.Json;
using DSC.Application.Interfaces;
using DSC.Domain.Enums;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL 3")]
public class NotificationsHttpTests(RequirementsPostgres postgres) : BranchHistoryHttpHost(postgres)
{
    private const string Path = "/api/v1/me/notifications";

    private sealed record Item(
        long Id,
        string Type,
        string Text,
        string Link,
        DateTime CreatedAt,
        bool IsRead
    );

    private async Task PublishAsync(string eventKey, params long[] recipients)
    {
        await using var scope = app.Services.CreateAsyncScope();
        await scope
            .ServiceProvider.GetRequiredService<INotificationPublisher>()
            .PublishAsync(
                new(
                    NotificationTypes.AdvisoryRequested,
                    $"Texto {eventKey}",
                    "/formacion/asesorias",
                    eventKey
                ),
                recipients
            );
    }

    private async Task<Item[]> ListAsync(string query = "") =>
        (await client.GetFromJsonAsync<Item[]>(Path + query))!;

    private async Task<int> UnreadAsync()
    {
        var body = await client.GetFromJsonAsync<Dictionary<string, int>>(Path + "/unread-count");
        return Assert.Single(body!, x => x.Key == "unreadCount").Value;
    }

    private Task<HttpResponseMessage> ReadAsync(long id) =>
        client.PostAsync($"{Path}/{id}/read", null);

    [Fact]
    public async Task List_ReturnsOnlyMineNewestFirstWithTheUnreadCount()
    {
        await PublishAsync("primero", ana);
        await PublishAsync("ajeno", beto);
        await PublishAsync("segundo", ana);
        Authenticate(ana);

        var items = await ListAsync();

        Assert.Equal(["Texto segundo", "Texto primero"], items.Select(x => x.Text));
        Assert.All(
            items,
            x =>
            {
                Assert.Equal(NotificationTypes.AdvisoryRequested, x.Type);
                Assert.Equal("/formacion/asesorias", x.Link);
                Assert.Equal(new DateTime(2026, 6, 15, 2, 0, 0, DateTimeKind.Utc), x.CreatedAt);
                Assert.False(x.IsRead);
            }
        );
        Assert.Equal(2, await UnreadAsync());
    }

    [Fact]
    public async Task List_ReturnsTwentyByDefaultAndHonoursTheLimit()
    {
        foreach (var i in Enumerable.Range(1, 21))
            await PublishAsync($"evento-{i}", ana);
        Authenticate(ana);

        Assert.Equal(20, (await ListAsync()).Length);
        Assert.Equal("Texto evento-21", Assert.Single(await ListAsync("?limit=1")).Text);
        Assert.Equal(21, await UnreadAsync());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task List_RejectsALimitOutOfRange(int limit)
    {
        Authenticate(ana);
        using var response = await client.GetAsync($"{Path}?limit={limit}");
        await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "urn:dsc:notification:invalid-limit"
        );
    }

    [Fact]
    public async Task Read_MarksItOnceAndLowersTheCount()
    {
        await PublishAsync("uno", ana);
        await PublishAsync("dos", ana);
        Authenticate(ana);
        var id = (await ListAsync())[0].Id;

        using var first = await ReadAsync(id);
        using var second = await ReadAsync(id);

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, second.StatusCode);
        Assert.Equal(1, await UnreadAsync());
        Assert.Equal([true, false], (await ListAsync()).Select(x => x.IsRead));
    }

    [Fact]
    public async Task Read_OfAnotherPersonOrMissing_IsTheSame404AndChangesNothing()
    {
        await PublishAsync("de-beto", beto);
        var id = await db.Notifications.Select(x => x.Id).SingleAsync();
        Authenticate(ana);

        foreach (var target in new[] { id, id + 1000 })
        {
            using var response = await ReadAsync(target);
            await AssertProblemAsync(
                response,
                HttpStatusCode.NotFound,
                "urn:dsc:notification:not-found"
            );
        }

        Authenticate(beto);
        Assert.Equal(1, await UnreadAsync());
    }

    [Fact]
    public async Task Inbox_RequiresASessionWithAPerson()
    {
        foreach (var expected in new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden })
        {
            using var list = await client.GetAsync(Path);
            using var count = await client.GetAsync(Path + "/unread-count");
            using var read = await ReadAsync(1);
            Assert.All([list, count, read], x => Assert.Equal(expected, x.StatusCode));
            Authenticate(null);
        }
    }
}
