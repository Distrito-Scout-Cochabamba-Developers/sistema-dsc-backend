using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DSC.Api.Controllers;
using DSC.Api.Conventions;
using DSC.Application;
using DSC.Domain.Entities;
using DSC.Infrastructure;
using DSC.UnitTests.Application;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL 3")]
public class HealthHttpTests(RequirementsPostgres postgres)
{
    private const string Unreachable =
        "Host=127.0.0.1;Port=1;Username=nadie;Database=ninguna;Timeout=1;Pooling=false";

    [Fact]
    public async Task ReportsTheDatabaseConnection()
    {
        await using var lease = await postgres.CreateDatabase(seed: false);

        var (status, body) = await GetAsync(
            lease.Context.Database.GetConnectionString()!,
            "/api/health"
        );

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("Healthy", body.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.String, body.GetProperty("timestamp").ValueKind);
        var database = body.GetProperty("database");
        Assert.True(database.GetProperty("canConnect").GetBoolean());
        Assert.Equal(
            "Npgsql.EntityFrameworkCore.PostgreSQL",
            database.GetProperty("provider").GetString()
        );
        Assert.Equal(JsonValueKind.Null, database.GetProperty("error").ValueKind);
    }

    [Fact]
    public async Task CountsTheCatalogs()
    {
        await using var lease = await postgres.CreateDatabase(seed: false);
        lease.Context.ScoutGroups.AddRange(
            new ScoutGroup { Name = "Tunari" },
            new ScoutGroup { Name = "Brownsea" }
        );
        await lease.Context.SaveChangesAsync();

        var (status, body) = await GetAsync(
            lease.Context.Database.GetConnectionString()!,
            "/api/health/db-check"
        );

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("Connected", body.GetProperty("status").GetString());
        Assert.Equal(
            "Npgsql.EntityFrameworkCore.PostgreSQL",
            body.GetProperty("provider").GetString()
        );
        var summary = body.GetProperty("catalogSummary");
        Assert.Equal(
            ["trainingLines", "branches", "roles", "scoutGroups", "persons"],
            summary.EnumerateObject().Select(property => property.Name)
        );
        Assert.Equal(2, summary.GetProperty("scoutGroups").GetInt32());
        Assert.Equal(4, summary.GetProperty("branches").GetInt32());
        Assert.Equal(0, summary.GetProperty("persons").GetInt32());
    }

    [Theory]
    [InlineData("/api/health", "Degraded")]
    [InlineData("/api/health/db-check", "Error")]
    public async Task Returns503WhenTheDatabaseIsUnreachable(string path, string expected)
    {
        var (status, body) = await GetAsync(Unreachable, path);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.Equal(expected, body.GetProperty("status").GetString());
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> GetAsync(
        string connectionString,
        string path
    )
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = "Testing" }
        );
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder
            .Services.AddControllers(options =>
                options.Conventions.Add(new GlobalRoutePrefixConvention(new RouteAttribute("api")))
            )
            .AddApplicationPart(typeof(HealthController).Assembly);
        builder.Services.AddApplication();
        builder.Services.AddInfrastructure(connectionString);
        builder.Services.AddAuthorization();
        await using var app = builder.Build();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();

        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var response = await client.GetAsync(path);
        return (response.StatusCode, await response.Content.ReadFromJsonAsync<JsonElement>());
    }
}
