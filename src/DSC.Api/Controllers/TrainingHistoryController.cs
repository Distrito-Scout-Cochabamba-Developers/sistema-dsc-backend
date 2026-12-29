using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Repositories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

/// <summary>Historial personal de las participaciones como Rover sin cuenta.</summary>
[ApiController]
[Authorize]
public class TrainingHistoryController(ICurrentUser user, IScoutLeaderRepository people)
    : ControllerBase
{
    [HttpGet("v1/me/training-history")]
    public async Task<ActionResult<TrainingHistoryDto>> GetMine(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        if (user.PersonId is not long personId || user.Id is null)
            return Unauthorized();
        var person = await people.GetByIdAsync(personId, cancellationToken);
        if (person?.ScoutLeader is null)
            return NotFound();
        var entries = await people.ListRoverParticipationsAsync(personId, cancellationToken);
        return Ok(
            new TrainingHistoryDto(
                entries
                    .Select(e => new RoverProgrammingDto(
                        e.TrainingModuleSessionId,
                        e.Session.TrainingModule.Name,
                        e.Session.Schedules.Select(s => (DateOnly?)s.SessionDate).Min(),
                        e.AttendanceRegisteredAt is null && !e.Attended ? null : e.Attended
                    ))
                    .ToArray()
            )
        );
    }
}
