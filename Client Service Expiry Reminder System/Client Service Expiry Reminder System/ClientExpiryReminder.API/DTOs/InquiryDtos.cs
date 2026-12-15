using System.ComponentModel.DataAnnotations;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;

namespace ClientExpiryReminder.API.DTOs;

/// <summary>Body of <c>POST /api/inquiries</c> and <c>PUT /api/inquiries/{id}</c>.</summary>
public class InquirySaveRequest : IValidatableObject
{
    /// <example>ABC Industries</example>
    [Required(ErrorMessage = "Party name is required.")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "Party name must be 2 to 200 characters.")]
    public string ClientName { get; set; } = string.Empty;

    /// <example>Mr. Patel</example>
    [StringLength(100, ErrorMessage = "Contact person must be at most 100 characters.")]
    public string? ContactPerson { get; set; }

    /// <example>GIDC Vatva</example>
    [Required(ErrorMessage = "Area is required.")]
    [StringLength(100, ErrorMessage = "Area must be at most 100 characters.")]
    public string Area { get; set; } = string.Empty;

    /// <summary>Indian mobile; accepts 9876543210, +91 98765 43210, 09876543210 etc. Stored as 10 digits.</summary>
    [Required(ErrorMessage = "Phone number is required.")]
    [IndianMobile]
    public string PhoneNumber { get; set; } = string.Empty;

    /// <summary>Optional.</summary>
    [StringLength(256, ErrorMessage = "Email address must be at most 256 characters.")]
    [RegularExpression(@"^\s*[^@\s]+@[^@\s]+\.[^@\s]{2,}\s*$", ErrorMessage = ValidationMessages.InvalidEmail)]
    public string? EmailAddress { get; set; }

    /// <summary>The day the inquiry came in (yyyy-MM-dd). Defaults to today.</summary>
    public DateOnly? InquiryDate { get; set; }

    [EnumDataType(typeof(InquirySource), ErrorMessage = "Choose where the inquiry came from.")]
    public InquirySource Source { get; set; } = InquirySource.PhoneCall;

    /// <summary>New, FollowUp, QuotationSent, Confirmed or Lost. (Converted is set only by converting the inquiry.)</summary>
    [EnumDataType(typeof(InquiryStatus), ErrorMessage = "Choose a valid inquiry status.")]
    public InquiryStatus Status { get; set; } = InquiryStatus.New;

    /// <summary>The services asked about: at least one.</summary>
    public List<InquiryServiceType>? Services { get; set; }

    /// <summary>Required when Services includes Other.</summary>
    [StringLength(200, ErrorMessage = "Other service details must be at most 200 characters.")]
    public string? OtherServiceDetails { get; set; }

    [StringLength(2000, ErrorMessage = "Requirement must be at most 2000 characters.")]
    public string? Requirement { get; set; }

    [Range(0, 9_999_999_999.99, ErrorMessage = "Quoted amount must be between 0 and 9,99,99,99,999.")]
    public decimal? QuotedAmount { get; set; }

    public DateOnly? NextFollowUpDate { get; set; }

    /// <summary>On create only: a first remark to log with the inquiry.</summary>
    [StringLength(1000, ErrorMessage = "Remark must be at most 1000 characters.")]
    public string? Remark { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var services = Services ?? [];
        if (services.Count == 0)
            yield return new ValidationResult("Choose at least one service.", [nameof(Services)]);
        if (services.Any(s => !Enum.IsDefined(s)))
            yield return new ValidationResult("Choose services from the list.", [nameof(Services)]);

        if (services.Contains(InquiryServiceType.Other) && string.IsNullOrWhiteSpace(OtherServiceDetails))
            yield return new ValidationResult("Describe the other service.", [nameof(OtherServiceDetails)]);

        if (InquiryDate is { } date && !DateLimits.IsWithinLimits(date))
            yield return new ValidationResult(ValidationMessages.DateOutOfRange, [nameof(InquiryDate)]);
        if (NextFollowUpDate is { } followUp && !DateLimits.IsWithinLimits(followUp))
            yield return new ValidationResult(ValidationMessages.DateOutOfRange, [nameof(NextFollowUpDate)]);
    }
}

