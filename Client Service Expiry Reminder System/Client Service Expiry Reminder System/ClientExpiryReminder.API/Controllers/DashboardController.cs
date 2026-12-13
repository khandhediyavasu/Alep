using System.ComponentModel.DataAnnotations;
using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Services;
using Microsoft.AspNetCore.Mvc;

namespace ClientExpiryReminder.API.Controllers;

/// <summary>Dashboard summary cards and expiring / expired service lists.</summary>
[Route("api/dashboard")]
public class DashboardController(IDashboardService dashboardService) : ApiControllerBase
{
    /// <summary>Counts for the summary cards: clients, services per type, expiring soon, expired.</summary>
    [HttpGet("summary")]
    [ProducesResponseType<ApiResponse<DashboardSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<DashboardSummaryDto>>> GetSummary(CancellationToken cancellationToken) =>
        OkResponse(await dashboardService.GetSummaryAsync(cancellationToken));

    /// <summary>Services expiring from today up to <paramref name="days"/> days ahead, soonest first.</summary>
    /// <param name="days">Look-ahead in days (0–365). Default: the Expiring Soon threshold (30).</param>
    /// <param name="cancellationToken"></param>
    [HttpGet("expiring-services")]
    [ProducesResponseType<ApiResponse<IReadOnlyList<ServiceExpiryRowDto>>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ServiceExpiryRowDto>>>> GetExpiringServices(
        [FromQuery, Range(0, 365, ErrorMessage = "Days must be between 0 and 365.")] int? days,
        CancellationToken cancellationToken) =>
        OkResponse(await dashboardService.GetExpiringServicesAsync(days, cancellationToken));

    /// <summary>Services already expired, oldest expiry first.</summary>
    [HttpGet("expired-services")]
    [ProducesResponseType<ApiResponse<IReadOnlyList<ServiceExpiryRowDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ServiceExpiryRowDto>>>> GetExpiredServices(CancellationToken cancellationToken) =>
        OkResponse(await dashboardService.GetExpiredServicesAsync(cancellationToken));
}
