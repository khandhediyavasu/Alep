using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClientExpiryReminder.API.Controllers;

/// <summary>
/// The client's personal sign-up page (<c>/subscribe/{link}</c>), where a client turns on push reminders on their
/// own phone or computer. The unguessable link is the only key: it shows that client's own services and nothing else.
/// These endpoints are public: clients don't sign in.
/// </summary>
[AllowAnonymous]
[Route("api/subscribe/{link}")]
public class SubscribeController(IDeviceService deviceService) : ApiControllerBase
{
    /// <summary>The client's name and services, and the push configuration for the browser.</summary>
    [HttpGet]
    [ProducesResponseType<ApiResponse<SubscribePageDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<SubscribePageDto>>> Get(string link, CancellationToken cancellationToken) =>
        OkResponse(await deviceService.GetSubscribePageAsync(link, cancellationToken));

    /// <summary>Turns on push reminders for this device (or refreshes it).</summary>
    [HttpPost("register")]
    [ProducesResponseType<ApiResponse<DeviceDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<DeviceDto>>> Register(
        string link, [FromBody] RegisterDeviceRequest request, CancellationToken cancellationToken) =>
        OkResponse(await deviceService.RegisterClientDeviceAsync(link, request, cancellationToken),
            "Notifications turned on for this device.");

    /// <summary>Turns push reminders off for this device.</summary>
    [HttpPost("unregister")]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse>> Unregister(
        string link, [FromBody] UnregisterClientDeviceRequest request, CancellationToken cancellationToken)
    {
        await deviceService.UnregisterClientDeviceAsync(link, request.Token, cancellationToken);
        return OkMessage("Notifications turned off for this device.");
    }
}

/// <summary>Admin side of a client's push notifications.</summary>
[Route("api/clients/{id:int}/push")]
public class ClientPushController(IDeviceService deviceService) : ApiControllerBase
{
    /// <summary>The client's personal sign-up link and the devices they turned on.</summary>
    [HttpGet]
    [ProducesResponseType<ApiResponse<ClientPushDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<ClientPushDto>>> Get(int id, CancellationToken cancellationToken) =>
        OkResponse(await deviceService.GetClientPushAsync(id, cancellationToken));

    /// <summary>Sends a test notification to the client's devices.</summary>
    [HttpPost("test")]
    [ProducesResponseType<ApiResponse<NotificationLogDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<NotificationLogDto>>> SendTest(int id, CancellationToken cancellationToken)
    {
        var result = await deviceService.SendClientTestAsync(id, cancellationToken);
        return OkResponse(result.Log, result.Message);
    }
}
