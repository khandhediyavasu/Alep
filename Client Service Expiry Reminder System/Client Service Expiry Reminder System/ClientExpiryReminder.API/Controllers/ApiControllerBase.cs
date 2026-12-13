using ClientExpiryReminder.API.DTOs;
using Microsoft.AspNetCore.Mvc;

namespace ClientExpiryReminder.API.Controllers;

/// <summary>Common base for all API controllers: JSON only, wraps results in <see cref="ApiResponse{T}"/>.</summary>
[ApiController]
[Produces("application/json")]
[ProducesResponseType<ApiResponse>(StatusCodes.Status500InternalServerError)]
public abstract class ApiControllerBase : ControllerBase
{
    protected ActionResult<ApiResponse<T>> OkResponse<T>(T data, string? message = null) =>
        Ok(ApiResponse<T>.Ok(data, message));

    protected ActionResult<ApiResponse<T>> CreatedResponse<T>(string actionName, object routeValues, T data, string? message = null) =>
        CreatedAtAction(actionName, routeValues, ApiResponse<T>.Ok(data, message));

    protected ActionResult<ApiResponse> OkMessage(string message) => Ok(ApiResponse.Succeeded(message));
}
