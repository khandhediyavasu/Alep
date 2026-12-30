using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace ClientExpiryReminder.API.Helpers;

/// <summary>User-facing validation messages, shared by attributes, services and tests.</summary>
public static class ValidationMessages
{
    public const string InvalidMobile = "Enter a valid 10-digit Indian mobile number (starting with 6, 7, 8 or 9).";
    public const string InvalidEmail = "Enter a valid email address.";
    public const string InvalidAccountStatus = "Choose Active, Enquiry, On hold or Inactive.";
    public const string AtLeastOneService = "Enter at least one service expiry date (CTE, CCA, CGWA or another service).";
    public const string InvalidDate = "Enter a valid date in yyyy-MM-dd format.";
    public const string DateOutOfRange = "Date must be between 01-01-2000 and 31-12-2099.";
    public const string DateRangeOrder = "'From' date must be on or before 'To' date.";
}

/// <summary>Checks shared by request validation and start-up code.</summary>
public static partial class ValidationRules
{
    public const string EmailPattern = @"^\s*[^@\s]+@[^@\s]+\.[^@\s]{2,}\s*$";

    public static bool IsEmail(string value) => EmailRegex().IsMatch(value);

    [GeneratedRegex(EmailPattern)]
    private static partial Regex EmailRegex();
}

/// <summary>Earliest and latest expiry dates accepted (matches the database CHECK constraints).</summary>
public static class DateLimits
{
    public static readonly DateOnly MinExpiryDate = new(2000, 1, 1);
    public static readonly DateOnly MaxExpiryDate = new(2099, 12, 31);

    public static bool IsWithinLimits(DateOnly date) => date >= MinExpiryDate && date <= MaxExpiryDate;
}

/// <summary>Validates an Indian mobile number in any accepted input form (see <see cref="PhoneNumberHelper"/>).</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class IndianMobileAttribute : ValidationAttribute
{
    public IndianMobileAttribute() : base(ValidationMessages.InvalidMobile) { }

    // Null/empty is left to [Required].
    public override bool IsValid(object? value) =>
        value is null || (value is string s && (string.IsNullOrWhiteSpace(s) || PhoneNumberHelper.IsValid(s)));
}
