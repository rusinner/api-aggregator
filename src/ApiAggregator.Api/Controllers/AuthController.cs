using ApiAggregator.Api.Authentication;
using ApiAggregator.Api.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ApiAggregator.Api.Controllers;

// Exchanges the demo credentials for a bearer token used by the protected endpoints.
[ApiController]
[Route("api/auth")]
[Produces("application/json")]
[AllowAnonymous]
public sealed class AuthController(TokenIssuer tokenIssuer) : ControllerBase
{
    [HttpPost("token")]
    [EndpointSummary("Get an access token")]
    [EndpointDescription(
        "Returns a JWT for the configured demo account (in Development: demo / demo-password). " +
        "Use it in Swagger's Authorize button or as 'Authorization: Bearer {token}'.")]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public ActionResult<TokenResponse> CreateToken([FromBody] TokenRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var issued = tokenIssuer.TryIssue(request.Username, request.Password);
        if (issued is null)
        {
            // One message for both a wrong username and a wrong password, so the response
            // does not reveal which accounts exist.
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid username or password.");
        }

        return Ok(new TokenResponse(issued.AccessToken, "Bearer", issued.ExpiresAt));
    }
}
