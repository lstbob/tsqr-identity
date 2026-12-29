using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TSQR.Identity.Api.RateLimiting;
using TSQR.Identity.Application.Commands.Registration;

namespace TSQR.Identity.Api.Controllers;

[ApiController]
[Route("api/users")]
[AllowAnonymous]
public sealed class RegistrationController(IInteractor<RegisterUserCommand, Result> registerUser) : ControllerBase
{
    [HttpPost("register")]
    [EnableRateLimiting(RegisterRateLimit.PolicyName)]
    public async Task<ActionResult> Register(RegisterUserRequest request, CancellationToken ct)
    {
        var result = await registerUser.ExecuteAsync(new RegisterUserCommand(request.Email, request.FullName), ct);
        if (result.IsSuccess)
            return Accepted();

        return BadRequest(new ErrorResponse(result.Error.Code, result.Error.Message));
    }
}
