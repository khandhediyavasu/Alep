using System.Net;
using System.Text;
using ClientExpiryReminder.API.Models;

namespace ClientExpiryReminder.API.Helpers;

/// <summary>
/// The thank-you letter emailed to a new inquirer: GPCB permission consultancy and the documents needed
/// for a new application. The company header is added by <see cref="EmailLayout"/>; the letter ends with
/// its own signature and address, so it is sent without the layout's footer.
/// </summary>
public static class InquiryThankYouTemplate
{
    public const string Subject =
        "Thank You for Your Inquiry – GPCB Permission Consultancy | ALEP Environmental Services";

    /// <summary>Documents required for a new application, in order.</summary>
    public static readonly IReadOnlyList<string> Documents =
    [
        "Company Google Location",
        "Name of Product & Raw Material with Quantity",
        "Manufacturing Process",
        "Source of Water and Number of Employees",
        "Land Possession Document (7/12 Certificate / Index Copy / Rent Agreement* / Lease Deed / GIDC Plot Allotment Letter)",
        "Copy of N.A. Document (Not applicable if unit is in GIDC)",
        "Zoning Certificate from Urban Body (Not applicable if unit is in GIDC)",
        "MSME Certificate",
        "C.A. Certificate",
        "Company Name, PAN Card with Company Address",
        "Plan Layout (Factory Layout and Site Plan) in Softcopy",
        "Partnership Deed / Memorandum of Association / Articles of Association",
        "Email ID and Mobile Number for Registration"
    ];

    private const string Note = "*Rent Agreement must be for a minimum period of 7 years.";

    private const string SignatureName = "Zalak Savaliya";
    private static readonly string[] SignaturePhones = ["+91 95121 12179", "+91 95121 12104"];
    private const string Firm = "ALEP MANAGEMENT LLP";
    private const string Website = "www.alepmanagement.com";
    private const string WebsiteUrl = "https://www.alepmanagement.com";
    private static readonly string[] FirmAddress =
    [
        "1316, Fortune Business Hub, Nr. Science City, Science City Road,",
        "Sola, Ahmedabad-380060, Gujarat | Mob-9512112179"
    ];
    private const string FirmEmail = "technical@alepmanagement.com";

    private const string Green = "#2e8b3c";

    /// <summary>"Dear Mr. Shah," when a contact person is known, otherwise "Dear Sir/Madam,".</summary>
    public static string Greeting(string? contactPerson) =>
        string.IsNullOrWhiteSpace(contactPerson) ? "Dear Sir/Madam," : $"Dear {contactPerson.Trim()},";

    public static NotificationContent Build(Inquiry inquiry) =>
        new(Subject, Text(inquiry.ContactPerson), Html(inquiry.ContactPerson));

    private static string Text(string? contactPerson)
    {
        var sb = new StringBuilder();
        sb.Append(Greeting(contactPerson)).Append("\n\n");
        sb.Append("Thank you for your inquiry regarding consultancy services of ALEP Environmental Services for obtaining GPCB Permission.\n\n");
        sb.Append("We would be pleased to assist you in obtaining the necessary permission from the Gujarat Pollution Control Board (GPCB) in a smooth and timely manner.\n\n");
        sb.Append("To proceed further and prepare your application, kindly share the following documents:\n\n");
        sb.Append("Documents Required for New Application:\n");
        for (var i = 0; i < Documents.Count; i++)
            sb.Append(i + 1).Append(". ").Append(Documents[i]).Append('\n');
        sb.Append("\nNote: ").Append(Note).Append("\n\n");
        sb.Append("Upon receipt of the above documents, we will review them and share the further process, timeline, and our professional fees quotation with you.\n\n");
        sb.Append("Please feel free to contact us for any clarification. We look forward to working with you.\n\n");
        sb.Append("Thanking You,\nWarm Regards,\n").Append(SignatureName).Append('\n');
        foreach (var phone in SignaturePhones)
            sb.Append(phone).Append('\n');
        sb.Append('\n').Append(Firm).Append(" | ").Append(Website).Append('\n');
        foreach (var line in FirmAddress)
            sb.Append(line).Append('\n');
        sb.Append(FirmEmail);
        return sb.ToString();
    }

    private static string Html(string? contactPerson)
    {
        var documents = string.Concat(Documents.Select(d => $"<li style=\"margin:0 0 4px\">{Encode(d)}</li>"));
        var phones = string.Join("<br>", SignaturePhones.Select(Encode));
        var address = string.Join("<br>", FirmAddress.Select(Encode));

        return $"""
            <p style="margin:0 0 14px">{Encode(Greeting(contactPerson))}</p>
            <p style="margin:0 0 14px">Thank you for your inquiry regarding consultancy services of <b>ALEP Environmental Services</b> for obtaining GPCB Permission.</p>
            <p style="margin:0 0 14px">We would be pleased to assist you in obtaining the necessary permission from the Gujarat Pollution Control Board (GPCB) in a smooth and timely manner.</p>
            <p style="margin:0 0 14px">To proceed further and prepare your application, kindly share the following documents:</p>
            <p style="margin:0 0 6px;font-weight:700;color:{Green}">Documents Required for New Application:</p>
            <ol style="margin:0 0 14px;padding-left:22px">{documents}</ol>
            <p style="margin:0 0 14px"><b>Note:</b> <i>{Encode(Note)}</i></p>
            <p style="margin:0 0 14px">Upon receipt of the above documents, we will review them and share the further process, timeline, and our professional fees quotation with you.</p>
            <p style="margin:0 0 14px">Please feel free to contact us for any clarification. We look forward to working with you.</p>
            <p style="margin:0 0 14px">Thanking You,<br>Warm Regards,<br><b>{Encode(SignatureName)}</b><br>{phones}</p>
            <p style="margin:0;font-size:13px;color:#4b5563"><b>{Encode(Firm)}</b> | <a href="{WebsiteUrl}" style="color:{Green}">{Encode(Website)}</a><br>{address}<br><a href="mailto:{FirmEmail}" style="color:{Green}">{Encode(FirmEmail)}</a></p>
            """;
    }

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}
