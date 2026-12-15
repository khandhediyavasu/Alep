using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.Repositories;
using ClientExpiryReminder.API.Services;
using ClosedXML.Excel;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ClientExpiryReminder.Tests.Services;

public class ReportExportServiceTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 13);

    // The context stamps CreatedAt itself: freeze it at 12-12 20:00 UTC (13-12 India time),
    // so "added on" in the enquiries export doesn't depend on the day the tests run.
    private readonly InMemoryAppDbContext _db = InMemoryAppDbContext.Create(
        new FixedTimeProvider(new DateTimeOffset(2026, 12, 12, 20, 0, 0, TimeSpan.Zero)));
    private readonly ReportExportService _service;

    public ReportExportServiceTests()
    {
        var clock = new FixedClock(Today);
        var settings = new SettingsService(new Repository<ApplicationSetting>(_db), new MemoryCache(new MemoryCacheOptions()));
        var dashboard = new DashboardService(new ClientRepository(_db), new ClientServiceRepository(_db), settings, clock);
        var clients = new ClientService(new ClientRepository(_db), settings, clock, NullLogger<ClientService>.Instance);
        var company = Options.Create(new CompanyOptions
        {
            Name = "ALEP Environmental Services",
            Gstin = "24AAPFK6669L1ZJ",
            AddressLines = ["1316, Fortune Business Hub, Nr. Science City Road, Sola,", "Ahmedabad – 380060 Gujarat, India."]
        });
        _service = new ReportExportService(dashboard, clients, clock, company, new TestHostEnvironment());

        _db.Clients.AddRange(
            new Client
            {
                ClientName = "Patel Engineering Works", Area = "Sanand GIDC", PhoneNumber = "9000000004", EmailAddress = "patel@example.com",
                CTEExpiryDate = Today.AddDays(3), CCAExpiryDate = Today.AddDays(-10)
            },
            new Client
            {
                ClientName = "Om Textiles", Area = "Naroda GIDC", PhoneNumber = "9000000003", EmailAddress = "om@example.com",
                CGWAExpiryDate = Today.AddDays(200)
            },
            new Client
            {
                ClientName = "New Lead Pvt Ltd", Area = "Sola", PhoneNumber = "9000000020", EmailAddress = "lead@example.com",
                AccountStatus = ClientAccountStatus.Enquiry, CreatedAt = new DateTime(2026, 12, 12, 20, 0, 0, DateTimeKind.Utc)
            });
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Excel_lists_every_matching_service_with_company_header()
    {
        var file = await _service.ExportAsync(new ExpiryQueryParameters { PageSize = 1 }, enquiries: false, ExportFormat.Excel);
        Save(file);

        Assert.Equal("expiry-report-2026-12-13.xlsx", file.FileName);
        using var workbook = new XLWorkbook(new MemoryStream(file.Content));
        var sheet = workbook.Worksheet(1);
        Assert.Equal("ALEP ENVIRONMENTAL SERVICES", sheet.Cell(1, 1).GetString());
        Assert.Contains("24AAPFK6669L1ZJ", sheet.Cell(2, 1).GetString());

        var header = sheet.CellsUsed(c => c.GetString() == "Client").Single().Address.RowNumber;
        var services = sheet.Column(6).CellsUsed().Where(c => c.Address.RowNumber > header).Select(c => c.GetString()).ToList();
        Assert.Equal(["CCA", "CTE", "CGWA"], services); // all rows, not just one page; most urgent first
        Assert.Equal(Today.AddDays(-10).ToDateTime(TimeOnly.MinValue), sheet.Cell(header + 1, 7).GetDateTime());
        Assert.Equal("Expired 10 days ago", sheet.Cell(header + 1, 8).GetString());
    }

    [Fact]
    public async Task Filters_apply_and_are_described()
    {
        var file = await _service.ExportAsync(
            new ExpiryQueryParameters { Status = ServiceStatus.ExpiringSoon }, enquiries: false, ExportFormat.Excel);

        using var workbook = new XLWorkbook(new MemoryStream(file.Content));
        var sheet = workbook.Worksheet(1);
        Assert.Contains(sheet.CellsUsed(), c => c.GetString() == "Filters: Status: Expiring Soon");
        Assert.Contains(sheet.CellsUsed(), c => c.GetString().Contains("1 row"));
        Assert.Single(sheet.CellsUsed(), c => c.GetString() == "Patel Engineering Works");
    }

    [Fact]
    public async Task Enquiries_export_lists_enquiry_clients_without_services()
    {
        var file = await _service.ExportAsync(new ExpiryQueryParameters(), enquiries: true, ExportFormat.Excel);
        Save(file);

        Assert.Equal("enquiries-2026-12-13.xlsx", file.FileName);
        using var workbook = new XLWorkbook(new MemoryStream(file.Content));
        var sheet = workbook.Worksheet(1);
        Assert.Single(sheet.CellsUsed(), c => c.GetString() == "New Lead Pvt Ltd");
        Assert.DoesNotContain(sheet.CellsUsed(), c => c.GetString() == "Om Textiles");
        Assert.Contains(sheet.CellsUsed(), c => c.GetString() == "No services yet");
        // Added 12-12 20:00 UTC = 13-12 India time.
        Assert.Contains(sheet.CellsUsed(), c => c.DataType == XLDataType.DateTime && c.GetDateTime() == new DateTime(2026, 12, 13));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Pdf_is_produced(bool enquiries)
    {
        var file = await _service.ExportAsync(new ExpiryQueryParameters(), enquiries, ExportFormat.Pdf);
        Save(file);

        Assert.Equal("application/pdf", file.ContentType);
        Assert.EndsWith(".pdf", file.FileName);
        Assert.Equal("%PDF"u8.ToArray(), file.Content.Take(4).ToArray());
    }

    /// <summary>Keeps a copy for a manual look when EXPORT_SAMPLES_DIR is set.</summary>
    private static void Save(ExportFile file)
    {
        var dir = Environment.GetEnvironmentVariable("EXPORT_SAMPLES_DIR");
        if (!string.IsNullOrEmpty(dir)) File.WriteAllBytes(Path.Combine(dir, file.FileName), file.Content);
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory; // Assets/company-logo.png is copied here
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
