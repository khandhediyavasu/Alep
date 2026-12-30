using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClientExpiryReminder.API.Controllers;

/// <summary>Deployment and connectivity diagnostics.</summary>
[Route("api/system")]
public class SystemController(ISystemStatusService systemStatusService) : ApiControllerBase
{
    /// <summary>
    /// Shows application version, environment, database connectivity, applied/pending
    /// migrations, the configured time zone and today's business date.
    /// </summary>
    /// <remarks>Super admins only.</remarks>
    [Authorize(Policy = AuthPolicies.SuperAdminOnly)]
    [HttpGet("status")]
    [ProducesResponseType<ApiResponse<SystemStatusDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<SystemStatusDto>>> GetStatus(CancellationToken cancellationToken)
    {
        var status = await systemStatusService.GetStatusAsync(cancellationToken);
        return OkResponse(status, status.DatabaseConnected ? "System is running." : "Database is not reachable.");
    }
}
