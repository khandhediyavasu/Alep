using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using ClientExpiryReminder.API.Models;

namespace ClientExpiryReminder.API.Helpers;

/// <summary>
/// Turns a <see cref="Greeting"/> into an email: a coloured banner with the heading, then the message.
/// The company header and footer are added by <see cref="EmailLayout"/>.
/// </summary>
public static partial class GreetingTemplate
{
    public const string ClientPlaceholder = "{client}";
    public const string YearPlaceholder = "{year}";

    private sealed record Look(string Background, string Gradient, string HeadingColor);

    /// <summary>The New Year greeting that is ready to use from the start. Automatic sending is off.</summary>
    public static Greeting NewYear(DateOnly today) => new()
    {
        Name = "New Year",
        Subject = "Happy New Year {year} from ALEP Environmental Services",
        Heading = "Happy New Year {year}",
        Message =
            "Dear {client},\n\n" +
            "Thank you for connecting with ALEP Environmental Services. We value your trust and the opportunity to be of service.\n\n" +
            "As {year} begins, we wish you, your team and your families good health, happiness and continued success.\n\n" +
            "We look forward to working with you in the year ahead.\n\n" +
            "Warm regards,\nALEP Environmental Services",
        Theme = GreetingTheme.NewYear,
        GreetingDate = new DateOnly(today.Year + 1, 1, 1),
        RepeatsYearly = true,
        AutoSend = false
    };

    public static NotificationContent Build(Greeting greeting, string clientName, DateOnly today)
    {
        var year = GreetingSchedule.YearFor(greeting.GreetingDate, greeting.RepeatsYearly, today)
            .ToString(CultureInfo.InvariantCulture);
        // One pass, so a client name that happens to contain "{year}" is left alone.
        string Fill(string text) => Placeholder().Replace(text, m => m.Value switch
        {
            ClientPlaceholder => clientName,
            YearPlaceholder => year,
            _ => m.Value
        });

        var subject = Fill(greeting.Subject);
        var heading = Fill(greeting.Heading);
        var message = Fill(greeting.Message).Replace("\r\n", "\n").Trim();
        return new NotificationContent(subject, $"{heading}\n\n{message}", Html(greeting.Theme, heading, message));
    }

    /// <summary>Placeholders that would reach clients as they are, e.g. "{name}".</summary>
    public static IReadOnlyList<string> UnknownPlaceholders(string? text) =>
        Placeholder().Matches(text ?? string.Empty)
            .Select(m => m.Value)
            .Where(p => p is not (ClientPlaceholder or YearPlaceholder))
            .Distinct()
            .ToList();

    private static string Html(GreetingTheme theme, string heading, string message)
    {
        var look = LookOf(theme);
        var paragraphs = string.Concat(BlankLines().Split(message)
            .Select(p => $"""<p style="margin:0 0 14px">{Encode(p).Replace("\n", "<br>")}</p>"""));

        // The solid background colour is for email apps that ignore gradients (Outlook on Windows).
        return $"""
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="margin:0 0 22px">
              <tr>
                <td align="center" bgcolor="{look.Background}" style="background-color:{look.Background};background-image:{look.Gradient};border-radius:10px;padding:36px 20px">
                  <div style="font-family:Georgia,'Times New Roman',serif;font-size:30px;line-height:1.25;font-weight:700;color:{look.HeadingColor}">{Encode(heading)}</div>
                </td>
              </tr>
            </table>
            {paragraphs}
            """;
    }

    private static Look LookOf(GreetingTheme theme) => theme switch
    {
        GreetingTheme.NewYear => new("#14213d", "linear-gradient(135deg,#0b132b 0%,#1c2f5c 60%,#3a2f6b 100%)", "#ffd977"),
        GreetingTheme.Festival => new("#8a1c1c", "linear-gradient(135deg,#7a1420 0%,#b5391c 60%,#d9731a 100%)", "#fff3d6"),
        GreetingTheme.Nature => new("#256b32", "linear-gradient(135deg,#1f5a2b 0%,#2e8b3c 70%,#5aa84a 100%)", "#ffffff"),
        _ => new("#f1f7f0", "none", "#2f5d34")
    };

    private static string Encode(string value) => WebUtility.HtmlEncode(value);

    [GeneratedRegex(@"\{[^{}\r\n]*\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"\n\s*\n")]
    private static partial Regex BlankLines();
}
