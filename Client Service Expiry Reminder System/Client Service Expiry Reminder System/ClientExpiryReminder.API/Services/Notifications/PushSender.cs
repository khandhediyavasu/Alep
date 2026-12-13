namespace ClientExpiryReminder.API.Services.Notifications;

/// <summary>A push notification.</summary>
/// <param name="Title">Notification title.</param>
/// <param name="Body">Notification text.</param>
/// <param name="Url">App page opened when the notification is clicked, e.g. <c>/clients/12</c>.</param>
/// <param name="Tag">Notifications with the same tag replace each other on a device.</param>
/// <param name="Data">Extra values for the app.</param>
public sealed record PushMessage(
    string Title,
    string Body,
    string Url = "/dashboard",
    string? Tag = null,
    IReadOnlyDictionary<string, string>? Data = null);

/// <summary>Outcome of a multicast push.</summary>
/// <param name="SuccessCount">Devices that accepted the message.</param>
/// <param name="InvalidTokens">Tokens the push service reported as unregistered or invalid; they are deactivated.</param>
/// <param name="Errors">Per-device errors, for the log's ErrorMessage.</param>
public sealed record PushSendResult(int SuccessCount, IReadOnlyList<string> InvalidTokens, IReadOnlyList<string> Errors);

public interface IPushSender
{
    /// <summary>True when the push service (Firebase) credentials are configured.</summary>
    bool IsConfigured { get; }

    /// <summary>
    /// Sends to every token. Per-device failures are returned in the result; a failure of the whole
    /// request (bad credentials, network) throws.
    /// </summary>
    Task<PushSendResult> SendAsync(IReadOnlyList<string> deviceTokens, PushMessage message, CancellationToken cancellationToken = default);
}
