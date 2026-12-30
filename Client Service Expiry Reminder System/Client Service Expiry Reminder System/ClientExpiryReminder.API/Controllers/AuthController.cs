using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClientExpiryReminder.API.Controllers;

/// <summary>Signing in, and the signed-in user's own account.</summary>
[Route("api/auth")]
public class AuthController(IAuthService authService) : ApiControllerBase
{
    /// <summary>Checks the email and password and returns a token for the <c>Authorization: Bearer</c> header.</summary>
    [AllowAnonymous]
    [HttpPost("login")]
    [ProducesResponseType<ApiResponse<LoginResultDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<ApiResponse<LoginResultDto>>> Login(
        [FromBody] LoginRequest request, CancellationToken cancellationToken) =>
        OkResponse(await authService.LoginAsync(request, cancellationToken));

    /// <summary>The signed-in user.</summary>
    [HttpGet("me")]
    [ProducesResponseType<ApiResponse<UserDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ApiResponse<UserDto>>> GetMe(CancellationToken cancellationToken) =>
        OkResponse(await authService.GetProfileAsync(User.GetUserId(), cancellationToken));

    /// <summary>
    /// Changes the signed-in user's password. Signs out their other devices; the returned token keeps this one signed in.
    /// </summary>
    [HttpPost("change-password")]
    [ProducesResponseType<ApiResponse<LoginResultDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<ApiResponse<LoginResultDto>>> ChangePassword(
        [FromBody] ChangePasswordRequest request, CancellationToken cancellationToken) =>
        OkResponse(await authService.ChangePasswordAsync(User.GetUserId(), request, cancellationToken), "Password changed.");
}
