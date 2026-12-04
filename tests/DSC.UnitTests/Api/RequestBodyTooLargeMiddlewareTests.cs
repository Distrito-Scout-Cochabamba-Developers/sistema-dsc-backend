using System.Text.Json;
using DSC.Api.Middlewares;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace DSC.UnitTests.Api;

/// <summary>
/// Si el servidor (Kestrel) corta una petición por exceder el límite de cuerpo, la excepción llega al
/// middleware: debe salir 413 con Problem Details, no un 500 ni un cuerpo vacío. No se prueba con un
/// cliente HTTP real porque el servidor cierra la conexión antes de que el cliente termine de enviar.
/// </summary>
public class RequestBodyTooLargeMiddlewareTests
{
    [Fact]
    public async Task ServerBodyLimitExceeded_IsMappedTo413ProblemDetails()
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/v1/files";
        context.Response.Body = new MemoryStream();
        var middleware = new GlobalExceptionHandlingMiddleware(
            _ =>
                throw new BadHttpRequestException(
                    "Request body too large.",
                    StatusCodes.Status413PayloadTooLarge
                ),
            NullLogger<GlobalExceptionHandlingMiddleware>.Instance
        );

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status413PayloadTooLarge, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        using var body = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Equal(413, body.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("/api/v1/files", body.RootElement.GetProperty("instance").GetString());
    }
}
