namespace ClientExpiryReminder.API.Helpers;

/// <summary>
/// Bound from the <c>Firebase</c> configuration section.
/// The service-account key is a secret: give either a path to the JSON file (kept outside the web root),
/// or the JSON itself through User Secrets / an environment variable. Never commit it.
/// </summary>
public class FirebaseOptions
{
    public const string SectionName = "Firebase";

    /// <summary>Path to the service-account JSON file (environment variable <c>Firebase__CredentialsPath</c>).</summary>
    public string? CredentialsPath { get; set; }

    /// <summary>The service-account JSON itself (User Secrets or <c>Firebase__CredentialsJson</c>). Secret.</summary>
    public string? CredentialsJson { get; set; }

    /// <summary>Firebase project id. Optional: read from the service-account key when empty.</summary>
    public string? ProjectId { get; set; }

    /// <summary>Public web-app values the browser needs to register for push. Not secret.</summary>
    public FirebaseWebOptions Web { get; set; } = new();

    /// <summary>The server can send push messages.</summary>
    public bool HasServerCredentials =>
        !string.IsNullOrWhiteSpace(CredentialsPath) || !string.IsNullOrWhiteSpace(CredentialsJson);
}

/// <summary>
/// Firebase console → Project settings → General → Your apps (web app config), and
/// Cloud Messaging → Web Push certificates (VAPID key). These identify the project; they are not secrets.
/// </summary>
public class FirebaseWebOptions
{
    public string? ApiKey { get; set; }
    public string? AuthDomain { get; set; }
    public string? ProjectId { get; set; }
    public string? MessagingSenderId { get; set; }
    public string? AppId { get; set; }

    /// <summary>Web Push certificate public key ("VAPID key").</summary>
    public string? VapidKey { get; set; }

    public IReadOnlyList<string> MissingValues(string? fallbackProjectId)
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(ApiKey)) missing.Add("Firebase:Web:ApiKey");
        if (string.IsNullOrWhiteSpace(ProjectId) && string.IsNullOrWhiteSpace(fallbackProjectId)) missing.Add("Firebase:Web:ProjectId");
        if (string.IsNullOrWhiteSpace(MessagingSenderId)) missing.Add("Firebase:Web:MessagingSenderId");
        if (string.IsNullOrWhiteSpace(AppId)) missing.Add("Firebase:Web:AppId");
        if (string.IsNullOrWhiteSpace(VapidKey)) missing.Add("Firebase:Web:VapidKey");
        return missing;
    }
}
