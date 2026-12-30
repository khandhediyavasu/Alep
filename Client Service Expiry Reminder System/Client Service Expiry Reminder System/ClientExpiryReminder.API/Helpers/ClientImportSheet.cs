using System.Globalization;
using ClientExpiryReminder.API.DTOs;
using ClosedXML.Excel;

namespace ClientExpiryReminder.API.Helpers;

/// <summary>One row read from the file. <see cref="DateErrors"/> lists date cells that could not be understood.</summary>
public record ClientImportRow(int RowNumber, ClientSaveRequest Request, IReadOnlyList<string> DateErrors);

/// <summary>
/// Reads clients from an Excel workbook. The heading row may be anywhere in the first rows of a sheet and
/// the columns in any order; headings are recognised by their usual names (e.g. "Mobile No", "CCA Up to Valid").
/// </summary>
public static class ClientImportSheet
{
    public const int MaxRows = 2000;
    private const int HeadingSearchRows = 20;

    private enum Column { Name, Area, Phone, Email, GpcbId, Cte, Cca, Cgwa }

    private static readonly (Column Column, string Label)[] RequiredColumns =
    [
        (Column.Name, "Name of company"), (Column.Area, "Area"), (Column.Phone, "Mobile No"), (Column.Email, "Mail ID")
    ];

    // "compnay" is how the company's own sheet spells it.
    private static readonly HashSet<string> NameHeadings =
        ["name", "company", "client", "companyname", "clientname", "nameofcompany", "nameofcompnay", "nameofclient", "nameofthecompany"];

    private static readonly string[] DateFormats =
        ["d-M-yyyy", "d/M/yyyy", "d.M.yyyy", "yyyy-M-d", "d-MMM-yyyy", "d MMM yyyy", "d-MMMM-yyyy", "d MMMM yyyy"];

    public static List<ClientImportRow> Read(Stream file)
    {
        XLWorkbook workbook;
        try
        {
            workbook = new XLWorkbook(file);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // ClosedXML throws many exception types for files that are not (valid) workbooks.
            throw new BusinessValidationException("This file could not be read. Save it as an Excel workbook (.xlsx) and try again.");
        }

        using (workbook)
        {
            var (sheet, headingRow, columns) = FindHeadings(workbook);
            var lastRow = sheet.LastRowUsed()?.RowNumber() ?? headingRow;

            var rows = new List<ClientImportRow>();
            for (var number = headingRow + 1; number <= lastRow; number++)
            {
                if (columns.Values.All(c => Text(sheet.Cell(number, c)).Length == 0))
                    continue;
                if (rows.Count == MaxRows)
                    throw new BusinessValidationException($"The file has more than {MaxRows} clients. Split it into smaller files.");
                rows.Add(ReadRow(sheet, number, columns));
            }

            return rows.Count > 0 ? rows : throw new BusinessValidationException("The file has no clients below its heading row.");
        }
    }

    private static (IXLWorksheet Sheet, int Row, Dictionary<Column, int> Columns) FindHeadings(XLWorkbook workbook)
    {
        Dictionary<Column, int>? closest = null;
        foreach (var sheet in workbook.Worksheets.Where(s => s.Visibility == XLWorksheetVisibility.Visible))
        {
            var lastRow = Math.Min(sheet.LastRowUsed()?.RowNumber() ?? 0, HeadingSearchRows);
            for (var number = 1; number <= lastRow; number++)
            {
                var columns = new Dictionary<Column, int>();
                foreach (var cell in sheet.Row(number).CellsUsed())
                {
                    if (ToColumn(Text(cell)) is { } column)
                        columns.TryAdd(column, cell.Address.ColumnNumber);
                }
                if (Missing(columns).Count == 0)
                    return (sheet, number, columns);
                if (columns.Count > (closest?.Count ?? 0))
                    closest = columns;
            }
        }

        throw new BusinessValidationException(
            $"These columns were not found in the file: {string.Join(", ", Missing(closest ?? []))}. Check its heading row.");
    }

    private static List<string> Missing(Dictionary<Column, int> columns)
    {
        var missing = RequiredColumns.Where(r => !columns.ContainsKey(r.Column)).Select(r => r.Label).ToList();
        if (!columns.ContainsKey(Column.Cte) && !columns.ContainsKey(Column.Cca) && !columns.ContainsKey(Column.Cgwa))
            missing.Add("CTE, CCA or CGWA valid upto");
        return missing;
    }

    private static Column? ToColumn(string heading)
    {
        var key = new string(heading.Where(char.IsLetter).ToArray()).ToLowerInvariant();
        if (key.StartsWith("cte", StringComparison.Ordinal)) return Column.Cte;
        if (key.StartsWith("cca", StringComparison.Ordinal)) return Column.Cca;
        if (key.StartsWith("cgwa", StringComparison.Ordinal)) return Column.Cgwa;
        if (key.Contains("gpcb")) return Column.GpcbId;
        if (key.Contains("mail")) return Column.Email;
        if (key.Contains("mobile") || key.Contains("phone")) return Column.Phone;
        if (key == "area") return Column.Area;
        return NameHeadings.Contains(key) ? Column.Name : null;
    }

    private static ClientImportRow ReadRow(IXLWorksheet sheet, int number, Dictionary<Column, int> columns)
    {
        var errors = new List<string>();

        string Get(Column column) => columns.TryGetValue(column, out var c) ? Text(sheet.Cell(number, c)) : string.Empty;

        DateOnly? GetDate(Column column, string label)
        {
            if (!columns.TryGetValue(column, out var c))
                return null;
            var cell = sheet.Cell(number, c);
            var text = Text(cell);
            if (text.All(ch => ch == '-')) // empty or "-": the client does not hold it
                return null;
            if (ToDate(cell, text) is { } date)
                return date;
            errors.Add($"{label} date \"{text}\" is not a valid date (use dd-mm-yyyy).");
            return null;
        }

        var gpcbId = Get(Column.GpcbId);
        var request = new ClientSaveRequest
        {
            ClientName = Get(Column.Name),
            Area = Get(Column.Area),
            PhoneNumber = Get(Column.Phone),
            EmailAddress = Get(Column.Email),
            GpcbId = gpcbId.Any(char.IsLetterOrDigit) ? gpcbId : null, // "-" means not known
            CTEExpiryDate = GetDate(Column.Cte, "CTE"),
            CCAExpiryDate = GetDate(Column.Cca, "CCA"),
            CGWAExpiryDate = GetDate(Column.Cgwa, "CGWA")
        };
        return new ClientImportRow(number, request, errors);
    }

    /// <summary>A formula's last saved result: the file is only read, never recalculated.</summary>
    private static XLCellValue Value(IXLCell cell) => cell.HasFormula ? cell.CachedValue : cell.Value;

    private static string Text(IXLCell cell)
    {
        var value = Value(cell);
        var text = value.IsNumber
            ? value.GetNumber().ToString("0.####", CultureInfo.InvariantCulture) // never 9.97E+09
            : value.ToString(CultureInfo.InvariantCulture);
        return text.Replace('\u00A0', ' ').Trim();
    }

    private static DateOnly? ToDate(IXLCell cell, string text)
    {
        var value = Value(cell);
        if (value.IsDateTime)
            return DateOnly.FromDateTime(value.GetDateTime());
        if (value.IsNumber) // a date whose cell lost its date format
            return value.GetNumber() is >= 1 and < 2958466 and var serial ? DateOnly.FromDateTime(DateTime.FromOADate(serial)) : null;
        return DateOnly.TryParseExact(text, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var date)
            ? date
            : null;
    }
}
