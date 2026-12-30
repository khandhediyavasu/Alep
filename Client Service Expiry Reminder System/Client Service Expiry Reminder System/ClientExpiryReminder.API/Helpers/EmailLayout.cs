using System.Net;

namespace ClientExpiryReminder.API.Helpers;

/// <summary>
/// Puts the company's branding around every email: a header with the logo and name, and the firm's
/// contact details as footer. The plain-text part gets the same footer.
/// </summary>
public static class EmailLayout
{
    /// <summary>Content-ID of the embedded logo, referenced as <c>cid:company-logo</c>.</summary>
    public const string LogoContentId = "company-logo";

    private const string Green = "#2e8b3c";
    private const string DarkGreen = "#2f5d34";

    private const string Firm = "ALEP MANAGEMENT LLP";
    private const string Website = "www.alepmanagement.com";
    private static readonly string[] FirmAddress =
    [
        "1316, Fortune Business Hub, Nr. Science City, Science City Road,",
        "Sola, Ahmedabad-380060, Gujarat"
    ];
    private const string FirmEmail = "technical@alepmanagement.com";
    private static readonly string[] FirmPhones = ["+91 95121 12179", "+91 95121 12104"];

    /// <summary>The message followed by the footer.</summary>
    public static string WrapText(string textBody) =>
        string.Join('\n', [textBody.TrimEnd(), "", "--", $"{Firm} | {Website}", .. FirmAddress, FirmEmail, "", .. FirmPhones]);

    /// <param name="htmlBody">The message's HTML, or null to use the plain text (line breaks kept).</param>
    /// <param name="hasLogo">True when the logo is embedded with <see cref="LogoContentId"/>.</param>
    public static string WrapHtml(
        string? htmlBody, string textBody, CompanyOptions company, bool hasLogo)
    {
        var content = htmlBody
                      ?? $"<p>{Encode(textBody).Replace("\r\n", "\n").Replace("\n\n", "</p><p>").Replace("\n", "<br>")}</p>";
        var name = Encode(company.Name);
        var logo = hasLogo
            ? $"""<img src="cid:{LogoContentId}" width="54" height="32" alt="" style="display:block;border:0;width:54px;height:32px">"""
            : "";
        var address = string.Join("<br>", FirmAddress.Select(Encode));
        var phones = string.Join("<br>", FirmPhones.Select(Encode));
        var footer = $"""
                  <tr>
                    <td style="padding:16px 24px;background:#f7faf6;border-top:1px solid #e3e8e1;font-size:12px;line-height:1.6;color:#6b7280">
                      <b style="color:{DarkGreen};font-size:13px">{Encode(Firm)}</b> | <a href="https://{Website}" style="color:{Green}">{Website}</a><br>
                      {address}<br>
                      <a href="mailto:{FirmEmail}" style="color:{Green}">{FirmEmail}</a><br><br>
                      {phones}
                    </td>
                  </tr>
            """;

        // Table layout and inline styles: what email apps (Gmail, Outlook) display reliably.
        return $"""
            <!DOCTYPE html>
            <html>
            <head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"></head>
            <body style="margin:0;padding:0;background:#f3f5f2">
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background:#f3f5f2;padding:24px 12px">
              <tr><td align="center">
                <table role="presentation" width="100%" cellpadding="0" cellspacing="0"
                       style="max-width:600px;background:#ffffff;border-radius:12px;overflow:hidden;border:1px solid #e3e8e1;font-family:Segoe UI,Arial,sans-serif;color:#1f2937">
                  <tr>
                    <td style="padding:18px 24px;border-bottom:3px solid {Green}">
                      <table role="presentation" cellpadding="0" cellspacing="0"><tr>
                        <td style="padding-right:{(hasLogo ? 12 : 0)}px;vertical-align:middle">{logo}</td>
                        <td style="vertical-align:middle;font-size:18px;font-weight:700;letter-spacing:0.5px;color:{DarkGreen}">{name.ToUpperInvariant()}</td>
                      </tr></table>
                    </td>
                  </tr>
                  <tr>
                    <td style="padding:24px;font-size:15px;line-height:1.55">
                      {content}
                    </td>
                  </tr>
                {footer}
                </table>
              </td></tr>
            </table>
            </body>
            </html>
            """;
    }

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}
