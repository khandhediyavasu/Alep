namespace ClientExpiryReminder.API.Models;

/// <summary>
/// Read-only row from <c>vw_ClientServices</c>: one row per active client service
/// (the three expiry columns unpivoted). Status is computed by the API, not the view.
/// </summary>
public class ClientServiceView
{
    public int ClientId { get; set; }
    public string ClientName { get; set; } = string.Empty;
    public string Area { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string EmailAddress { get; set; } = string.Empty;

    /// <summary>The client's status (Active, Enquiry, OnHold, Inactive).</summary>
    public ClientAccountStatus AccountStatus { get; set; }
    public ServiceType ServiceType { get; set; }

    /// <summary>For <see cref="ServiceType.Other"/>: which of the client's other services; otherwise null.</summary>
    public int? OtherServiceId { get; set; }

    /// <summary>For <see cref="ServiceType.Other"/>: the client's name for the service; otherwise null.</summary>
    public string? OtherServiceName { get; set; }
    public DateOnly ExpiryDate { get; set; }
}
