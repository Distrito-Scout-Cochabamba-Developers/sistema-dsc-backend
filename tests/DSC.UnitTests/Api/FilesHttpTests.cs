using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using DSC.Api;
using DSC.Api.Controllers;
using DSC.Api.Conventions;
using DSC.Api.Middlewares;
using DSC.Application;
using DSC.Application.Files;
using DSC.Domain.Entities;
using DSC.Infrastructure;
using DSC.Infrastructure.Persistence;
using DSC.UnitTests.Application;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

namespace DSC.UnitTests.Api;

/// <summary>
/// Subida multipart y descarga autorizada de archivos sobre HTTP. Seams: el endpoint, <c>IFileStorage</c>
/// sobre un directorio temporal propio de cada caso y la regla de acceso del propósito de prueba
/// (quien subió el archivo o <c>DISTRICT_DIRECTOR</c>). Usa PostgreSQL real con migraciones.
/// </summary>
[Collection("Training requirements PostgreSQL 6")]
public sealed class FilesHttpTests(RequirementsPostgres postgres) : IAsyncLifetime
{
    private const string Purpose = "TEST_ACTAS";
    private const string Director = "DISTRICT_DIRECTOR";
    private const string Upload = "/api/v1/files";
    private static readonly byte[] PdfBytes = "%PDF-1.7\ncontenido de prueba"u8.ToArray();
    private static readonly SymmetricSecurityKey Key = new(
        Encoding.UTF8.GetBytes("test-only-key-not-a-production-secret-1234567890")
    );

    private readonly string root = Path.Combine(
        Path.GetTempPath(),
        "dsc-files-http-" + Guid.NewGuid().ToString("N")
    );
    private RequirementsPostgres.DatabaseLease dbLease = null!;
    private ScoutDbContext db = null!;
    private WebApplication app = null!;
    private HttpClient client = null!;
    private Account uploader = null!;
    private Account other = null!;

    private sealed record Account(long UserId, long PersonId);

