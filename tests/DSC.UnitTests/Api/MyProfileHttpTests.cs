using System.Net;
using DSC.Application.DTOs;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL")]
public class MyProfileHttpTests(RequirementsPostgres postgres) : ReviewAssignmentHttpHost(postgres)
{
    private const string Me = "/api/v1/auth/me";

    [Fact]
    public async Task RequiresASession()
    {
        client.DefaultRequestHeaders.Authorization = null;
        using var response = await client.GetAsync(Me);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ReturnsTheCurrentFullNameOfThePerson()
    {
        var user = await db.Users.Include(x => x.Person).OrderBy(x => x.Id).FirstAsync();
        Authenticate(user.PersonId, "SCOUT_LEADER", user.Id);
        var before = await GetAsync<UserProfileDto>(Me);
        Assert.NotEmpty(before.FullName);
        Assert.Equal(user.Person.FullName, before.FullName);

        user.Person.FirstLastName = "Apellido Corregido";
        await db.SaveChangesAsync();

        Assert.Equal(user.Person.FullName, (await GetAsync<UserProfileDto>(Me)).FullName);
    }
}
