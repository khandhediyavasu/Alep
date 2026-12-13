using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.Repositories;
using ClientExpiryReminder.API.Services;
using Microsoft.Extensions.Caching.Memory;

namespace ClientExpiryReminder.Tests.Services;

public class DashboardServiceTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 11);

    private readonly InMemoryAppDbContext _db = InMemoryAppDbContext.Create();
    private readonly DashboardService _service;

    public DashboardServiceTests()
    {
        var settings = new SettingsService(new Repository<ApplicationSetting>(_db), new MemoryCache(new MemoryCacheOptions()));
        _service = new DashboardService(new ClientRepository(_db), new ClientServiceRepository(_db), settings, new FixedClock(Today));

        // Same offsets as the 12 sample clients, plus one soft-deleted client that must be ignored.
        (string Name, string Area, string Phone, int? Cte, int? Cca, int? Cgwa, bool Active)[] rows =
        [
            ("ABC Industries", "GIDC Vatva", "9000000001", 7, 400, null, true),
            ("Shree Ganesh Chemicals", "Ankleshwar GIDC", "9000000002", -10, 15, 200, true),
            ("Om Textiles", "Naroda GIDC", "9000000003", null, 30, null, true),
            ("Patel Engineering Works", "Sanand GIDC", "9000000004", 3, 1, 0, true),
            ("Gujarat Polymers", "Vapi GIDC", "9000000005", 365, 500, 730, true),
            ("Krishna Pharma", "Changodar", "9000000006", -45, -1, null, true),
            ("Sai Food Products", "Kathwada GIDC", "9000000007", 90, null, 20, true),
            ("Mahalaxmi Dyes", "Odhav GIDC", "9000000008", null, null, 5, true),
            ("Riddhi Siddhi Plastics", "Sachin GIDC, Surat", "9000000009", 29, 31, null, true),
            ("Bharat Steel Fabricators", "Dahej SEZ", "9000000010", 180, -200, 10, true),
            ("Narmada Agro Industries", "Bharuch", "9000000011", 2, 60, 120, true),
            ("Shiv Shakti Packaging", "Kalol GIDC", "9000000012", null, 12, -3, true),
            ("Deleted Co", "GIDC Vatva", "9000000013", 1, -5, 10, false),
        ];
        DateOnly? At(int? offset) => offset is null ? null : Today.AddDays(offset.Value);
        _db.Clients.AddRange(rows.Select(r => new Client
        {
            ClientName = r.Name, Area = r.Area, PhoneNumber = r.Phone, EmailAddress = "x@example.com",
            CTEExpiryDate = At(r.Cte), CCAExpiryDate = At(r.Cca), CGWAExpiryDate = At(r.Cgwa), IsActive = r.Active
        }));
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Summary_counts_active_clients_and_services_only()
    {
        var summary = await _service.GetSummaryAsync();

        Assert.Equal(12, summary.TotalClients);
        Assert.Equal(9, summary.TotalCteServices);
        Assert.Equal(10, summary.TotalCcaServices);
        Assert.Equal(8, summary.TotalCgwaServices);
        Assert.Equal(12, summary.ExpiringSoonServices);   // 0..30 days
        Assert.Equal(5, summary.ExpiredServices);
        Assert.Equal(10, summary.ActiveServices);
        Assert.Equal(27, summary.ExpiringSoonServices + summary.ExpiredServices + summary.ActiveServices);
        Assert.Equal(30, summary.ExpiringSoonDays);
        Assert.Equal(Today, summary.Today);
    }

    [Fact]
    public async Task Expiring_services_are_today_to_threshold_soonest_first()
    {
        var rows = await _service.GetExpiringServicesAsync(null);

        Assert.Equal(12, rows.Count);
        Assert.All(rows, r => Assert.InRange(r.DaysRemaining, 0, 30));
        Assert.Equal(rows.OrderBy(r => r.ExpiryDate).Select(r => r.ExpiryDate), rows.Select(r => r.ExpiryDate));
        Assert.Equal(("Patel Engineering Works", ServiceType.CGWA, 0), (rows[0].ClientName, rows[0].ServiceType, rows[0].DaysRemaining));
    }

    [Fact]
    public async Task Expiring_services_honours_custom_look_ahead()
    {
        var rows = await _service.GetExpiringServicesAsync(7);

        Assert.Equal(6, rows.Count); // 0, 1, 2, 3, 5, 7 days (Patel holds 0, 1 and 3)
        Assert.All(rows, r => Assert.InRange(r.DaysRemaining, 0, 7));
    }

    [Fact]
    public async Task Expired_services_are_before_today_oldest_first()
    {
        var rows = await _service.GetExpiredServicesAsync();

        Assert.Equal([-200, -45, -10, -3, -1], rows.Select(r => r.DaysRemaining));
        Assert.All(rows, r => Assert.Equal(ServiceStatus.Expired, r.Status));
    }

    [Fact]
    public async Task Report_defaults_to_all_services_by_expiry_date()
    {
        var page = await _service.GetExpiryReportAsync(new ExpiryQueryParameters { PageSize = 100 });

        Assert.Equal(27, page.TotalCount);
        Assert.Equal(-200, page.Items[0].DaysRemaining);
        Assert.Equal(730, page.Items[^1].DaysRemaining);
    }

    [Fact]
    public async Task Report_filters_combine()
    {
        var page = await _service.GetExpiryReportAsync(new ExpiryQueryParameters
        {
            Area = "GIDC",
            ServiceType = ServiceType.CCA,
            Status = ServiceStatus.ExpiringSoon,
            PageSize = 100
        });

        // CCA expiring soon in a GIDC area: Shree 15, Om 30, Patel 1, Shiv 12
        Assert.Equal(["Patel Engineering Works", "Shiv Shakti Packaging", "Shree Ganesh Chemicals", "Om Textiles"],
            page.Items.Select(r => r.ClientName));
        Assert.All(page.Items, r => Assert.Equal("Expiring Soon", r.StatusLabel));
    }

    [Fact]
    public async Task Report_date_range_intersects_with_status()
    {
        var page = await _service.GetExpiryReportAsync(new ExpiryQueryParameters
        {
            Status = ServiceStatus.ExpiringSoon,
            FromDate = Today.AddDays(-100),
            ToDate = Today.AddDays(3),
            PageSize = 100
        });

        Assert.Equal([0, 1, 2, 3], page.Items.Select(r => r.DaysRemaining));
    }

    [Fact]
    public async Task Report_searches_name_and_phone_and_pages()
    {
        var byName = await _service.GetExpiryReportAsync(new ExpiryQueryParameters { ClientName = "Patel" });
        Assert.Equal(3, byName.TotalCount);

        var byPhone = await _service.GetExpiryReportAsync(new ExpiryQueryParameters { Phone = "+91 90000 00012" });
        Assert.Equal(2, byPhone.TotalCount);

        var page3 = await _service.GetExpiryReportAsync(new ExpiryQueryParameters { Page = 3, PageSize = 10 });
        Assert.Equal(7, page3.Items.Count);
        Assert.Equal(3, page3.TotalPages);
    }

    [Fact]
    public async Task Report_sorts_by_client_name_descending()
    {
        var page = await _service.GetExpiryReportAsync(new ExpiryQueryParameters
        {
            SortBy = ExpirySortBy.ClientName, SortDir = SortDirection.Desc, PageSize = 3
        });

        Assert.All(page.Items, r => Assert.Equal("Shree Ganesh Chemicals", r.ClientName));
    }

    [Fact]
    public async Task Report_filters_by_client_status()
    {
        var patel = _db.Clients.Single(c => c.ClientName == "Patel Engineering Works");
        patel.AccountStatus = ClientAccountStatus.Enquiry;
        _db.SaveChanges();

        var enquiries = await _service.GetExpiryReportAsync(new ExpiryQueryParameters { AccountStatus = ClientAccountStatus.Enquiry });
        Assert.Equal(3, enquiries.TotalCount);
        Assert.All(enquiries.Items, r => Assert.Equal("Enquiry", r.AccountStatusLabel));

        var active = await _service.GetExpiryReportAsync(new ExpiryQueryParameters { AccountStatus = ClientAccountStatus.Active, PageSize = 100 });
        Assert.DoesNotContain(active.Items, r => r.ClientName == patel.ClientName);
    }
}
