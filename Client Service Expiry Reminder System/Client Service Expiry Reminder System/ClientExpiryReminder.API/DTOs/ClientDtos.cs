using System.ComponentModel.DataAnnotations;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;

namespace ClientExpiryReminder.API.DTOs;

/// <summary>Body of <c>POST /api/clients</c> and <c>PUT /api/clients/{id}</c>.</summary>
public class ClientSaveRequest : IValidatableObject
{
    /// <example>ABC Industries</example>
    [Required(ErrorMessage = "Client name is required.")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "Client name must be 2 to 200 characters.")]
    public string ClientName { get; set; } = string.Empty;

    /// <example>GIDC Vatva</example>
    [Required(ErrorMessage = "Area is required.")]
    [StringLength(100, ErrorMessage = "Area must be at most 100 characters.")]
    public string Area { get; set; } = string.Empty;

    /// <summary>Indian mobile; accepts 9876543210, +91 98765 43210, 09876543210 etc. Stored as 10 digits.</summary>
    /// <example>+91 98765 43210</example>
    [Required(ErrorMessage = "Phone number is required.")]
    [IndianMobile]
    public string PhoneNumber { get; set; } = string.Empty;

    /// <example>abc.industries@example.com</example>
    [Required(ErrorMessage = "Email address is required.")]
    [StringLength(256, ErrorMessage = "Email address must be at most 256 characters.")]
    [RegularExpression(@"^\s*[^@\s]+@[^@\s]+\.[^@\s]{2,}\s*$", ErrorMessage = ValidationMessages.InvalidEmail)]
    public string EmailAddress { get; set; } = string.Empty;

    /// <summary>The client's ID with the Gujarat Pollution Control Board. Optional.</summary>
    /// <example>12345</example>
    [StringLength(50, ErrorMessage = "GPCB ID must be at most 50 characters.")]
    public string? GpcbId { get; set; }

    /// <summary>CTE valid upto (yyyy-MM-dd). Null if the client has no CTE.</summary>
    /// <example>2026-12-31</example>
    public DateOnly? CTEExpiryDate { get; set; }

    /// <summary>CCA valid upto (yyyy-MM-dd). Null if the client has no CCA.</summary>
    public DateOnly? CCAExpiryDate { get; set; }

    /// <summary>CGWA valid upto (yyyy-MM-dd). Null if the client has no CGWA.</summary>
    public DateOnly? CGWAExpiryDate { get; set; }

    /// <summary>
    /// Any further services (e.g. Fire NOC). Each needs a name, unique for the client, and a valid upto date.
    /// Send the full list: an item with the id of an existing service updates it, an item without an id adds one,
    /// and existing services left out are removed.
    /// </summary>
    public List<OtherServiceRequest>? OtherServices { get; set; }

    /// <summary>Active (default), OnHold or Inactive. Only Active clients get automatic reminders. Omit on update to keep it.</summary>
    [EnumDataType(typeof(ClientAccountStatus), ErrorMessage = ValidationMessages.InvalidAccountStatus)]
    public ClientAccountStatus? AccountStatus { get; set; }

    public const int MaxOtherServices = 20;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var others = OtherServices ?? [];
        if (CTEExpiryDate is null && CCAExpiryDate is null && CGWAExpiryDate is null && others.Count == 0
            && AccountStatus != ClientAccountStatus.Enquiry) // an enquiry may not hold any service yet
        {
            yield return new ValidationResult(ValidationMessages.AtLeastOneService,
                [nameof(CTEExpiryDate), nameof(CCAExpiryDate), nameof(CGWAExpiryDate)]);
        }

        foreach (var (name, date) in new[]
                 {
                     (nameof(CTEExpiryDate), CTEExpiryDate),
                     (nameof(CCAExpiryDate), CCAExpiryDate),
                     (nameof(CGWAExpiryDate), CGWAExpiryDate)
                 })
        {
            if (date is { } d && !DateLimits.IsWithinLimits(d))
                yield return new ValidationResult(ValidationMessages.DateOutOfRange, [name]);
        }

        if (others.Count > MaxOtherServices)
            yield return new ValidationResult($"A client can have at most {MaxOtherServices} other services.", [nameof(OtherServices)]);

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < others.Count; i++)
        {
            var other = others[i];
            var prefix = $"{nameof(OtherServices)}[{i}].";
            var serviceName = other?.ServiceName?.Trim() ?? string.Empty;

            if (serviceName.Length == 0)
                yield return new ValidationResult("Enter the name of the service.", [prefix + nameof(OtherServiceRequest.ServiceName)]);
            else if (serviceName.Length > 100)
                yield return new ValidationResult("Service name must be at most 100 characters.", [prefix + nameof(OtherServiceRequest.ServiceName)]);
            else if (!names.Add(serviceName))
                yield return new ValidationResult("This service is already listed.", [prefix + nameof(OtherServiceRequest.ServiceName)]);

            if (other?.ExpiryDate is not { } expiry)
                yield return new ValidationResult("Enter the valid upto date of this service.", [prefix + nameof(OtherServiceRequest.ExpiryDate)]);
            else if (!DateLimits.IsWithinLimits(expiry))
                yield return new ValidationResult(ValidationMessages.DateOutOfRange, [prefix + nameof(OtherServiceRequest.ExpiryDate)]);
        }
    }
}

