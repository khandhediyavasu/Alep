using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Services;
using Microsoft.AspNetCore.Mvc;

namespace ClientExpiryReminder.API.Controllers;

/// <summary>Expiry reports, and their Excel / PDF export.</summary>
[Route("api/reports")]
public class ReportsController(IDashboardService dashboardService, IReportExportService exportService) : ApiControllerBase
{
    /// <summary>
    /// Service-level expiry overview: one row per client service, with days remaining and status.
    /// Used by the dashboard table and the Expiry Reports page.
    /// </summary>
    /// <remarks>
    /// Examples: <c>?status=ExpiringSoon</c> · <c>?serviceType=CGWA&amp;fromDate=2026-12-01&amp;toDate=2026-12-31</c> ·
    /// <c>?clientName=abc&amp;sortBy=ClientName</c>
    /// </remarks>
    [HttpGet("expiry")]
    [ProducesResponseType<ApiResponse<PagedResult<ServiceExpiryRowDto>>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ApiResponse<PagedResult<ServiceExpiryRowDto>>>> GetExpiryReport(
        [FromQuery] ExpiryQueryParameters query, CancellationToken cancellationToken) =>
        OkResponse(await dashboardService.GetExpiryReportAsync(query, cancellationToken));

    /// <summary>
    /// Downloads the expiry report with the same filters and sort as <c>GET /api/reports/expiry</c>, all pages
    /// (up to 5000 rows), as Excel (<c>format=Excel</c>) or PDF (<c>format=Pdf</c>).
    /// With <c>enquiries=true</c> it lists the enquiry clients instead (the Enquiry tab).
    /// </summary>
    [HttpGet("expiry/export")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ExportExpiryReport(
        [FromQuery] ExpiryQueryParameters query, [FromQuery] ExportFormat format = ExportFormat.Excel,
        [FromQuery] bool enquiries = false, CancellationToken cancellationToken = default)
    {
        var file = await exportService.ExportAsync(query, enquiries, format, cancellationToken);
        return File(file.Content, file.ContentType, file.FileName);
    }
}
