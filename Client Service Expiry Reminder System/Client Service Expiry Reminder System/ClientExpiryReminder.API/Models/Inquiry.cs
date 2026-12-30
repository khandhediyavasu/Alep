namespace ClientExpiryReminder.API.Models;

/// <summary>
/// A prospective client asking about services. Kept apart from <see cref="Client"/>: an inquiry gets no reminders and
/// needs no service dates. Once the work is confirmed it is converted into a client (<see cref="ConvertedClientId"/>).
/// </summary>
public class Inquiry : IHasCreatedAt, IHasUpdatedAt
{
    public int Id { get; set; }

    /// <summary>Company / party name (becomes the client name on conversion).</summary>
    public string ClientName { get; set; } = string.Empty;

    /// <summary>The person we spoke to, if different from the company.</summary>
    public string? ContactPerson { get; set; }

    public string Area { get; set; } = string.Empty;

    /// <summary>Normalised 10-digit Indian mobile number (no +91 / leading 0).</summary>
    public string PhoneNumber { get; set; } = string.Empty;

    /// <summary>Optional: many inquiries come by phone or walk-in.</summary>
    public string? EmailAddress { get; set; }

    /// <summary>The day the inquiry came in.</summary>
    public DateOnly InquiryDate { get; set; }

    public InquirySource Source { get; set; } = InquirySource.PhoneCall;

    public InquiryStatus Status { get; set; } = InquiryStatus.New;

    /// <summary>The services asked about (at least one).</summary>
    public ICollection<InquiryRequestedService> Services { get; set; } = new List<InquiryRequestedService>();

    /// <summary>What "Other" means for this inquiry, e.g. "Fire NOC, Factory licence".</summary>
    public string? OtherServiceDetails { get; set; }

    /// <summary>What the party needs, in their words: capacity, location, deadline, etc.</summary>
    public string? Requirement { get; set; }

    /// <summary>When to call them back. Due follow-ups are highlighted in the list.</summary>
    public DateOnly? NextFollowUpDate { get; set; }

    /// <summary>Follow-up notes, newest first when shown.</summary>
    public ICollection<InquiryRemark> Remarks { get; set; } = new List<InquiryRemark>();

    /// <summary>Set when the inquiry is converted: the client created from it.</summary>
    public int? ConvertedClientId { get; set; }
    public Client? ConvertedClient { get; set; }
    public DateTime? ConvertedAt { get; set; }

    /// <summary>
    /// When the thank-you letter (documents required) was last emailed to the inquirer. The automatic send
    /// on a new inquiry happens only while this is null.
    /// </summary>
    public DateTime? ThankYouEmailSentAt { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>False = soft-deleted.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>"INQ-0007": the number shown to users.</summary>
    public static string FormatNumber(int id) => $"INQ-{id:D4}";

    /// <summary>New, in follow-up, quotation sent or confirmed: still to be won or lost.</summary>
    public static bool IsOpen(InquiryStatus status) =>
        status is InquiryStatus.New or InquiryStatus.FollowUp or InquiryStatus.QuotationSent or InquiryStatus.Confirmed;
}

/// <summary>One service an inquiry asks about.</summary>
public class InquiryRequestedService
{
    public int InquiryId { get; set; }
    public Inquiry Inquiry { get; set; } = null!;
    public InquiryServiceType ServiceType { get; set; }
}

/// <summary>A follow-up note on an inquiry ("Called, asked for quotation by Monday").</summary>
public class InquiryRemark : IHasCreatedAt
{
    public int Id { get; set; }
    public int InquiryId { get; set; }
    public Inquiry Inquiry { get; set; } = null!;
    public string Remark { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

/// <summary>The services a party can ask about.</summary>
public enum InquiryServiceType
{
    /// <summary>Consent to Establish.</summary>
    CTE,
    /// <summary>Consolidated Consent and Authorisation.</summary>
    CCA,
    /// <summary>Extended Producer Responsibility.</summary>
    EPR,
    /// <summary>Central Ground Water Authority NOC.</summary>
    CGWA,
    /// <summary>Environmental Clearance for mining.</summary>
    ECMining,
    /// <summary>Environmental Clearance for construction.</summary>
    ECConstruction,
    /// <summary>Effluent Treatment Plant.</summary>
    ETP,
    /// <summary>Sewage Treatment Plant.</summary>
    STP,
    /// <summary>Anything else; described in <see cref="Inquiry.OtherServiceDetails"/>.</summary>
    Other
}

/// <summary>How the inquiry reached us.</summary>
public enum InquirySource
{
    PhoneCall,
    WalkIn,
    Email,
    WhatsApp,
    Reference,
    Website,
    Other
}

public enum InquiryStatus
{
    /// <summary>Just received, not followed up yet.</summary>
    New,
    /// <summary>In discussion: calls, visits, documents.</summary>
    FollowUp,
    QuotationSent,
    /// <summary>The party said yes: ready to convert into a client.</summary>
    Confirmed,
    /// <summary>Converted into a client (set only by conversion).</summary>
    Converted,
    /// <summary>Not interested / went elsewhere.</summary>
    Lost
}