/// <summary>One of the client's other services in a save request.</summary>
public class OtherServiceRequest
{
    /// <summary>Id of an existing other service to update; null to add a new one.</summary>
    public int? Id { get; set; }

    /// <example>Fire NOC</example>
    public string? ServiceName { get; set; }

    /// <summary>Valid upto (yyyy-MM-dd).</summary>
    public DateOnly? ExpiryDate { get; set; }
}

/// <summary>One of the client's other services.</summary>
public class OtherServiceDto
{
    public int Id { get; init; }
    public string ServiceName { get; init; } = string.Empty;
    public DateOnly ExpiryDate { get; init; }
}

/// <summary>One service of a client with its computed status.</summary>
public class ServiceExpiryDto
{
    public ServiceType ServiceType { get; init; }

    /// <summary>For ServiceType Other: which of the client's other services.</summary>
    public int? OtherServiceId { get; init; }

    /// <summary>For ServiceType Other: the client's name for the service.</summary>
    public string? OtherServiceName { get; init; }
    public DateOnly ExpiryDate { get; init; }

    /// <summary>Days from today (Asia/Kolkata) to the expiry date; negative once expired.</summary>
    public int DaysRemaining { get; init; }

    public ServiceStatus Status { get; init; }

    /// <summary>"Active", "Expiring Soon" or "Expired".</summary>
    public string StatusLabel { get; init; } = string.Empty;
}

/// <summary>A client as returned by the API.</summary>
public class ClientDto
{
    public int Id { get; init; }
    public string ClientName { get; init; } = string.Empty;
    public string Area { get; init; } = string.Empty;

    /// <summary>Normalised 10-digit mobile number.</summary>
    public string PhoneNumber { get; init; } = string.Empty;

    public string EmailAddress { get; init; } = string.Empty;

    /// <summary>The client's ID with the Gujarat Pollution Control Board. Null when not known.</summary>
    public string? GpcbId { get; init; }
    public DateOnly? CTEExpiryDate { get; init; }
    public DateOnly? CCAExpiryDate { get; init; }
    public DateOnly? CGWAExpiryDate { get; init; }

    /// <summary>The client's other services, by expiry date.</summary>
    public IReadOnlyList<OtherServiceDto> OtherServices { get; init; } = [];

    /// <summary>The services this client holds: CTE, CCA, CGWA (when held), then the other services by expiry date.</summary>
    public IReadOnlyList<ServiceExpiryDto> Services { get; init; } = [];

    /// <summary>Earliest expiry date across the client's services.</summary>
    public DateOnly? NearestExpiryDate { get; init; }

    /// <summary>Most urgent status across the client's services.</summary>
    public ServiceStatus OverallStatus { get; init; }

    public string OverallStatusLabel { get; init; } = string.Empty;

    /// <summary>Active, OnHold or Inactive (chosen by the user); only Active clients get automatic reminders.</summary>
    public ClientAccountStatus AccountStatus { get; init; }

    /// <summary>"Active", "On hold" or "Inactive".</summary>
    public string AccountStatusLabel { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
}

public enum ClientSortBy
{
    Name,
    Area,
    /// <summary>Earliest expiry date across the client's services.</summary>
    Expiry,
    CteExpiry,
    CcaExpiry,
    CgwaExpiry,
    CreatedAt
}

public enum SortDirection
{
    Asc,
    Desc
}

/// <summary>Query string of <c>GET /api/clients</c>.</summary>
public class ClientQueryParameters : IValidatableObject
{
    /// <summary>Matches client name, area, email or phone (partial).</summary>
    [StringLength(100)]
    public string? Search { get; set; }

    /// <summary>Area contains this text.</summary>
    [StringLength(100)]
    public string? Area { get; set; }

    /// <summary>Phone contains these digits (spaces, +91 and leading 0 are ignored).</summary>
    [StringLength(20)]
    public string? Phone { get; set; }

    /// <summary>Only clients holding this service. Combined with Status / dates, those apply to this service only.</summary>
    public ServiceType? ServiceType { get; set; }

    /// <summary>Only clients with at least one service in this status (Active, ExpiringSoon, Expired).</summary>
    public ServiceStatus? Status { get; set; }

    /// <summary>Only clients with this client status (Active, OnHold, Inactive).</summary>
    public ClientAccountStatus? AccountStatus { get; set; }

    /// <summary>Only clients with a service expiring on or after this date (yyyy-MM-dd).</summary>
    public DateOnly? ExpiryFrom { get; set; }

    /// <summary>Only clients with a service expiring on or before this date (yyyy-MM-dd).</summary>
    public DateOnly? ExpiryTo { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Page must be 1 or more.")]
    public int Page { get; set; } = 1;

    [Range(1, 100, ErrorMessage = "Page size must be between 1 and 100.")]
    public int PageSize { get; set; } = 10;

    public ClientSortBy SortBy { get; set; } = ClientSortBy.Name;
    public SortDirection SortDir { get; set; } = SortDirection.Asc;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (ExpiryFrom is { } from && ExpiryTo is { } to && from > to)
            yield return new ValidationResult(ValidationMessages.DateRangeOrder, [nameof(ExpiryFrom)]);
    }
}
