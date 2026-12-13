using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Services;
using Microsoft.AspNetCore.Mvc;

namespace ClientExpiryReminder.API.Controllers;

/// <summary>Client management: list, view, create, update and (soft) delete clients.</summary>
[Route("api/clients")]
[ProducesResponseType<ApiResponse>(StatusCodes.Status400BadRequest)]
public class ClientsController(IClientService clientService) : ApiControllerBase
{
    /// <summary>Searches, filters, sorts and pages active clients.</summary>
    /// <remarks>
    /// Examples:
    /// <c>GET /api/clients?search=abc</c> ·
    /// <c>GET /api/clients?serviceType=CTE&amp;status=ExpiringSoon</c> ·
    /// <c>GET /api/clients?sortBy=Expiry&amp;sortDir=Asc&amp;page=1&amp;pageSize=20</c>
    /// </remarks>
    [HttpGet]
    [ProducesResponseType<ApiResponse<PagedResult<ClientDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<PagedResult<ClientDto>>>> GetClients(
        [FromQuery] ClientQueryParameters query, CancellationToken cancellationToken)
    {
        var result = await clientService.GetClientsAsync(query, cancellationToken);
        return OkResponse(result);
    }

    /// <summary>Returns one client with the status of each service.</summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType<ApiResponse<ClientDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<ClientDto>>> GetClient(int id, CancellationToken cancellationToken)
    {
        var client = await clientService.GetClientAsync(id, cancellationToken);
        return OkResponse(client);
    }

    /// <summary>Distinct areas of active clients, for filter drop-downs.</summary>
    [HttpGet("areas")]
    [ProducesResponseType<ApiResponse<IReadOnlyList<string>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<string>>>> GetAreas(CancellationToken cancellationToken)
    {
        var areas = await clientService.GetAreasAsync(cancellationToken);
        return OkResponse(areas);
    }

    /// <summary>Creates a client. At least one service expiry date is required.</summary>
    [HttpPost]
    [ProducesResponseType<ApiResponse<ClientDto>>(StatusCodes.Status201Created)]
    public async Task<ActionResult<ApiResponse<ClientDto>>> CreateClient(
        [FromBody] ClientSaveRequest request, CancellationToken cancellationToken)
    {
        var client = await clientService.CreateClientAsync(request, cancellationToken);
        return CreatedResponse(nameof(GetClient), new { id = client.Id }, client, "Client created successfully.");
    }

    /// <summary>Replaces all fields of a client.</summary>
    [HttpPut("{id:int}")]
    [ProducesResponseType<ApiResponse<ClientDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<ClientDto>>> UpdateClient(
        int id, [FromBody] ClientSaveRequest request, CancellationToken cancellationToken)
    {
        var client = await clientService.UpdateClientAsync(id, request, cancellationToken);
        return OkResponse(client, "Client updated successfully.");
    }

    /// <summary>Deletes a client (soft delete: notification history is kept).</summary>
    [HttpDelete("{id:int}")]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse>> DeleteClient(int id, CancellationToken cancellationToken)
    {
        await clientService.DeleteClientAsync(id, cancellationToken);
        return OkMessage("Client deleted successfully.");
    }
}
