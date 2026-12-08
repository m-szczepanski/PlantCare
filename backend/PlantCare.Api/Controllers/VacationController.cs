using Microsoft.AspNetCore.Mvc;
using PlantCare.Api.Dtos;
using PlantCare.Api.Services;

namespace PlantCare.Api.Controllers;

[ApiController]
[Route("api/vacation")]
[Produces("application/json")]
public class VacationController(IVacationService vacations, IAppLocalizer localizer) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<VacationResponseDto>> Get(CancellationToken cancellationToken)
        => Ok(await vacations.GetAsync(cancellationToken));

    [HttpPut]
    public async Task<ActionResult<VacationResponseDto>> Update(
        UpdateVacationDto dto,
        CancellationToken cancellationToken)
    {
        var result = await vacations.UpdateAsync(dto, cancellationToken);
        return result.Status switch
        {
            VacationWriteStatus.MissingDates => BadRequest(new ProblemDetails
            {
                Title = localizer.T("error.vacation.missingDates.title"),
                Detail = localizer.T("error.vacation.missingDates.detail"),
            }),
            VacationWriteStatus.ReturnBeforeDeparture => BadRequest(new ProblemDetails
            {
                Title = localizer.T("error.vacation.datesOrder.title"),
                Detail = localizer.T("error.vacation.datesOrder.detail"),
            }),
            _ => Ok(result.Vacation),
        };
    }
}