    public async Task InitializeAsync()
    {
        dbLease = await postgres.CreateDatabase(seed: false);
        db = dbLease.Context;
        uploader = await CreateUserAsync("subida-196-a", "99000196");
        other = await CreateUserAsync("subida-196-b", "99000197");

        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = "Testing" }
        );
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Configuration["FileStorage:RootPath"] = root;
        builder
            .Services.AddControllers(options =>
                options.Conventions.Add(new GlobalRoutePrefixConvention(new RouteAttribute("api")))
            )
            .AddApplicationPart(typeof(FilesController).Assembly);
        builder.Services.AddApplication();
        builder.Services.AddInfrastructure(db.Database.GetConnectionString()!);
        builder.Services.AddApi();
        builder.Services.AddFilePurpose(
            new FilePurpose(
                Purpose,
                [FileTypes.Pdf],
                new UploaderOrPrivilegedRolesAccessRule([Director])
            )
        );
        builder
            .Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new()
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = Key,
                    ValidIssuer = "test",
                    ValidAudience = "test",
                    RoleClaimType = "roles",
                    ClockSkew = TimeSpan.Zero,
                };
            });
        builder.Services.AddAuthorization();
        app = builder.Build();
        app.UseMiddleware<GlobalExceptionHandlingMiddleware>();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        var address = app
            .Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!
            .Addresses.Single();
        client = new HttpClient { BaseAddress = new Uri(address) };
    }

    public async Task DisposeAsync()
    {
        client?.Dispose();
        if (app is not null)
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
        if (db is not null)
            await dbLease.DisposeAsync();
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }

    private async Task<Account> CreateUserAsync(string username, string idCard)
    {
        await db.Database.OpenConnectionAsync();
        await ((NpgsqlConnection)db.Database.GetDbConnection()).ReloadTypesAsync();
        var user = new User
        {
            Username = username,
            Email = $"{username}@example.test",
            UserStatus = await db.UserStatuses.FirstAsync(),
            Person = new Person
            {
                IdCard = idCard,
                FirstName = "Persona",
                FirstLastName = "Ficticia",
                PersonStatus = await db.PersonStatuses.SingleAsync(x => x.Code == "ACTIVE"),
            },
        };
        db.Add(user);
        await db.SaveChangesAsync();
        return new Account(user.Id, user.PersonId);
    }

    private void Authenticate(Account account, params string[] roles) =>
        Authenticate(account.UserId, account.PersonId, roles);

    private void Authenticate(long userId, long? personId, params string[] roles)
    {
        var claims = roles
            .Select(role => new Claim("roles", role))
            .Append(new Claim("sub", userId.ToString()));
        if (personId is not null)
            claims = claims.Append(new Claim("personId", personId.Value.ToString()));
        var token = new JwtSecurityToken(
            "test",
            "test",
            claims,
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(Key, SecurityAlgorithms.HmacSha256)
        );
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            new JwtSecurityTokenHandler().WriteToken(token)
        );
    }

    private static MultipartFormDataContent Form(
        byte[] content,
        string fileName = "acta.pdf",
        string contentType = "application/pdf",
        string? purpose = Purpose
    )
    {
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        var form = new MultipartFormDataContent();
        if (purpose is not null)
            form.Add(new StringContent(purpose), "purpose");
        form.Add(file, "file", fileName);
        return form;
    }

    private async Task<long> UploadAsync(byte[]? content = null, string fileName = "acta.pdf")
    {
        using var response = await client.PostAsync(Upload, Form(content ?? PdfBytes, fileName));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadIdAsync(response);
    }

    private static async Task<long> ReadIdAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("id").GetInt64();
    }

    [Fact]
    public async Task Upload_ReturnsTheFileAssetIdAndRecordsPurposeAndUploader()
    {
        Authenticate(uploader, "SCOUT_LEADER");

        using var response = await client.PostAsync(Upload, Form(PdfBytes));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var id = await ReadIdAsync(response);
        Assert.Equal($"/api/v1/files/{id}", response.Headers.Location!.OriginalString);
        await using var fresh = postgres.Open(db.Database.GetConnectionString()!);
        var asset = await fresh.Files.SingleAsync(f => f.Id == id);
        Assert.Equal(Purpose, asset.Purpose);
        Assert.Equal(uploader.UserId, asset.UploadedByUserId);
        Assert.Equal("acta.pdf", asset.OriginalName);
        Assert.Equal(PdfBytes.Length, asset.FileSizeBytes);
    }

    [Fact]
    public async Task Upload_WithoutToken_Returns401()
    {
        using var response = await client.PostAsync(Upload, Form(PdfBytes));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("acta.exe", "application/pdf", "%PDF-1.7")] // extensión no permitida
    [InlineData("acta.pdf", "text/plain", "%PDF-1.7")] // Content-Type no permitido
    [InlineData("acta.pdf", "application/pdf", "MZ\u0090 no es un PDF")] // firma binaria incoherente
    public async Task Upload_OfInvalidType_Returns400ProblemDetailsAndStoresNothing(
        string fileName,
        string contentType,
        string content
    )
    {
        Authenticate(uploader);

        using var response = await client.PostAsync(
            Upload,
            Form(Encoding.Latin1.GetBytes(content), fileName, contentType)
        );

        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        await using var fresh = postgres.Open(db.Database.GetConnectionString()!);
        Assert.Empty(await fresh.Files.ToListAsync());
    }

    [Theory]
    [InlineData("NO_EXISTE")]
    [InlineData("")]
    public async Task Upload_OfUnknownPurpose_Returns400ProblemDetails(string purpose)
    {
        Authenticate(uploader);

        using var response = await client.PostAsync(Upload, Form(PdfBytes, purpose: purpose));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Upload_AboveTheLimit_Returns413ProblemDetailsFromOurOwnValidation()
    {
        // 50 MB + 1 byte: más que el límite por defecto de Kestrel (30 MB), así que solo llega a
        // nuestra validación si los límites de la petición se elevaron para este endpoint.
        var content = new byte[50 * 1024 * 1024 + 1];
        PdfBytes.CopyTo(content, 0);
        Authenticate(uploader);

        using var response = await client.PostAsync(Upload, Form(content));

        var problem = await AssertProblemAsync(response, HttpStatusCode.RequestEntityTooLarge);
        Assert.Contains("50 MB", problem.GetProperty("detail").GetString());
        await using var fresh = postgres.Open(db.Database.GetConnectionString()!);
        Assert.Empty(await fresh.Files.ToListAsync());
    }

    [Fact]
    public async Task Download_ByTheUploader_ReturnsTheBytesWithContentDisposition()
    {
        Authenticate(uploader);
        var id = await UploadAsync();

        using var response = await client.GetAsync($"{Upload}/{id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("acta.pdf", response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.Equal(PdfBytes, await response.Content.ReadAsByteArrayAsync());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Fact]
    public async Task Download_IdentifiesTheOwnerByPersonNotByUserAccount()
    {
        Authenticate(uploader);
        var id = await UploadAsync();

        Authenticate(uploader.UserId, personId: null);
        using var withoutPerson = await client.GetAsync($"{Upload}/{id}");
        Authenticate(other.UserId, uploader.PersonId);
        using var samePerson = await client.GetAsync($"{Upload}/{id}");

        Assert.Equal(HttpStatusCode.Forbidden, withoutPerson.StatusCode);
        Assert.Equal(HttpStatusCode.OK, samePerson.StatusCode);
    }

    [Fact]
    public async Task Download_KeepsTheOriginalNameEncodedCorrectlyAndNeverALocalPath()
    {
        Authenticate(uploader);
        var id = await UploadAsync(fileName: @"..\..\Acta de reunión ñandú.pdf");

        using var response = await client.GetAsync($"{Upload}/{id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            "Acta de reunión ñandú.pdf",
            response.Content.Headers.ContentDisposition?.FileNameStar
        );
        Assert.DoesNotContain(
            "..",
            string.Join(';', response.Content.Headers.GetValues("Content-Disposition"))
        );
    }

    [Fact]
    public async Task Download_ByAPrivilegedRole_IsAllowedByThePurposeRule()
    {
        Authenticate(uploader);
        var id = await UploadAsync();

        Authenticate(other, Director);
        using var response = await client.GetAsync($"{Upload}/{id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(PdfBytes, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Download_ByAnotherUserWithoutPermission_Returns403WithTheStableType()
    {
        Authenticate(uploader);
        var id = await UploadAsync();

        Authenticate(other, "SCOUT_LEADER");
        using var response = await client.GetAsync($"{Upload}/{id}");

        var problem = await AssertProblemAsync(response, HttpStatusCode.Forbidden);
        Assert.Equal("urn:dsc:authorization:forbidden", problem.GetProperty("type").GetString());
        Assert.DoesNotContain("acta", problem.GetProperty("detail").GetString());
    }

    [Theory]
    [InlineData("PROPOSITO_RETIRADO")]
    [InlineData("")]
    public async Task Download_OfAFileWhosePurposeIsNotRegistered_Returns403InsteadOf500(
        string storedPurpose
    )
    {
        Authenticate(uploader, Director);
        var id = await UploadAsync();
        await using (var fresh = postgres.Open(db.Database.GetConnectionString()!))
            await fresh
                .Files.Where(f => f.Id == id)
                .ExecuteUpdateAsync(s => s.SetProperty(f => f.Purpose, storedPurpose));

        using var response = await client.GetAsync($"{Upload}/{id}");

        var problem = await AssertProblemAsync(response, HttpStatusCode.Forbidden);
        Assert.Equal("urn:dsc:authorization:forbidden", problem.GetProperty("type").GetString());
        Assert.DoesNotContain("acta", problem.GetProperty("detail").GetString());
        Assert.DoesNotContain("PROPOSITO_RETIRADO", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Download_WithoutToken_Returns401()
    {
        Authenticate(uploader);
        var id = await UploadAsync();

        client.DefaultRequestHeaders.Authorization = null;
        using var response = await client.GetAsync($"{Upload}/{id}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Download_OfAMissingFile_Returns404()
    {
        Authenticate(uploader, Director);

        using var response = await client.GetAsync($"{Upload}/987654");

        await AssertProblemAsync(response, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Download_WhenThePhysicalFileIsGone_Returns404()
    {
        Authenticate(uploader);
        var id = await UploadAsync();
        foreach (var path in Directory.GetFiles(root))
            File.Delete(path);

        using var response = await client.GetAsync($"{Upload}/{id}");

        await AssertProblemAsync(response, HttpStatusCode.NotFound);
    }

    private static async Task<JsonElement> AssertProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode status
    )
    {
        Assert.Equal(status, response.StatusCode);
        var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal((int)status, json.GetProperty("status").GetInt32());
        return json;
    }
}
