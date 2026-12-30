using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Services;
using Microsoft.AspNetCore.Mvc;

namespace ClientExpiryReminder.API.Controllers;

/// <summary>Browsers and phones that receive push notifications.</summary>
[Route("api/devices")]
public class DevicesController(IDeviceService deviceService) : ApiControllerBase
{
    /// <summary>
    /// Public Firebase web values the browser needs to register for push, and whether push works on this server.
    /// </summary>
    [HttpGet("push-config")]
    [ProducesResponseType<ApiResponse<PushConfigDto>>(StatusCodes.Status200OK)]
    public ActionResult<ApiResponse<PushConfigDto>> GetPushConfig() => OkResponse(deviceService.GetPushConfig());

    /// <summary>Devices that receive push notifications, most recently used first.</summary>
    [HttpGet]
    [ProducesResponseType<ApiResponse<IReadOnlyList<DeviceDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<DeviceDto>>>> GetAll(CancellationToken cancellationToken) =>
        OkResponse(await deviceService.GetDevicesAsync(cancellationToken));

    /// <summary>
    /// Registers this browser's FCM installation ID (FID), or refreshes it when it is already known. The app calls this
    /// when notifications are turned on, and again on each start so the token stays current.
    /// </summary>
    [HttpPost("register")]
    [ProducesResponseType<ApiResponse<DeviceDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ApiResponse<DeviceDto>>> Register(
        [FromBody] RegisterDeviceRequest request, CancellationToken cancellationToken) =>
        OkResponse(await deviceService.RegisterAsync(request, User.GetUserId(), cancellationToken), "Notifications turned on for this device.");

    /// <summary>Stops push notifications to one device.</summary>
    [HttpDelete("{id:int}")]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse>> Unregister(int id, CancellationToken cancellationToken)
    {
        await deviceService.UnregisterAsync(id, cancellationToken);
        return OkMessage("Notifications turned off for that device.");
    }
}
