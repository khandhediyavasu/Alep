using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClosedXML.Excel;
using Microsoft.Extensions.Options;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ClientExpiryReminder.API.Services;

public enum ExportFormat
{
    Excel,
    Pdf
}

/// <summary>A downloadable file.</summary>
public sealed record ExportFile(byte[] Content, string ContentType, string FileName);

/// <summary>Exports the Expiry Reports view (all matching rows, not just one page) as Excel or PDF.</summary>
public interface IReportExportService
{
    /// <summary>
    /// The services matching <paramref name="query"/>; with <paramref name="enquiries"/>, the enquiry clients
    /// matching its name, area, phone, service and date filters instead (the page's Enquiry tab).
    /// </summary>
    Task<ExportFile> ExportAsync(ExpiryQueryParameters query, bool enquiries, ExportFormat format, CancellationToken cancellationToken = default);
}

public class ReportExportService(
    IDashboardService dashboard,
    IClientService clients,
    IClock clock,
    IOptions<CompanyOptions> companyOptions,
    IHostEnvironment environment) : IReportExportService
{
    /// <summary>Most rows in one export.</summary>
    public const int MaxRows = 5000;

    private const string DateFormat = "dd-MM-yyyy";
    private const string BrandGreen = "#2F5D34";

    static ReportExportService()
    {
        // Free for organisations under USD 1M annual gross revenue: https://www.questpdf.com/license/
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public async Task<ExportFile> ExportAsync(
        ExpiryQueryParameters query, bool enquiries, ExportFormat format, CancellationToken cancellationToken = default)
    {
        var table = enquiries
            ? await BuildEnquiryTableAsync(query, cancellationToken)
            : await BuildServiceTableAsync(query, cancellationToken);

        var stamp = clock.LocalNow.ToString("yyyy-MM-dd");
        var baseName = enquiries ? $"enquiries-{stamp}" : $"expiry-report-{stamp}";

        return format == ExportFormat.Pdf
            ? new ExportFile(ToPdf(table), "application/pdf", baseName + ".pdf")
            : new ExportFile(ToExcel(table),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", baseName + ".xlsx");
    }

    // ------------------------------------------------------------------ data

    /// <summary>One cell: its text, an optional date (real date in Excel) and an optional status for colour.</summary>
    internal sealed record Cell(string Text, DateOnly? Date = null, ServiceStatus? Status = null);

    internal sealed record Column(string Header, float PdfWidth, double ExcelWidth);

    internal sealed record ReportTable(
        string Title, IReadOnlyList<string> Filters, IReadOnlyList<Column> Columns,
        IReadOnlyList<IReadOnlyList<Cell>> Rows, int TotalCount);

    private async Task<ReportTable> BuildServiceTableAsync(ExpiryQueryParameters query, CancellationToken cancellationToken)
    {
        query.Page = 1;
        query.PageSize = MaxRows;
        var result = await dashboard.GetExpiryReportAsync(query, cancellationToken);

        var rows = result.Items.Select(r => (IReadOnlyList<Cell>)
        [
            new(r.ClientName),
            new(r.Area),
            new(PhoneNumberHelper.Format(r.PhoneNumber)),
            new(r.EmailAddress),
            new(r.AccountStatusLabel),
            new(NotificationTemplates.ShortName(r.ServiceType, r.OtherServiceName)),
            new(r.ExpiryDate.ToString(DateFormat), r.ExpiryDate),
            new(DescribeDays(r.DaysRemaining)),
            new(r.StatusLabel, Status: r.Status)
        ]).ToList();

        return new ReportTable(
            "Expiry report",
            DescribeFilters(query, includeStatus: true),
            [
                new("Client", 3.2f, 30), new("Area", 2.2f, 20), new("Phone", 2f, 16), new("Email", 3.2f, 30),
                new("Client status", 1.5f, 13), new("Service", 1.6f, 14), new("Valid upto", 1.6f, 12),
                new("Days", 2f, 20), new("Status", 1.7f, 15)
            ],
            rows,
            result.TotalCount);
    }

    private async Task<ReportTable> BuildEnquiryTableAsync(ExpiryQueryParameters query, CancellationToken cancellationToken)
    {
        var byColumn = query.SortBy switch
        {
            ExpirySortBy.ClientName => ClientSortBy.Name,
            ExpirySortBy.Area => ClientSortBy.Area,
            _ => (ClientSortBy?)null
        };
        var result = await clients.GetClientsAsync(new ClientQueryParameters
        {
            Search = query.ClientName,
            Area = query.Area,
            Phone = query.Phone,
            ServiceType = query.ServiceType,
            ExpiryFrom = query.FromDate,
            ExpiryTo = query.ToDate,
            AccountStatus = ClientAccountStatus.Enquiry,
            Page = 1,
            PageSize = MaxRows,
            SortBy = byColumn ?? ClientSortBy.CreatedAt,
            SortDir = byColumn is null ? SortDirection.Desc : query.SortDir
        }, cancellationToken);

        var rows = result.Items.Select(c => (IReadOnlyList<Cell>)
        [
            new(c.ClientName),
            new(c.Area),
            new(PhoneNumberHelper.Format(c.PhoneNumber)),
            new(c.EmailAddress),
            new(c.Services.Count == 0
                ? "No services yet"
                : string.Join(", ", c.Services.Select(s =>
                    $"{NotificationTemplates.ShortName(s.ServiceType, s.OtherServiceName)} ({s.ExpiryDate.ToString(DateFormat)})"))),
            new(ToLocalDate(c.CreatedAt).ToString(DateFormat), ToLocalDate(c.CreatedAt))
        ]).ToList();

        return new ReportTable(
            "Enquiries",
            DescribeFilters(query, includeStatus: false),
            [
                new("Client", 3.2f, 30), new("Area", 2.2f, 20), new("Phone", 2f, 16), new("Email", 3.2f, 30),
                new("Services", 5f, 45), new("Added on", 1.6f, 12)
            ],
            rows,
            result.TotalCount);
    }

    private DateOnly ToLocalDate(DateTime utc)
    {
        // LocalNow - UtcNow is the configured zone's offset (India: +5:30, no daylight saving).
        var offset = clock.LocalNow - clock.UtcNow;
        return DateOnly.FromDateTime(DateTime.SpecifyKind(utc, DateTimeKind.Utc) + offset);
    }

    internal static string DescribeDays(int days) => days switch
    {
        0 => "Expires today",
        1 => "Tomorrow",
        > 1 => $"In {days} days",
        -1 => "Expired yesterday",
        _ => $"Expired {-days} days ago"
    };

    internal static List<string> DescribeFilters(ExpiryQueryParameters q, bool includeStatus)
    {
        var parts = new List<string>();
        if (includeStatus && q.Status is { } status) parts.Add($"Status: {ServiceStatusCalculator.ToLabel(status)}");
        if (includeStatus && q.AccountStatus is { } account) parts.Add($"Client status: {ClientMapper.AccountStatusLabel(account)}");
        if (q.ServiceType is { } type) parts.Add($"Service: {NotificationTemplates.ServiceName(type)}");
        if (!string.IsNullOrWhiteSpace(q.ClientName)) parts.Add($"Client: {q.ClientName.Trim()}");
        if (!string.IsNullOrWhiteSpace(q.Area)) parts.Add($"Area: {q.Area.Trim()}");
        if (!string.IsNullOrWhiteSpace(q.Phone)) parts.Add($"Phone: {q.Phone.Trim()}");
        if (q.FromDate is { } from) parts.Add($"Valid upto from: {from.ToString(DateFormat)}");
        if (q.ToDate is { } to) parts.Add($"Valid upto to: {to.ToString(DateFormat)}");
        return parts;
    }

    private string GeneratedLine(ReportTable table)
    {
        var shown = table.Rows.Count < table.TotalCount
            ? $"first {table.Rows.Count} of {table.TotalCount} rows"
            : $"{table.Rows.Count} {(table.Rows.Count == 1 ? "row" : "rows")}";
        return $"Generated {clock.LocalNow:dd-MM-yyyy hh:mm tt} · {shown}";
    }

    private byte[]? ReadLogo()
    {
        var path = companyOptions.Value.LogoPath;
        if (string.IsNullOrWhiteSpace(path)) return null;
        var full = Path.IsPathRooted(path) ? path : Path.Combine(environment.ContentRootPath, path);
        return File.Exists(full) ? File.ReadAllBytes(full) : null;
    }

    private static string StatusColor(ServiceStatus status) => status switch
    {
        ServiceStatus.Expired => "#C62828",
        ServiceStatus.ExpiringSoon => "#B26A00",
        _ => "#2E7D32"
    };

    // ------------------------------------------------------------------ Excel

    private byte[] ToExcel(ReportTable table)
    {
        var company = companyOptions.Value;
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(table.Title);
        var lastColumn = table.Columns.Count;

        var row = 1;
        sheet.Cell(row, 1).Value = company.Name.ToUpperInvariant();
        sheet.Cell(row, 1).Style.Font.SetBold().Font.SetFontSize(14).Font.SetFontColor(XLColor.FromHtml(BrandGreen));
        row++;
        var details = string.Join("  ", company.AddressLines.Where(l => !string.IsNullOrWhiteSpace(l)));
        if (!string.IsNullOrWhiteSpace(company.Gstin)) details += $"   GSTIN: {company.Gstin}";
        if (!string.IsNullOrWhiteSpace(details))
        {
            sheet.Cell(row, 1).Value = details.Trim();
            sheet.Cell(row, 1).Style.Font.SetFontColor(XLColor.Gray);
            row++;
        }

        row++;
        sheet.Cell(row, 1).Value = table.Title;
        sheet.Cell(row, 1).Style.Font.SetBold().Font.SetFontSize(13);
        row++;
        sheet.Cell(row, 1).Value = GeneratedLine(table);
        sheet.Cell(row, 1).Style.Font.SetFontColor(XLColor.Gray);
        row++;
        if (table.Filters.Count > 0)
        {
            sheet.Cell(row, 1).Value = "Filters: " + string.Join(" · ", table.Filters);
            sheet.Cell(row, 1).Style.Font.SetFontColor(XLColor.Gray);
            row++;
        }

        row++;
        var headerRow = row;
        for (var c = 0; c < lastColumn; c++)
        {
            var cell = sheet.Cell(headerRow, c + 1);
            cell.Value = table.Columns[c].Header;
            cell.Style.Font.SetBold().Font.SetFontColor(XLColor.White)
                .Fill.SetBackgroundColor(XLColor.FromHtml(BrandGreen))
                .Alignment.SetVertical(XLAlignmentVerticalValues.Center);
            sheet.Column(c + 1).Width = table.Columns[c].ExcelWidth;
        }

        foreach (var cells in table.Rows)
        {
            row++;
            for (var c = 0; c < cells.Count; c++)
            {
                var source = cells[c];
                var cell = sheet.Cell(row, c + 1);
                if (source.Date is { } date)
                {
                    cell.Value = date.ToDateTime(TimeOnly.MinValue);
                    cell.Style.DateFormat.SetFormat("dd-mm-yyyy").Alignment.SetHorizontal(XLAlignmentHorizontalValues.Left);
                }
                else
                {
                    cell.Value = source.Text;
                }

                if (source.Status is { } status)
                    cell.Style.Font.SetBold().Font.SetFontColor(XLColor.FromHtml(StatusColor(status)));
            }
        }

        if (table.Rows.Count > 0)
        {
            var range = sheet.Range(headerRow, 1, row, lastColumn);
            range.SetAutoFilter();
            range.Style.Border.SetInsideBorder(XLBorderStyleValues.Thin).Border.SetOutsideBorder(XLBorderStyleValues.Thin)
                .Border.SetInsideBorderColor(XLColor.FromHtml("#DDDDDD")).Border.SetOutsideBorderColor(XLColor.FromHtml("#DDDDDD"));
            sheet.Range(headerRow + 1, 1, row, lastColumn).Style.Alignment.SetWrapText();
        }
        else
        {
            sheet.Cell(headerRow + 1, 1).Value = "No rows match these filters.";
        }

        sheet.SheetView.FreezeRows(headerRow);
        sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sheet.PageSetup.FitToPages(1, 0);
        sheet.PageSetup.SetRowsToRepeatAtTop(headerRow, headerRow);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    // ------------------------------------------------------------------ PDF

    private byte[] ToPdf(ReportTable table)
    {
        var company = companyOptions.Value;
        var logo = ReadLogo();

        return Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(28);
            page.DefaultTextStyle(t => t.FontSize(8.5f).FontColor("#222222"));

            page.Header().PaddingBottom(10).Column(header =>
            {
                header.Item().BorderBottom(2).BorderColor("#2E8B3C").PaddingBottom(6).Row(r =>
                {
                    if (logo is not null) r.ConstantItem(48).Height(28).Image(logo).FitArea();
                    r.RelativeItem().PaddingLeft(logo is null ? 0 : 8).Column(c =>
                    {
                        c.Item().Text(company.Name.ToUpperInvariant()).Bold().FontSize(13).FontColor(BrandGreen);
                        var address = string.Join(" ", company.AddressLines.Where(l => !string.IsNullOrWhiteSpace(l)));
                        if (!string.IsNullOrWhiteSpace(address)) c.Item().Text(address).FontSize(7.5f).FontColor("#666666");
                    });
                    if (!string.IsNullOrWhiteSpace(company.Gstin))
                        r.AutoItem().AlignBottom().Text($"GSTIN: {company.Gstin}").FontSize(7.5f).FontColor("#666666");
                });
                header.Item().PaddingTop(8).Text(table.Title).Bold().FontSize(14);
                header.Item().Text(GeneratedLine(table)).FontColor("#666666");
                if (table.Filters.Count > 0)
                    header.Item().Text("Filters: " + string.Join(" · ", table.Filters)).FontColor("#666666");
            });

            page.Content().Table(t =>
            {
                t.ColumnsDefinition(cols =>
                {
                    foreach (var column in table.Columns) cols.RelativeColumn(column.PdfWidth);
                });

                t.Header(h =>
                {
                    foreach (var column in table.Columns)
                        h.Cell().Background(BrandGreen).PaddingVertical(4).PaddingHorizontal(4)
                            .Text(column.Header).Bold().FontColor(Colors.White);
                });

                var index = 0;
                foreach (var cells in table.Rows)
                {
                    var shade = index++ % 2 == 1 ? "#F5F8F5" : "#FFFFFF";
                    foreach (var source in cells)
                    {
                        var text = t.Cell().Background(shade).BorderBottom(0.5f).BorderColor("#E0E0E0")
                            .PaddingVertical(3).PaddingHorizontal(4).Text(source.Text);
                        if (source.Status is { } status) text.Bold().FontColor(StatusColor(status));
                    }
                }

                if (table.Rows.Count == 0)
                    t.Cell().ColumnSpan((uint)table.Columns.Count).Padding(10).AlignCenter()
                        .Text("No rows match these filters.").FontColor("#666666");
            });

            page.Footer().AlignRight().Text(text =>
            {
                text.DefaultTextStyle(s => s.FontSize(7.5f).FontColor("#888888"));
                text.Span("Page ");
                text.CurrentPageNumber();
                text.Span(" of ");
                text.TotalPages();
            });
        })).GeneratePdf();
    }
}
