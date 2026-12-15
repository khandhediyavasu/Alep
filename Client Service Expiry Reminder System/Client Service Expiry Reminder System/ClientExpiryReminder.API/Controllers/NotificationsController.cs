using ClientExpiryReminder.API.BackgroundJobs;
using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Services;
using Microsoft.AspNetCore.Mvc;

namespace ClientExpiryReminder.API.Controllers;

/// <summary>Reminder history, settings, scheduler status, manual run and retry.</summary>
[Route("api/notifications")]
public class NotificationsController(
    INotificationService notifications,
    IReminderSettingsService reminderSettings,
    IDeviceService deviceService,
    ReminderRunCoordinator coordinator,
    IInquirySummaryService inquirySummary) : ApiControllerBase
{
    /// <summary>Paged notification log, newest first. Dates are business dates (India time).</summary>
    [HttpGet("history")]
    [ProducesResponseType<ApiResponse<PagedResult<NotificationLogDto>>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ApiResponse<PagedResult<NotificationLogDto>>>> GetHistory(
        [FromQuery] NotificationHistoryQuery query, CancellationToken cancellationToken) =>
        OkResponse(await notifications.GetHistoryAsync(query, cancellationToken));

    /// <summary>Resends a failed reminder now, regardless of how many attempts it has had.</summary>
    [HttpPost("{id:long}/retry")]
    [ProducesResponseType<ApiResponse<NotificationLogDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<NotificationLogDto>>> Retry(long id, CancellationToken cancellationToken)
    {
        var result = await notifications.RetryAsync(id, cancellationToken);
        return OkResponse(result, result.DeliveryStatus == Models.DeliveryStatus.Sent
            ? "Reminder sent."
            : $"Retry failed: {result.ErrorMessage}");
    }

    /// <summary>
    /// Runs today's reminder pass immediately. Safe to repeat: reminders already sent are never sent again.
    /// Does not replace the scheduled daily run.
    /// </summary>
    [HttpPost("run-now")]
    [ProducesResponseType<ApiResponse<ReminderRunResultDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<ReminderRunResultDto>>> RunNow(CancellationToken cancellationToken)
    {
        var result = await coordinator.RunAsync(ReminderTrigger.Manual, waitIfBusy: true, cancellationToken)
                     ?? throw new ConflictException("A reminder run is already in progress. Try again in a minute.");

        var message = result.RemindersDue == 0
            ? "No reminders are due today."
            : $"{result.Sent} sent, {result.Failed} failed, {result.AlreadySent} already sent earlier.";
        return OkResponse(result, message);
    }

    /// <summary>
    /// Sends the inquiry summary to admins now, on the inquiry channels turned on in Settings
    /// (even when the weekly summary is off). Does not change the weekly schedule.
    /// </summary>
    [HttpPost("inquiry-summary")]
    [ProducesResponseType<ApiResponse<InquirySummaryResultDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<InquirySummaryResultDto>>> SendInquirySummary(CancellationToken cancellationToken)
    {
        var result = await inquirySummary.SendAsync(manual: true, cancellationToken);
        return OkResponse(result, result.Message);
    }

    /// <summary>Sends a test email to the admin recipients (from Settings) and logs it.</summary>
    [HttpPost("test-email")]
    [ProducesResponseType<ApiResponse<NotificationLogDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ApiResponse<NotificationLogDto>>> SendTestEmail(CancellationToken cancellationToken)
    {
        var result = await notifications.SendTestEmailAsync(cancellationToken);
        return OkResponse(result.Log, result.Message);
    }

    /// <summary>
    /// Sends a test push notification to every registered device (or only <c>deviceId</c>) and logs it.
    /// Works even when the Push channel is turned off in Settings.
    /// </summary>
    [HttpPost("test")]
    [ProducesResponseType<ApiResponse<NotificationLogDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<NotificationLogDto>>> SendTestPush(
        [FromBody] TestPushRequest? request, CancellationToken cancellationToken)
    {
        var result = await deviceService.SendTestAsync(request?.DeviceId, cancellationToken);
        return OkResponse(result.Log, result.Message);
    }

    /// <summary>Reminder schedule and notification channel settings.</summary>
    [HttpGet("settings")]
    [ProducesResponseType<ApiResponse<ReminderSettingsDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<ReminderSettingsDto>>> GetSettings(CancellationToken cancellationToken) =>
        OkResponse(await reminderSettings.GetAsync(cancellationToken));

    /// <summary>Saves all reminder settings. Takes effect on the scheduler's next check (within a minute).</summary>
    [HttpPut("settings")]
    [ProducesResponseType<ApiResponse<ReminderSettingsDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ApiResponse<ReminderSettingsDto>>> UpdateSettings(
        [FromBody] ReminderSettingsDto dto, CancellationToken cancellationToken) =>
        OkResponse(await reminderSettings.UpdateAsync(dto, cancellationToken), "Settings saved.");

    /// <summary>Scheduler state (last and next run) and whether email and push are ready.</summary>
    [HttpGet("status")]
    [ProducesResponseType<ApiResponse<ReminderStatusDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<ReminderStatusDto>>> GetStatus(CancellationToken cancellationToken) =>
        OkResponse(await reminderSettings.GetStatusAsync(cancellationToken));
}
