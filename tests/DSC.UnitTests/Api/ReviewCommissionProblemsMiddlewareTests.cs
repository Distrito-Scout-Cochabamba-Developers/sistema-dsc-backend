using System.Text.Json;
using DSC.Api.Middlewares;
using DSC.Domain.Exceptions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace DSC.UnitTests.Api;

public class ReviewCommissionProblemsMiddlewareTests
{
    public static TheoryData<Exception, int, string> Cases =>
        new()
        {
            {
                new ReviewCommissionInviteeNotEligibleException(),
                StatusCodes.Status400BadRequest,
                "urn:dsc:review-commission:invitee-not-eligible"
            },
            {
                new AlreadyInReviewCommissionException(),
                StatusCodes.Status409Conflict,
                "urn:dsc:review-commission:already-in-commission"
            },
            {
                new ReviewCommissionInvitationAlreadyAnsweredException(),
                StatusCodes.Status409Conflict,
                "urn:dsc:review-commission:invitation-already-answered"
            },
            {
                new ReviewCommissionInvitationExpiredException(),
                StatusCodes.Status409Conflict,
                "urn:dsc:review-commission:invitation-expired"
            },
            {
                new NotAReviewCommissionMemberException(),
                StatusCodes.Status409Conflict,
                "urn:dsc:review-commission:not-a-member"
            },
            {
                new ReviewCommissionInvitationNotFoundException(),
                StatusCodes.Status404NotFound,
                "urn:dsc:review-commission:invitation-not-found"
            },
        };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task ReviewCommissionExceptionsHaveAStableProblemType(
        Exception exception,
        int status,
        string type
    )
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/v1/review-commission/invitations";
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
