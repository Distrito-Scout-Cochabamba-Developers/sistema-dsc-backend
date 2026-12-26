using System.Text.Json;
using DSC.Api.Middlewares;
using DSC.Domain.Exceptions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace DSC.UnitTests.Api;

public class AttendanceProblemsMiddlewareTests
{
    public static TheoryData<Exception, int, string> Cases =>
        new()
        {
            {
                new InvalidAttendanceEntriesException("Faltan inscritos."),
                StatusCodes.Status400BadRequest,
                "urn:dsc:attendance:invalid-entries"
            },
            {
                new NoAttendanceChangesException(),
                StatusCodes.Status400BadRequest,
                "urn:dsc:attendance:no-changes"
            },
            {
                new AttendanceSessionCancelledException(),
                StatusCodes.Status409Conflict,
                "urn:dsc:attendance:session-cancelled"
            },
            {
                new AttendanceSessionNotStartedException(),
                StatusCodes.Status409Conflict,
                "urn:dsc:attendance:session-not-started"
            },
            {
                new AttendanceRecordingClosedException(),
                StatusCodes.Status409Conflict,
                "urn:dsc:attendance:recording-closed"
            },
            {
                new AttendanceAlreadyRecordedException(),
                StatusCodes.Status409Conflict,
                "urn:dsc:attendance:already-recorded"
            },
            {
                new AttendanceNotRecordedException(),
                StatusCodes.Status409Conflict,
                "urn:dsc:attendance:not-recorded"
            },
        };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task AttendanceRuleViolationsHaveAStableProblemType(
        Exception exception,
        int status,
        string type
    )
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/v1/sessions/1/attendance-list";
        context.Response.Body = new MemoryStream();
        var middleware = new GlobalExceptionHandlingMiddleware(
            _ => throw exception,
            NullLogger<GlobalExceptionHandlingMiddleware>.Instance
        );

        await middleware.InvokeAsync(context);

        Assert.Equal(status, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        using var body = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Equal(type, body.RootElement.GetProperty("type").GetString());
        Assert.Equal(exception.Message, body.RootElement.GetProperty("detail").GetString());
    }
}
