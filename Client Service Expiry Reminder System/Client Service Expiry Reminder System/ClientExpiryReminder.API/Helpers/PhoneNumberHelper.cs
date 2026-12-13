using System.Text.RegularExpressions;

namespace ClientExpiryReminder.API.Helpers;

/// <summary>
/// Indian mobile number handling. Numbers are stored as exactly 10 digits starting with 6-9.
/// Accepted input forms: <c>9876543210</c>, <c>98765 43210</c>, <c>+91 98765 43210</c>,
/// <c>+91-9876543210</c>, <c>919876543210</c>, <c>09876543210</c>, <c>(98765) 43210</c>.
/// </summary>
public static partial class PhoneNumberHelper
{
    [GeneratedRegex(@"^[6-9]\d{9}$")]
    private static partial Regex NormalisedMobile();

    // Digits plus common separators, with an optional leading "+".
    [GeneratedRegex(@"^\+?[\d\s\-().]+$")]
    private static partial Regex AllowedCharacters();

    /// <summary>Normalises a user-entered number to 10 digits. Returns false if it is not a valid Indian mobile.</summary>
    public static bool TryNormalize(string? input, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(input))
            return false;

        var trimmed = input.Trim();
        if (!AllowedCharacters().IsMatch(trimmed))
            return false;

        var digits = DigitsOnly(trimmed);
        if (digits.Length == 12 && digits.StartsWith("91", StringComparison.Ordinal))
            digits = digits[2..];
        else if (digits.Length == 11 && digits[0] == '0')
            digits = digits[1..];
        else if (trimmed.StartsWith('+'))
            return false; // "+" must be followed by country code 91

        if (!NormalisedMobile().IsMatch(digits))
            return false;

        normalized = digits;
        return true;
    }

    public static bool IsValid(string? input) => TryNormalize(input, out _);

    /// <summary>Normalises or throws; use only after validation has passed.</summary>
    public static string Normalize(string input) =>
        TryNormalize(input, out var normalized)
            ? normalized
            : throw BusinessValidationException.ForField("phoneNumber", ValidationMessages.InvalidMobile);

    /// <summary>
    /// For partial phone searches: keeps digits only and drops a leading 91 / 0 prefix when the
    /// result is longer than a mobile number.
    /// </summary>
    public static string ToSearchDigits(string? input)
    {
        var digits = DigitsOnly(input);
        if (digits.Length == 12 && digits.StartsWith("91", StringComparison.Ordinal))
            return digits[2..];
        if (digits.Length == 11 && digits[0] == '0')
            return digits[1..];
        return digits;
    }

    /// <summary>Display form of a stored number: "9876543210" → "+91 98765 43210" (other values unchanged).</summary>
    public static string Format(string? stored) =>
        stored is { Length: 10 } && stored.All(char.IsAsciiDigit) ? $"+91 {stored[..5]} {stored[5..]}" : stored ?? string.Empty;

    public static string DigitsOnly(string? input) =>
        string.IsNullOrEmpty(input) ? string.Empty : new string(input.Where(char.IsAsciiDigit).ToArray());
}
