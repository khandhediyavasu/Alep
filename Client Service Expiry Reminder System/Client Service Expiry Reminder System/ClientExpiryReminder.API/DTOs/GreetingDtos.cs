using System.ComponentModel.DataAnnotations;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;

namespace ClientExpiryReminder.API.DTOs;

/// <summary>Create / update a greeting. The text may contain {client} and {year}.</summary>
public class GreetingSaveRequest : IValidatableObject
{
    [Required(ErrorMessage = "Name is required.")]
    [StringLength(100, ErrorMessage = "Name must be at most 100 characters.")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Subject is required.")]
    [StringLength(200, ErrorMessage = "Subject must be at most 200 characters.")]
    public string Subject { get; set; } = string.Empty;

    [Required(ErrorMessage = "Heading is required.")]
    [StringLength(150, ErrorMessage = "Heading must be at most 150 characters.")]
    public string Heading { get; set; } = string.Empty;

    [Required(ErrorMessage = "Message is required.")]
    [StringLength(4000, ErrorMessage = "Message must be at most 4000 characters.")]
    public string Message { get; set; } = string.Empty;

    [EnumDataType(typeof(GreetingTheme), ErrorMessage = "Choose a design.")]
    public GreetingTheme Theme { get; set; } = GreetingTheme.Festival;

    public DateOnly? GreetingDate { get; set; }
    public bool RepeatsYearly { get; set; }
    public bool AutoSend { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (GreetingDate is { } date && !DateLimits.IsWithinLimits(date))
            yield return new ValidationResult(ValidationMessages.DateOutOfRange, [nameof(GreetingDate)]);
        if (AutoSend && GreetingDate is null)
            yield return new ValidationResult("Choose the date to send it on.", [nameof(GreetingDate)]);

        (string Field, string? Text)[] texts = [(nameof(Subject), Subject), (nameof(Heading), Heading), (nameof(Message), Message)];
        foreach (var (field, text) in texts)
        {
            if (GreetingTemplate.UnknownPlaceholders(text) is { Count: > 0 } unknown)
                yield return new ValidationResult(
                    $"{string.Join(", ", unknown)} is not known. Use {{client}} or {{year}}.", [field]);
        }
    }
}

public class GreetingDto
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Subject { get; init; } = string.Empty;
    public string Heading { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public GreetingTheme Theme { get; init; }
    public DateOnly? GreetingDate { get; init; }
    public bool RepeatsYearly { get; init; }
    public bool AutoSend { get; init; }

    /// <summary>The next day it falls on; null when it has no date or the date has passed.</summary>
    public DateOnly? NextDate { get; init; }

    /// <summary>"HH:mm": when an automatic greeting goes out on its date (the reminder run time).</summary>
    public string RunTime { get; init; } = string.Empty;

    /// <summary>When it last reached someone; null when never.</summary>
    public DateTime? LastSentAt { get; init; }
}

/// <summary>An active client or open inquiry (exactly one id is set) who can get the greeting, and what happened to it recently.</summary>
public class GreetingRecipientDto
{
    public int? ClientId { get; init; }
    public int? InquiryId { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Area { get; init; } = string.Empty;
    public string EmailAddress { get; init; } = string.Empty;

    /// <summary>For an inquiry: who else has this address. Automatic sending leaves the inquiry out then.</summary>
    public string? SameEmailAs { get; init; }

    /// <summary>The latest email of this greeting in the last 60 days; null when there is none.</summary>
    public DeliveryStatus? Status { get; init; }
    public DateTime? StatusAt { get; init; }
    public string? ErrorMessage { get; init; }
}

public sealed record GreetingPreviewDto(string Subject, string Html);

public class GreetingSendRequest : IValidatableObject
{
    [Required]
    public List<int> ClientIds { get; set; } = [];

    [Required]
    public List<int> InquiryIds { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (ClientIds.Count + InquiryIds.Count == 0)
            yield return new ValidationResult("Choose at least one client or inquiry.", [nameof(ClientIds)]);
    }
}

/// <summary>How many emails were queued; they are sent one by one in the background.</summary>
/// <param name="Queued">Number of emails.</param>
/// <param name="TestMode">True when the server saves emails as files instead of delivering them.</param>
public sealed record GreetingSendResultDto(int Queued, bool TestMode);

public class GreetingTestRequest
{
    [Required(ErrorMessage = "Enter an email address.")]
    [EmailAddress(ErrorMessage = ValidationMessages.InvalidEmail)]
    [StringLength(256, ErrorMessage = ValidationMessages.InvalidEmail)]
    public string EmailAddress { get; set; } = string.Empty;
}
