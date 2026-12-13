using ClientExpiryReminder.API.Helpers;

namespace ClientExpiryReminder.Tests.Helpers;

public class PhoneNumberHelperTests
{
    [Theory]
    [InlineData("9876543210", "9876543210")]
    [InlineData("6000000000", "6000000000")]
    [InlineData("98765 43210", "9876543210")]
    [InlineData("+91 98765 43210", "9876543210")]
    [InlineData("+91-9876543210", "9876543210")]
    [InlineData("+919876543210", "9876543210")]
    [InlineData("919876543210", "9876543210")]
    [InlineData("09876543210", "9876543210")]
    [InlineData("(98765) 43210", "9876543210")]
    [InlineData("  9876543210  ", "9876543210")]
    [InlineData("9198765432", "9198765432")] // a 10-digit number that happens to start with 91
    public void TryNormalize_accepts_valid_indian_mobiles(string input, string expected)
    {
        Assert.True(PhoneNumberHelper.TryNormalize(input, out var normalized));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("5876543210")]        // must start with 6-9
    [InlineData("1234567890")]
    [InlineData("987654321")]         // 9 digits
    [InlineData("98765432101")]       // 11 digits without leading 0
    [InlineData("+1 9876543210")]     // non-Indian country code
    [InlineData("+9876543210")]       // "+" without 91
    [InlineData("98765abcde")]
    [InlineData("9876543210 ext 2")]
    [InlineData("2658 1234")]         // landline without STD code
    public void TryNormalize_rejects_invalid_numbers(string? input)
    {
        Assert.False(PhoneNumberHelper.TryNormalize(input, out var normalized));
        Assert.Equal(string.Empty, normalized);
    }

    [Theory]
    [InlineData("98765", "98765")]
    [InlineData("+91 98765 43210", "9876543210")]
    [InlineData("09876543210", "9876543210")]
    [InlineData("43-210", "43210")]
    public void ToSearchDigits_strips_formatting_and_prefixes(string input, string expected) =>
        Assert.Equal(expected, PhoneNumberHelper.ToSearchDigits(input));
}
