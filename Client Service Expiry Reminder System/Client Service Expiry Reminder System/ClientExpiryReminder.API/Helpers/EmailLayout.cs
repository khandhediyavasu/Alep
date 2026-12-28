using System.Net;
using System.Text;

namespace ClientExpiryReminder.API.Helpers;

/// <summary>
/// Puts the company's branding around every email: a header with the logo and name, and a footer with
/// the address and GSTIN. The plain-text part gets the same details as a signature.
/// </summary>
public static class EmailLayout
{
    /// <summary>Content-ID of the embedded logo, referenced as <c>cid:company-logo</c>.</summary>
    public const string LogoContentId = "company-logo";

    private const string Green = "#2e8b3c";
    private const string DarkGreen = "#2f5d34";

    public static string WrapText(string textBody, CompanyOptions company, bool includeFooter = true)
    {
        if (!includeFooter)
            return textBody.TrimEnd();

        var sb = new StringBuilder(textBody.TrimEnd());
        sb.Append("\n\n--\n").Append(company.Name);
        foreach (var line in company.AddressLines.Where(l => !string.IsNullOrWhiteSpace(l)))
            sb.Append('\n').Append(line.Trim());
        if (!string.IsNullOrWhiteSpace(company.Gstin))
            sb.Append("\nGSTIN: ").Append(company.Gstin.Trim());
        return sb.ToString();
    }

    /// <param name="htmlBody">The message's HTML, or null to use the plain text (line breaks kept).</param>
    /// <param name="hasLogo">True when the logo is embedded with <see cref="LogoContentId"/>.</param>
    /// <param name="includeFooter">False when the message already ends with its own address block.</param>
    public static string WrapHtml(
        string? htmlBody, string textBody, CompanyOptions company, bool hasLogo, bool includeFooter = true)
    {
        var content = htmlBody
                      ?? $"<p>{Encode(textBody).Replace("\r\n", "\n").Replace("\n\n", "</p><p>").Replace("\n", "<br>")}</p>";
        var name = Encode(company.Name);
        var logo = hasLogo
            ? $"""<img src="cid:{LogoContentId}" width="54" height="32" alt="" style="display:block;border:0;width:54px;height:32px">"""
            : "";
        var address = string.Join("<br>",
            company.AddressLines.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => Encode(l.Trim())));
        var gstin = string.IsNullOrWhiteSpace(company.Gstin)
            ? ""
            : $"""<br><span style="color:#374151;font-weight:600">GSTIN: {Encode(company.Gstin.Trim())}</span>""";

        var footer = !includeFooter
            ? ""
            : $"""
                  <tr>
                    <td style="padding:16px 24px;background:#f7faf6;border-top:1px solid #e3e8e1;font-size:12px;line-height:1.6;color:#6b7280">
                      <b style="color:{DarkGreen};font-size:13px">{name}</b><br>
                      {address}{gstin}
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
