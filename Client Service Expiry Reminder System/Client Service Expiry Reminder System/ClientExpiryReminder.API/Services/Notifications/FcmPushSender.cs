using ClientExpiryReminder.API.Helpers;
using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
using Microsoft.Extensions.Options;

namespace ClientExpiryReminder.API.Services.Notifications;

/// <summary>
/// Sends web push notifications through Firebase Cloud Messaging (HTTP v1, Firebase Admin SDK).
/// Devices are addressed by their Firebase Installation ID (FID), which the browser gets from
/// <c>register()</c> / <c>onRegistered()</c> in the Firebase JS SDK; the older registration tokens are deprecated.
/// Without a service-account key it reports <see cref="IsConfigured"/> = false, and the reminder
/// engine skips the Push channel.
/// </summary>
public sealed class FcmPushSender : IPushSender, IDisposable
{
    /// <summary>FCM accepts at most 500 devices per multicast request.</summary>
    internal const int MaxTokensPerRequest = 500;

    private const string AppName = "client-expiry-reminder";
    private const string Icon = "/icons/icon-192x192.png";
    private const string Badge = "/icons/badge-72x72.png";

    private readonly FirebaseOptions _options;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<FcmPushSender> _logger;
    private readonly Lock _gate = new();
    private FirebaseApp? _app;

    public FcmPushSender(IOptions<FirebaseOptions> options, IHostEnvironment environment, ILogger<FcmPushSender> logger)
    {
        _options = options.Value;
        _environment = environment;
        _logger = logger;
    }

    public bool IsConfigured => _options.HasServerCredentials;

    public async Task<PushSendResult> SendAsync(IReadOnlyList<string> deviceTokens, PushMessage message,
        CancellationToken cancellationToken = default)
    {
        if (deviceTokens.Count == 0)
            return new PushSendResult(0, [], []);

        var messaging = FirebaseMessaging.GetMessaging(GetApp());
        var success = 0;
        var invalid = new List<string>();
        var errors = new List<string>();

        foreach (var chunk in deviceTokens.Chunk(MaxTokensPerRequest))
        {
            var response = await messaging.SendEachForMulticastAsync(BuildMessage(chunk, message), cancellationToken);
            for (var i = 0; i < response.Responses.Count; i++)
            {
                var result = response.Responses[i];
                if (result.IsSuccess)
                {
                    success++;
                    continue;
                }

                if (IsInvalidToken(result.Exception))
                    invalid.Add(chunk[i]);
                errors.Add(Describe(result.Exception));
            }
        }

        if (invalid.Count > 0)
            _logger.LogInformation("FCM reported {Count} unregistered or invalid device token(s)", invalid.Count);

        return new PushSendResult(success, invalid, Summarise(errors));
    }

    internal static MulticastMessage BuildMessage(IReadOnlyList<string> tokens, PushMessage message)
    {
        var data = new Dictionary<string, string>(message.Data ?? new Dictionary<string, string>())
        {
            ["title"] = message.Title,
            ["body"] = message.Body,
            ["url"] = message.Url
        };

        return new MulticastMessage
        {
            Fids = tokens.ToList(),
            Data = data,
            Webpush = new WebpushConfig
            {
                // Deliver promptly; drop the message if the device is offline for more than a day.
                Headers = new Dictionary<string, string> { ["Urgency"] = "high", ["TTL"] = "86400" },
                Notification = new WebpushNotification
                {
                    Title = message.Title,
                    Body = message.Body,
                    Icon = Icon,
                    Badge = Badge,
                    Tag = message.Tag,
                    Renotify = message.Tag is not null
                }
            }
        };
    }

    /// <summary>The token will never work again: deactivate it.</summary>
    internal static bool IsInvalidToken(FirebaseMessagingException? ex) =>
        ex?.MessagingErrorCode switch
        {
            MessagingErrorCode.Unregistered => true,
            MessagingErrorCode.SenderIdMismatch => true,
            // INVALID_ARGUMENT is also used for a bad payload; only a bad token makes the token invalid.
            MessagingErrorCode.InvalidArgument => IsAboutTarget(ex.Message),
            _ => false
        };

    private static bool IsAboutTarget(string message) =>
        message.Contains("registration token", StringComparison.OrdinalIgnoreCase)
        || message.Contains("installation", StringComparison.OrdinalIgnoreCase)
        || message.Contains("fid", StringComparison.OrdinalIgnoreCase);

    private static string Describe(FirebaseMessagingException? ex) =>
        ex is null ? "Unknown error" : ex.MessagingErrorCode is { } code ? $"{code}: {ex.Message}" : ex.Message;

    /// <summary>"Unregistered: …" ×3 becomes one line "3 devices: Unregistered: …".</summary>
    internal static IReadOnlyList<string> Summarise(IEnumerable<string> errors) =>
        errors.GroupBy(e => e)
            .Select(g => g.Count() == 1 ? g.Key : $"{g.Count()} devices: {g.Key}")
            .ToList();

    private FirebaseApp GetApp()
    {
        if (_app is not null)
            return _app;

        lock (_gate)
        {
            if (_app is not null)
                return _app;
            if (!IsConfigured)
                throw new InvalidOperationException(
                    "Push notifications are not configured: set Firebase:CredentialsPath or Firebase:CredentialsJson.");

            _app = FirebaseApp.GetInstance(AppName) ?? FirebaseApp.Create(new FirebaseAdmin.AppOptions
            {
                Credential = LoadCredential(),
                ProjectId = string.IsNullOrWhiteSpace(_options.ProjectId) ? null : _options.ProjectId
            }, AppName);
            _logger.LogInformation("Firebase Cloud Messaging initialised (project {ProjectId})", _app.Options.ProjectId ?? "from key");
            return _app;
        }
    }

    private GoogleCredential LoadCredential()
    {
        if (!string.IsNullOrWhiteSpace(_options.CredentialsJson))
            return CredentialFactory.FromJson<ServiceAccountCredential>(_options.CredentialsJson).ToGoogleCredential();

        var path = Path.IsPathRooted(_options.CredentialsPath!)
            ? _options.CredentialsPath!
            : Path.Combine(_environment.ContentRootPath, _options.CredentialsPath!);
        if (!File.Exists(path))
            throw new InvalidOperationException($"Firebase service-account file not found: {path}");

        return CredentialFactory.FromFile<ServiceAccountCredential>(path).ToGoogleCredential();
    }

    public void Dispose() => _app?.Delete();
}
