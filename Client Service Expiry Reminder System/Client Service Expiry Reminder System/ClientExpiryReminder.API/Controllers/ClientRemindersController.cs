using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Services;
using Microsoft.AspNetCore.Mvc;

namespace ClientExpiryReminder.API.Controllers;

/// <summary>Reminders sent by hand from a client's page.</summary>
[Route("api/clients/{id:int}/reminder")]
[Route("api/clients/{id:int}/reminder-email")] // the earlier name, kept so old links still work
public class ClientRemindersController(INotificationService notifications) : ApiControllerBase
{
    /// <summary>
    /// Reminds the client now about every service that is expiring soon or expired: one email, and one
    /// notification on each phone where they turned reminders on. Uses whichever of the two can reach them.
    /// One log row per channel, type Manual; the automatic reminder schedule is not changed.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<ApiResponse<IReadOnlyList<NotificationLogDto>>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<NotificationLogDto>>>> Send(int id, CancellationToken cancellationToken)
    {
        var result = await notifications.SendClientReminderAsync(id, cancellationToken);
        return OkResponse(result.Logs, result.Message);
    }
}
