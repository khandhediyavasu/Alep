namespace ClientExpiryReminder.API.Models;

/// <summary>
/// A service beyond CTE / CCA / CGWA that the client holds (e.g. "Fire NOC"), named by the user.
/// A client can have any number; each is reminded about like the standard services (ServiceType Other).
/// </summary>
public class ClientOtherService
{
    public int Id { get; set; }
    public int ClientId { get; set; }
    public Client Client { get; set; } = null!;

    /// <summary>The service's name, unique per client (case-insensitive).</summary>
    public string ServiceName { get; set; } = string.Empty;

    /// <summary>Valid upto (inclusive).</summary>
    public DateOnly ExpiryDate { get; set; }
}

/// <summary>One service a client holds: a standard one, or one of their other services.</summary>
public readonly record struct ClientServiceEntry(ServiceType ServiceType, int? OtherServiceId, string? OtherServiceName, DateOnly ExpiryDate);
