using DSC.Api.Middlewares;
using DSC.Domain.Exceptions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace DSC.UnitTests.Api;

/// <summary>Un rechazo esperado (4xx) no se registra como error; un 500, sí y con su traza.</summary>
public class ExceptionLoggingMiddlewareTests
{
    public static TheoryData<Exception, int> Expected =>
        new()
        {
            { new KeyNotFoundException("No existe."), 404 },
            { new BookletNotFoundException(), 404 },
            { new BranchMismatchException(), 409 },
        };

    [Theory]
    [MemberData(nameof(Expected))]
    public async Task ExpectedRejections_AreLoggedAsWarningsWithoutTheException(
        Exception exception,
        int status
    )
    {
        var (response, logged) = await HandleAsync(exception);

        Assert.Equal(status, response);
        Assert.Equal((LogLevel.Warning, null), logged);
    }

    [Fact]
    public async Task UnexpectedFailures_AreLoggedAsErrorsWithTheException()
    {
        var exception = new NullReferenceException();

        var (response, logged) = await HandleAsync(exception);

        Assert.Equal(500, response);
        Assert.Equal((LogLevel.Error, exception), logged);
    }

    private static async Task<(int Status, (LogLevel, Exception?) Logged)> HandleAsync(
        Exception exception
    )
    {
        var logs = new Logs();
        var context = new DefaultHttpContext();
        await new GlobalExceptionHandlingMiddleware(_ => throw exception, logs).InvokeAsync(
            context
        );
        return (context.Response.StatusCode, Assert.Single(logs.Entries));
    }

    private sealed class Logs : ILogger<GlobalExceptionHandlingMiddleware>
    {
        public List<(LogLevel, Exception?)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => Entries.Add((logLevel, exception));
    }
}
