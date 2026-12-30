namespace ClientExpiryReminder.API.Models;

/// <summary>
/// A festival or New Year email to clients and inquiries: the wording, the look, and (optionally) the date it goes out by
/// itself. <see cref="Subject"/>, <see cref="Heading"/> and <see cref="Message"/> may contain <c>{client}</c>
/// and <c>{year}</c>, filled in for each email.
/// </summary>
public class Greeting : IHasCreatedAt, IHasUpdatedAt
{
    public int Id { get; set; }

    /// <summary>What the greeting is called in the app, e.g. "New Year". Not shown to clients.</summary>
    public string Name { get; set; } = string.Empty;

    public string Subject { get; set; } = string.Empty;

    /// <summary>The large text in the coloured banner.</summary>
    public string Heading { get; set; } = string.Empty;

    /// <summary>Text with formatting marks such as **bold** (see GreetingFormatter); a blank line starts a new paragraph.</summary>
    public string Message { get; set; } = string.Empty;

    public GreetingTheme Theme { get; set; } = GreetingTheme.Festival;

    /// <summary>The day of the festival. Required for automatic sending.</summary>
    public DateOnly? GreetingDate { get; set; }

    /// <summary>True for fixed dates (1 January); false for dates that move every year (Diwali).</summary>
    public bool RepeatsYearly { get; set; }

    /// <summary>Send to every active client and open inquiry on the date, at the reminder run time.</summary>
    public bool AutoSend { get; set; }

    /// <summary>
    /// The last date the automatic send was queued. A concurrency token, so two running servers cannot
    /// both queue the same day.
    /// </summary>
    public DateOnly? LastAutoSentOn { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>False = soft-deleted.</summary>
    public bool IsActive { get; set; } = true;
}

/// <summary>The colours of a greeting's banner.</summary>
public enum GreetingTheme
{
    /// <summary>Midnight blue and gold.</summary>
    NewYear,
    /// <summary>Maroon and orange.</summary>
    Festival,
    /// <summary>Green, for environment and national days.</summary>
    Nature,
    /// <summary>Plain, light background.</summary>
    Simple
}
