using ApiAggregator.Api.Contracts;
using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ApiAggregator.Api.Controllers;

// Thin HTTP adapter for the aggregation endpoint: binding and validation happen in the
// request model, all business logic stays in the Core service.
[ApiController]
[Authorize]
[Route("api/aggregate")]
[Produces("application/json")]
public sealed class AggregateController(IAggregationService aggregationService) : ControllerBase
{
    [HttpGet]
    [EndpointSummary("Aggregate data from all external sources")]
    [EndpointDescription(
        "Calls every source in parallel and returns the combined, filtered and sorted items, " +
        "plus a per-source status so partial failures are visible. " +
        "At least one of 'query' or 'city' is required.")]
    [ProducesResponseType<AggregationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<AggregationResponse>> GetAsync(
        [FromQuery] AggregateRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var response = await aggregationService.AggregateAsync(request.ToQuery(), cancellationToken);
        return Ok(response);
    }
}
