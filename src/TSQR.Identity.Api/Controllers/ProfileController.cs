using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TSQR.Identity.Application.Abstractions;
using TSQR.Identity.Application.Commands.Profile;
using TSQR.Identity.Application.Queries.Profile;

namespace TSQR.Identity.Api.Controllers;

[ApiController]
[Route("api/profile")]
[Authorize]
public sealed class ProfileController : ControllerBase
{
    private readonly IInteractor<GetProfileQuery, Result<ProfileResult>> _getProfile;
    private readonly IInteractor<UpdateProfileCommand, Result> _updateProfile;
    private readonly IInteractor<RequestEmailChangeCommand, Result> _requestEmailChange;
    private readonly IInteractor<ChangeEmailCommand, Result> _changeEmail;

    public ProfileController(
        IInteractor<GetProfileQuery, Result<ProfileResult>> getProfile,
        IInteractor<UpdateProfileCommand, Result> updateProfile,
        IInteractor<RequestEmailChangeCommand, Result> requestEmailChange,
        IInteractor<ChangeEmailCommand, Result> changeEmail)
    {
        _getProfile = getProfile;
        _updateProfile = updateProfile;
        _requestEmailChange = requestEmailChange;
        _changeEmail = changeEmail;
    }

    [HttpGet]
    public async Task<ActionResult> Get(CancellationToken ct)
    {
        var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (userId is null) return Unauthorized();

        var result = await _getProfile.ExecuteAsync(new GetProfileQuery(userId), ct);
        if (!result.IsSuccess)
            return ToErrorResult(result.Error);

        return Ok(result.Value);
    }

    [HttpPut]
    public async Task<ActionResult> Update(UpdateProfileRequest request, CancellationToken ct)
    {
        var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (userId is null) return Unauthorized();

        var result = await _updateProfile.ExecuteAsync(
            new UpdateProfileCommand(userId, request.FirstName, request.LastName, request.Bio), ct);
        if (!result.IsSuccess)
            return ToErrorResult(result.Error);

        return Ok();
    }

    [HttpPost("email")]
    public async Task<ActionResult> RequestEmailChange(EmailChangeRequest request, CancellationToken ct)
    {
        var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (userId is null) return Unauthorized();

        var result = await _requestEmailChange.ExecuteAsync(
            new RequestEmailChangeCommand(userId, request.NewEmail), ct);
        if (!result.IsSuccess)
            return ToErrorResult(result.Error);

        return Ok();
    }

    [HttpPost("email/confirm")]
    public async Task<ActionResult> ConfirmEmailChange(ConfirmEmailChangeRequest request, CancellationToken ct)
    {
        var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (userId is null) return Unauthorized();

        var accessToken = GetAccessToken();
        if (accessToken is null) return Unauthorized();

        var result = await _changeEmail.ExecuteAsync(
            new ChangeEmailCommand(userId, request.NewEmail, request.Token, accessToken), ct);
        if (!result.IsSuccess)
            return ToErrorResult(result.Error);

        return Ok();
    }

    [HttpPost("avatar")]
    [RequestSizeLimit(5_242_880)] // 5 MB
    public async Task<ActionResult> UploadAvatar(
        IFormFile file,
        [FromServices] IProfileRepository profiles,
        [FromServices] IUnitOfWork uow,
        [FromServices] ICurrentUser currentUser,
        CancellationToken ct)
    {
        var claim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(claim, out var userGuid)) return Unauthorized();
        var userId = userGuid.ToString("D");

        if (file is null || file.Length == 0)
            return BadRequest(new ErrorResponse("file", "No file provided."));

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        var declared = AvatarImage.FromExtension(ext);
        if (declared is null)
            return BadRequest(new ErrorResponse("file", "Invalid file type. Accepted: jpg, png, gif, webp."));

        var header = new byte[AvatarImage.HeaderLength];
        int read;
        await using (var input = file.OpenReadStream())
        {
            read = await input.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, ct);
        }

        var detected = AvatarImage.Detect(header.AsSpan(0, read));
        if (detected is null || detected != declared)
            return BadRequest(new ErrorResponse("file", "File content is not a valid image of the declared type."));

        var avatarsDir = Path.Combine(Directory.GetCurrentDirectory(), "avatars");
        Directory.CreateDirectory(avatarsDir);

        var fileName = $"{userId}{detected.Extension}";
        var filePath = Path.Combine(avatarsDir, fileName);

        await using (var stream = new FileStream(filePath, FileMode.Create))
        {
            await file.CopyToAsync(stream, ct);
        }

        foreach (var other in AvatarImage.StoredExtensions)
        {
            if (other == detected.Extension) continue;
            System.IO.File.Delete(Path.Combine(avatarsDir, $"{userId}{other}"));
        }

        var profileResult = UserProfile.Create(
            userId,
            avatarUrl: fileName,
            updatedBy: currentUser.UserId ?? userId);
        if (profileResult.IsFailure)
            return ToErrorResult(profileResult.Error);

        await profiles.UpsertAsync(profileResult.Value, ct);
        await uow.SaveChangesAsync(ct);

        return Ok(new { avatarUrl = $"/api/profile/avatar/{userId}" });
    }

    [HttpGet("avatar/{userId:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult> GetAvatar(Guid userId)
    {
        var avatarsDir = Path.Combine(Directory.GetCurrentDirectory(), "avatars");

        foreach (var ext in AvatarImage.StoredExtensions)
        {
            var filePath = Path.Combine(avatarsDir, $"{userId:D}{ext}");
            if (!System.IO.File.Exists(filePath)) continue;

            var bytes = await System.IO.File.ReadAllBytesAsync(filePath);
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(bytes, AvatarImage.FromExtension(ext)!.ContentType);
        }

        return NotFound();
    }

    [HttpGet("avatar/{userId}", Order = 1)]
    [AllowAnonymous]
    public ActionResult GetAvatarWithInvalidId(string userId) => NotFound();

    private string? GetAccessToken()
    {
        const string prefix = "Bearer ";
        var header = Request.Headers["Authorization"].ToString();
        if (!header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return null;

        var token = header[prefix.Length..].Trim();
        return token.Length == 0 ? null : token;
    }

    private ActionResult ToErrorResult(Error error)
    {
        return error switch
        {
            NotFoundError err => NotFound(new ErrorResponse(err.Code, err.Message)),
            _ => BadRequest(new ErrorResponse(error.Code, error.Message)),
        };
    }
}
