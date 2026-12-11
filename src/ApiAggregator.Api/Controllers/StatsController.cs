using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Statistics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ApiAggregator.Api.Controllers;

// Exposes the request statistics collected for every external API.
[ApiController]
[Authorize]
[Route("api/stats")]
[Produces("application/json")]
public sealed class StatsController(IRequestStatisticsStore statisticsStore) : ControllerBase
{
    [HttpGet]
    [EndpointSummary("Request statistics per external API")]
    [EndpointDescription(
        "Counts real outgoing calls since startup (each retry is a separate call; cache hits are not calls). " +
        "Per API: total requests, failed requests, average response time, and fast/average/slow buckets " +
        "using the thresholds returned in the response.")]
    [ProducesResponseType<StatisticsSnapshot>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public ActionResult<StatisticsSnapshot> Get() => Ok(statisticsStore.GetSnapshot());
}
