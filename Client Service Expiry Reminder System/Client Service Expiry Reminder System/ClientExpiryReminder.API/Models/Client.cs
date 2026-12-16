namespace ClientExpiryReminder.API.Models;

public class Client : IHasCreatedAt, IHasUpdatedAt
{
    public int Id { get; set; }
    public string ClientName { get; set; } = string.Empty;
    public string Area { get; set; } = string.Empty;

    /// <summary>Normalised 10-digit Indian mobile number (no +91 / leading 0).</summary>
    public string PhoneNumber { get; set; } = string.Empty;

    public string EmailAddress { get; set; } = string.Empty;

    /// <summary>The client's ID with the Gujarat Pollution Control Board. Null when not known.</summary>
    public string? GpcbId { get; set; }

    /// <summary>Active, On hold or Inactive, chosen by the user. Only Active clients get automatic reminders.</summary>
    public ClientAccountStatus AccountStatus { get; set; } = ClientAccountStatus.Active;

    /// <summary>CTE valid upto (inclusive). Null when the client does not hold CTE.</summary>
    public DateOnly? CTEExpiryDate { get; set; }

    /// <summary>CCA valid upto (inclusive). Null when the client does not hold CCA.</summary>
    public DateOnly? CCAExpiryDate { get; set; }

    /// <summary>CGWA valid upto (inclusive). Null when the client does not hold CGWA.</summary>
    public DateOnly? CGWAExpiryDate { get; set; }

    /// <summary>Services beyond CTE / CCA / CGWA (any number). Always loaded with the client (auto-include).</summary>
    public ICollection<ClientOtherService> OtherServices { get; set; } = new List<ClientOtherService>();

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>False = soft-deleted.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Random, unguessable key in the client's personal sign-up link (<c>/subscribe/{token}</c>), where the client
    /// turns on push reminders on their own phone or computer. 32 lowercase hex characters, generated on creation.
    /// </summary>
    public string PushLinkToken { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>The client's own devices that receive push reminders.</summary>
    public ICollection<DeviceToken> DeviceTokens { get; set; } = new List<DeviceToken>();

    public ICollection<NotificationLog> NotificationLogs { get; set; } = new List<NotificationLog>();

    /// <summary>The services stored as columns of the client (everything but Other).</summary>
    public static readonly ServiceType[] StandardServiceTypes = [ServiceType.CTE, ServiceType.CCA, ServiceType.CGWA];

    /// <summary>Every service the client holds: CTE, CCA, CGWA (when held), then their other services by expiry date.</summary>
    public IEnumerable<ClientServiceEntry> AllServices()
    {
        foreach (var type in StandardServiceTypes)
        {
            if (GetExpiryDate(type) is { } expiry)
                yield return new ClientServiceEntry(type, null, null, expiry);
        }
        foreach (var other in OtherServices.OrderBy(o => o.ExpiryDate).ThenBy(o => o.ServiceName))
            yield return new ClientServiceEntry(ServiceType.Other, other.Id, other.ServiceName, other.ExpiryDate);
    }

    /// <summary>Returns the expiry date stored for a standard service (see <see cref="OtherServices"/> for the rest).</summary>
    public DateOnly? GetExpiryDate(ServiceType serviceType) => serviceType switch
    {
        ServiceType.CTE => CTEExpiryDate,
        ServiceType.CCA => CCAExpiryDate,
        ServiceType.CGWA => CGWAExpiryDate,
        _ => throw new ArgumentOutOfRangeException(nameof(serviceType), serviceType, null)
    };
}
