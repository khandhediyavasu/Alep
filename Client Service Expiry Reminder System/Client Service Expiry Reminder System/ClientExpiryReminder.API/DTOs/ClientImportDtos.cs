namespace ClientExpiryReminder.API.DTOs;

public enum ClientImportOutcome
{
    /// <summary>Not in the system yet: added (or, in a preview, would be added).</summary>
    New,
    /// <summary>Already in the system, or repeated in the file: skipped.</summary>
    Duplicate,
    /// <summary>Something in the row is missing or wrong: skipped.</summary>
    Invalid
}

/// <summary>What happens to one row of an imported file.</summary>
public class ClientImportRowDto
{
    /// <summary>Row number as shown in Excel.</summary>
    public int RowNumber { get; init; }
    public string ClientName { get; init; } = string.Empty;
    public string Area { get; init; } = string.Empty;
    public ClientImportOutcome Outcome { get; init; }

    /// <summary>Why the row is skipped; null for new clients.</summary>
    public string? Reason { get; init; }
}

/// <summary>Result of <c>POST /api/clients/import</c>.</summary>
public class ClientImportResultDto
{
    /// <summary>True when nothing was saved.</summary>
    public bool Preview { get; init; }
    public int NewCount { get; init; }
    public int DuplicateCount { get; init; }
    public int InvalidCount { get; init; }

    /// <summary>New clients with a service that is "Expiring Soon", so automatic reminders to them can start straight away.</summary>
    public int ExpiringSoonCount { get; init; }

    /// <summary>Every row of the file, in file order.</summary>
    public IReadOnlyList<ClientImportRowDto> Rows { get; init; } = [];
}
