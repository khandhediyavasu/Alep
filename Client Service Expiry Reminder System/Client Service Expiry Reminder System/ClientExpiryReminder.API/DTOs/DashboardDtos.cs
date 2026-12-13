using System.ComponentModel.DataAnnotations;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;

namespace ClientExpiryReminder.API.DTOs;

/// <summary>Counts for the dashboard summary cards. Service counts cover active clients only.</summary>
public class DashboardSummaryDto
{
    public int TotalClients { get; init; }
    public int TotalCteServices { get; init; }
    public int TotalCcaServices { get; init; }
    public int TotalCgwaServices { get; init; }

    /// <summary>Services with 0 ≤ days remaining ≤ <see cref="ExpiringSoonDays"/>.</summary>
    public int ExpiringSoonServices { get; init; }

    /// <summary>Services whose expiry date is before today.</summary>
    public int ExpiredServices { get; init; }

    public int ActiveServices { get; init; }

    /// <summary>The "Expiring Soon" threshold used for these counts (setting Reminder.ExpiringSoonDays).</summary>
    public int ExpiringSoonDays { get; init; }

    /// <summary>Today's date in the business time zone.</summary>
    public DateOnly Today { get; init; }
}

/// <summary>One client service (one row of the expiry overview / report).</summary>
public class ServiceExpiryRowDto
{
    public int ClientId { get; init; }
    public string ClientName { get; init; } = string.Empty;
    public string Area { get; init; } = string.Empty;
    public string PhoneNumber { get; init; } = string.Empty;
    public string EmailAddress { get; init; } = string.Empty;
    public ClientAccountStatus AccountStatus { get; init; }

    /// <summary>"Active", "Enquiry", "On hold" or "Inactive".</summary>
    public string AccountStatusLabel { get; init; } = string.Empty;
    public ServiceType ServiceType { get; init; }

    /// <summary>For ServiceType Other: which of the client's other services, and its name.</summary>
    public int? OtherServiceId { get; init; }
    public string? OtherServiceName { get; init; }
    public DateOnly ExpiryDate { get; init; }
    public int DaysRemaining { get; init; }
    public ServiceStatus Status { get; init; }
    public string StatusLabel { get; init; } = string.Empty;
}

public enum ExpirySortBy
{
    ExpiryDate,
    ClientName,
    Area,
    ServiceType
}

/// <summary>Query string of <c>GET /api/reports/expiry</c> (the dashboard expiry overview and Expiry Reports page).</summary>
public class ExpiryQueryParameters : IValidatableObject
{
    /// <summary>Client name contains this text.</summary>
    [StringLength(100)]
    public string? ClientName { get; set; }

    /// <summary>Area contains this text.</summary>
    [StringLength(100)]
    public string? Area { get; set; }

    /// <summary>Phone contains these digits (+91, leading 0 and spaces ignored).</summary>
    [StringLength(20)]
    public string? Phone { get; set; }

    public ServiceType? ServiceType { get; set; }

    public ServiceStatus? Status { get; set; }

    /// <summary>Only services of clients with this client status (Active, Enquiry, OnHold, Inactive).</summary>
    public ClientAccountStatus? AccountStatus { get; set; }

    /// <summary>Expiry date on or after (yyyy-MM-dd).</summary>
    public DateOnly? FromDate { get; set; }

    /// <summary>Expiry date on or before (yyyy-MM-dd).</summary>
    public DateOnly? ToDate { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Page must be 1 or more.")]
    public int Page { get; set; } = 1;

    [Range(1, 100, ErrorMessage = "Page size must be between 1 and 100.")]
    public int PageSize { get; set; } = 10;

    /// <summary>Default: ExpiryDate ascending (most urgent first).</summary>
    public ExpirySortBy SortBy { get; set; } = ExpirySortBy.ExpiryDate;

    public SortDirection SortDir { get; set; } = SortDirection.Asc;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (FromDate is { } from && ToDate is { } to && from > to)
            yield return new ValidationResult(ValidationMessages.DateRangeOrder, [nameof(FromDate)]);
    }
}
