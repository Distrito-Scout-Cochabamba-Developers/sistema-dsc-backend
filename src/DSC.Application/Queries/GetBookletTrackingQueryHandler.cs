using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Application.ReviewCommission;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.Services;

namespace DSC.Application.Queries;

public class GetBookletTrackingQueryHandler(
    IBookletTrackingQuery trackingQuery,
    ICurrentUser currentUser,
    KeyDateRules keyDateRules,
    ReviewCommissionOptions reviewOptions,
    TimeProvider clock
)
{
    public async Task<BookletTrackingDto> HandleAsync(
        BookletTrackingQueryRequest request,
        CancellationToken cancellationToken = default
    )
    {
        if (!BookletSupervisionRoles.All.Any(currentUser.IsInRole))
            throw new ResourceAccessDeniedException();

        var filter = ParseFilter(request);
        var today = clock.GetBoliviaToday();
        var snapshot = await trackingQuery.QueryAsync(
            filter,
            today,
            reviewOptions.ReviewDays,
            cancellationToken
        );

        var items = snapshot
            .Rows.Select(row =>
                MapItem(row, today, reviewOptions.ReviewDays, keyDateRules.DueSoonDays)
            )
            .ToArray();

        return new BookletTrackingDto(items, snapshot.Options);
    }

    private static TrackingItemDto MapItem(
        BookletTrackingRow row,
        DateOnly today,
        int reviewDays,
        int dueSoonDays
    )
    {
        var secondFirstOn = row.SecondSubmissionFirstSubmittedAt?.ToBoliviaDate();
        var thirdFirstOn = row.ThirdSubmissionFirstSubmittedAt?.ToBoliviaDate();

        var currentSubmission = row.CurrentSubmission is { } sub
            ? new TrackingCurrentSubmissionDto(
                sub.Id,
                sub.Number,
                sub.Version,
                sub.Status.ToCode(),
                sub.SubmittedAt,
                Math.Max(0, today.DayNumber - sub.SubmittedOn.DayNumber)
            )
            : null;

        BookletKeyDatesDto? keyDates =
            row.PracticeStartDate is { } start
            && row.CycleEndDate is { } cycleEnd
            && row.SecondSubmissionDueDate is { } secondDue
            && row.ThirdSubmissionDueDate is { } thirdDue
                ? BookletKeyDatesDto.From(
                    new KeyDates(start, cycleEnd, secondDue, thirdDue),
                    secondFirstOn,
                    thirdFirstOn,
                    today,
                    dueSoonDays
                )
                : null;

        var alerts = TrackingAlertEvaluator
            .Evaluate(
                new TrackingAlertInput(
                    row.Status,
                    row.CurrentSubmission,
                    row.HasFirstSubmission,
                    HasCurrentReviewer: row.Reviewer is not null,
                    HasAcceptedAdvisor: row.Advisor is not null,
                    row.SecondSubmissionDueDate,
                    secondFirstOn,
                    row.ThirdSubmissionDueDate,
                    thirdFirstOn
                ),
                today,
                reviewDays,
                dueSoonDays
            )
            .Select(alert => alert.ToCode())
            .ToArray();

        return new TrackingItemDto(
            row.Id,
            row.Leader,
            row.LevelCode,
            row.LevelName,
            row.Branch,
            row.ScoutGroup,
            row.Advisor,
            row.Reviewer,
            row.Status.ToCode(),
            row.StartedAt,
            currentSubmission,
            keyDates,
            alerts
        );
    }

    private static BookletTrackingFilter ParseFilter(BookletTrackingQueryRequest request)
    {
        BookletStatus? status = null;
        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            var code = request.Status.Trim();
            status = code switch
            {
                BookletStatusCodes.AwaitingAdvisor => BookletStatus.AwaitingAdvisor,
                BookletStatusCodes.InProgress => BookletStatus.InProgress,
                BookletStatusCodes.ThirdSubmissionApproved => BookletStatus.ThirdSubmissionApproved,
                BookletStatusCodes.LevelConfirmed => BookletStatus.LevelConfirmed,
                BookletStatusCodes.NotApproved => BookletStatus.NotApproved,
                _ => throw new RequestValidationException(
                    "El estado del cuadernillo no es válido."
                ),
            };
        }

        string? levelCode = null;
        if (!string.IsNullOrWhiteSpace(request.LevelCode))
        {
            var code = request.LevelCode.Trim();
            if (
                code
                is not (
                    BookletStartPolicy.WoodBadgeI_IILevelCode
                    or BookletStartPolicy.WoodBadgeIIILevelCode
                )
            )
                throw new RequestValidationException("El nivel de formación no es válido.");
            levelCode = code;
        }

        string? branchCode = null;
        if (!string.IsNullOrWhiteSpace(request.BranchCode))
        {
            var code = request.BranchCode.Trim();
            if (
                code
                is not (
                    BranchCodes.Cubs
                    or BranchCodes.Scouts
                    or BranchCodes.Venturers
                    or BranchCodes.Rovers
                )
            )
                throw new RequestValidationException("La rama no es válida.");
            branchCode = code;
        }

        if (request.ScoutGroupId is <= 0)
            throw new RequestValidationException(
                "El identificador del grupo scout debe ser positivo."
            );
        if (request.AdvisorPersonId is <= 0)
            throw new RequestValidationException("El identificador del asesor debe ser positivo.");
        if (request.ReviewerPersonId is <= 0)
            throw new RequestValidationException("El identificador del revisor debe ser positivo.");

        TrackingAlert? alert = null;
        if (!string.IsNullOrWhiteSpace(request.Alert))
        {
            if (!TrackingAlertCodes.TryParse(request.Alert.Trim(), out var parsed))
                throw new RequestValidationException("La alerta no es válida.");
            alert = parsed;
        }

        return new BookletTrackingFilter(
            status,
            levelCode,
            branchCode,
            request.ScoutGroupId,
            request.AdvisorPersonId,
            request.ReviewerPersonId,
            alert
        );
    }
}
