namespace ClientExpiryReminder.API.Helpers;

/// <summary>
/// The company sending the reminders ("Company" section). Shown in the header and footer of every email.
/// </summary>
public class CompanyOptions
{
    public const string SectionName = "Company";

    public string Name { get; set; } = "ALEP Environmental Services";

    /// <summary>GST identification number; omitted from emails when empty.</summary>
    public string? Gstin { get; set; }

    /// <summary>Postal address, one entry per line. Set in appsettings.json only: the configuration binder
    /// adds to a default list rather than replacing it, so a default here would print the address twice.</summary>
    public string[] AddressLines { get; set; } = [];

    /// <summary>Logo embedded in emails, relative to the application folder. Skipped when the file is missing.</summary>
    public string LogoPath { get; set; } = "Assets/company-logo.png";
}
