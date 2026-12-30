using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClientExpiryReminder.API.Controllers;

/// <summary>The people who can sign in. Super admins only.</summary>
[Route("api/users")]
[Authorize(Policy = AuthPolicies.SuperAdminOnly)]
[ProducesResponseType<ApiResponse>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ApiResponse>(StatusCodes.Status403Forbidden)]
public class UsersController(IUserService userService) : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType<ApiResponse<IReadOnlyList<UserDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<UserDto>>>> GetUsers(CancellationToken cancellationToken) =>
        OkResponse(await userService.GetUsersAsync(cancellationToken));

    [HttpGet("{id:int}")]
    [ProducesResponseType<ApiResponse<UserDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<UserDto>>> GetUser(int id, CancellationToken cancellationToken) =>
        OkResponse(await userService.GetUserAsync(id, cancellationToken));

    /// <summary>Adds someone who can sign in with this email and password.</summary>
    [HttpPost]
    [ProducesResponseType<ApiResponse<UserDto>>(StatusCodes.Status201Created)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ApiResponse<UserDto>>> CreateUser(
        [FromBody] UserCreateRequest request, CancellationToken cancellationToken)
    {
        var user = await userService.CreateUserAsync(request, cancellationToken);
        return CreatedResponse(nameof(GetUser), new { id = user.Id }, user, $"{user.FullName} can now sign in.");
    }

    /// <summary>Changes name, email, role, or turns the account on or off.</summary>
    [HttpPut("{id:int}")]
    [ProducesResponseType<ApiResponse<UserDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<UserDto>>> UpdateUser(
        int id, [FromBody] UserUpdateRequest request, CancellationToken cancellationToken) =>
        OkResponse(await userService.UpdateUserAsync(id, request, User.GetUserId(), cancellationToken), "User updated.");

    /// <summary>Sets a new password for someone else and signs them out everywhere.</summary>
    [HttpPost("{id:int}/reset-password")]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse>> ResetPassword(
        int id, [FromBody] ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        await userService.ResetPasswordAsync(id, request, User.GetUserId(), cancellationToken);
        return OkMessage("Password reset.");
    }
}