/// <summary>Body of <c>POST /api/inquiries/{id}/remarks</c>.</summary>
public class InquiryRemarkRequest
{
    /// <example>Called; they will share the plant layout by Friday.</example>
    [Required(ErrorMessage = "Write a remark.")]
    [StringLength(1000, ErrorMessage = "Remark must be at most 1000 characters.")]
    public string Remark { get; set; } = string.Empty;

    /// <summary>Optionally move the next follow-up date at the same time (null keeps it).</summary>
    public DateOnly? NextFollowUpDate { get; set; }

    /// <summary>Optionally change the status at the same time (null keeps it; Converted not allowed).</summary>
    [EnumDataType(typeof(InquiryStatus), ErrorMessage = "Choose a valid inquiry status.")]
    public InquiryStatus? Status { get; set; }
}

public class InquiryRemarkDto
{
    public int Id { get; init; }
    public string Remark { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
}

/// <summary>An inquiry as returned by the API.</summary>
public class InquiryDto
{
    public int Id { get; init; }

    /// <summary>"INQ-0007".</summary>
    public string InquiryNumber { get; init; } = string.Empty;

    public string ClientName { get; init; } = string.Empty;
    public string? ContactPerson { get; init; }
    public string Area { get; init; } = string.Empty;
    public string PhoneNumber { get; init; } = string.Empty;
    public string? EmailAddress { get; init; }
    public DateOnly InquiryDate { get; init; }
    public InquirySource Source { get; init; }
    public string SourceLabel { get; init; } = string.Empty;
    public InquiryStatus Status { get; init; }
    public string StatusLabel { get; init; } = string.Empty;

    /// <summary>In the order of <see cref="InquiryServiceType"/>.</summary>
    public IReadOnlyList<InquiryServiceType> Services { get; init; } = [];

    public string? OtherServiceDetails { get; init; }
    public string? Requirement { get; init; }
    public decimal? QuotedAmount { get; init; }
    public DateOnly? NextFollowUpDate { get; init; }

    /// <summary>Open inquiry whose next follow-up date is today or earlier.</summary>
    public bool IsFollowUpDue { get; init; }

    /// <summary>Newest first.</summary>
    public IReadOnlyList<InquiryRemarkDto> Remarks { get; init; } = [];

    public int? ConvertedClientId { get; init; }

    /// <summary>Null if the client has since been deleted.</summary>
    public string? ConvertedClientName { get; init; }
    public DateTime? ConvertedAt { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
}

/// <summary>Counts for the inquiry list header.</summary>
public class InquirySummaryDto
{
    public int Total { get; init; }

    /// <summary>New + FollowUp + QuotationSent + Confirmed.</summary>
    public int Open { get; init; }
    public int FollowUpsDue { get; init; }
    public IReadOnlyDictionary<InquiryStatus, int> ByStatus { get; init; } = new Dictionary<InquiryStatus, int>();
}

public enum InquirySortBy
{
    InquiryDate,
    Name,
    NextFollowUp,
    CreatedAt
}

/// <summary>Query string of <c>GET /api/inquiries</c>.</summary>
public class InquiryQueryParameters : IValidatableObject
{
    /// <summary>Matches party name, contact person, area, email, phone or inquiry number (INQ-0007).</summary>
    [StringLength(100)]
    public string? Search { get; set; }

    public InquiryStatus? Status { get; set; }

    /// <summary>Only open inquiries (New, FollowUp, QuotationSent, Confirmed). Ignored when Status is given.</summary>
    public bool? OpenOnly { get; set; }

    public InquiryServiceType? ServiceType { get; set; }
    public InquirySource? Source { get; set; }

    /// <summary>Only open inquiries whose next follow-up is today or earlier.</summary>
    public bool? FollowUpDue { get; set; }

    /// <summary>Inquiry date on or after (yyyy-MM-dd).</summary>
    public DateOnly? FromDate { get; set; }

    /// <summary>Inquiry date on or before (yyyy-MM-dd).</summary>
    public DateOnly? ToDate { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Page must be 1 or more.")]
    public int Page { get; set; } = 1;

    [Range(1, 100, ErrorMessage = "Page size must be between 1 and 100.")]
    public int PageSize { get; set; } = 10;

    public InquirySortBy SortBy { get; set; } = InquirySortBy.InquiryDate;
    public SortDirection SortDir { get; set; } = SortDirection.Desc;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (FromDate is { } from && ToDate is { } to && from > to)
            yield return new ValidationResult(ValidationMessages.DateRangeOrder, [nameof(FromDate)]);
    }
}
