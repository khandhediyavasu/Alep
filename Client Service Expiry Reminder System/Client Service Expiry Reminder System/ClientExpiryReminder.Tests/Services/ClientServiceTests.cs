using ClientExpiryReminder.API.Data;
using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.Repositories;
using ClientExpiryReminder.API.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClientExpiryReminder.Tests.Services;

/// <summary>
/// ClientService + ClientRepository over the EF Core in-memory provider. This covers the C# logic
/// (normalisation, soft delete, filtering, sorting, paging). SQL-specific behaviour such as
/// case-insensitive LIKE and CHECK constraints is covered by the live API tests.
/// </summary>
public class ClientServiceTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 11);

    private readonly AppDbContext _db;
    private readonly ClientService _service;

    public ClientServiceTests()
    {
        _db = InMemoryAppDbContext.Create();

        var settings = new SettingsService(new Repository<ApplicationSetting>(_db), new MemoryCache(new MemoryCacheOptions()));
        _service = new ClientService(new ClientRepository(_db), settings, new FixedClock(Today), NullLogger<ClientService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    private async Task<ClientDto> AddAsync(string name, string area, string phone, int? cte = null, int? cca = null, int? cgwa = null) =>
        await _service.CreateClientAsync(new ClientSaveRequest
        {
            ClientName = name,
            Area = area,
            PhoneNumber = phone,
            EmailAddress = $"{name.Replace(" ", "").ToLowerInvariant()}@example.com",
            CTEExpiryDate = cte is null ? null : Today.AddDays(cte.Value),
            CCAExpiryDate = cca is null ? null : Today.AddDays(cca.Value),
            CGWAExpiryDate = cgwa is null ? null : Today.AddDays(cgwa.Value)
        });

    /// <summary>Six clients covering every status for every service.</summary>
    private async Task SeedAsync()
    {
        await AddAsync("ABC Industries", "GIDC Vatva", "9000000001", cte: 7, cca: 400);
        await AddAsync("Shree Ganesh Chemicals", "Ankleshwar GIDC", "9000000002", cte: -10, cca: 15, cgwa: 200);
        await AddAsync("Om Textiles", "Naroda GIDC", "9000000003", cca: 30);
        await AddAsync("Gujarat Polymers", "Vapi GIDC", "9000000005", cte: 365, cca: 500, cgwa: 730);
        await AddAsync("Krishna Pharma", "Changodar", "9000000006", cte: -45, cca: -1);
        await AddAsync("Mahalaxmi Dyes", "Odhav GIDC", "9000000008", cgwa: 5);
    }

    private Task<PagedResult<ClientDto>> ListAsync(ClientQueryParameters query) => _service.GetClientsAsync(query);

    private static string[] Names(PagedResult<ClientDto> page) => page.Items.Select(c => c.ClientName).ToArray();

    [Fact]
    public async Task Create_trims_text_normalises_phone_and_computes_statuses()
    {
        var created = await _service.CreateClientAsync(new ClientSaveRequest
        {
            ClientName = "  ABC Industries ",
            Area = " GIDC Vatva ",
            PhoneNumber = "+91 98765 43210",
            EmailAddress = " abc@example.com ",
            CTEExpiryDate = Today.AddDays(7),
            CGWAExpiryDate = Today.AddDays(-1)
        });

        Assert.True(created.Id > 0);
        Assert.Equal("ABC Industries", created.ClientName);
        Assert.Equal("GIDC Vatva", created.Area);
        Assert.Equal("9876543210", created.PhoneNumber);
        Assert.Equal("abc@example.com", created.EmailAddress);

        Assert.Collection(created.Services,
            cte =>
            {
                Assert.Equal(ServiceType.CTE, cte.ServiceType);
                Assert.Equal(7, cte.DaysRemaining);
                Assert.Equal(ServiceStatus.ExpiringSoon, cte.Status);
                Assert.Equal("Expiring Soon", cte.StatusLabel);
            },
            cgwa =>
            {
                Assert.Equal(ServiceType.CGWA, cgwa.ServiceType);
                Assert.Equal(-1, cgwa.DaysRemaining);
                Assert.Equal(ServiceStatus.Expired, cgwa.Status);
            });
        Assert.Equal(ServiceStatus.Expired, created.OverallStatus);
        Assert.Equal(Today.AddDays(-1), created.NearestExpiryDate);
    }

    [Fact]
    public async Task Client_status_defaults_to_active_is_kept_when_omitted_and_can_be_filtered()
    {
        var created = await _service.CreateClientAsync(FireCo());
        Assert.Equal(ClientAccountStatus.Active, created.AccountStatus);
        Assert.Equal("Active", created.AccountStatusLabel);

        var onHold = FireCo();
        onHold.AccountStatus = ClientAccountStatus.OnHold;
        var updated = await _service.UpdateClientAsync(created.Id, onHold);
        Assert.Equal(ClientAccountStatus.OnHold, updated.AccountStatus);
        Assert.Equal("On hold", updated.AccountStatusLabel);

        // An update without a status keeps the current one.
        var kept = await _service.UpdateClientAsync(created.Id, FireCo());
        Assert.Equal(ClientAccountStatus.OnHold, kept.AccountStatus);

        Assert.Equal(["Fire Co"], Names(await ListAsync(new ClientQueryParameters { AccountStatus = ClientAccountStatus.OnHold })));
        Assert.Empty(Names(await ListAsync(new ClientQueryParameters { AccountStatus = ClientAccountStatus.Inactive })));
    }

    private static ClientSaveRequest FireCo(params OtherServiceRequest[] others) => new()
    {
        ClientName = "Fire Co", Area = "Naroda", PhoneNumber = "9876500000", EmailAddress = "fire@example.com",
        CTEExpiryDate = Today.AddDays(100),
        OtherServices = others.ToList()
    };

    private static async Task AssertEmailTakenAsync(Func<Task> save, string by)
    {
        var error = await Assert.ThrowsAsync<BusinessValidationException>(save);
        Assert.Equal($"This email address is already used by {by}.", Assert.Single(error.Errors["emailAddress"]));
    }

    [Fact]
    public async Task Email_used_by_another_client_is_rejected_on_create_and_update()
    {
        await _service.CreateClientAsync(FireCo());
        var other = await AddAsync("Om Textiles", "Naroda", "9000000003", cte: 30);

        var request = FireCo();
        request.ClientName = "Second Co";
        request.EmailAddress = " FIRE@Example.com ";
        await AssertEmailTakenAsync(() => _service.CreateClientAsync(request), "Fire Co");
        await AssertEmailTakenAsync(() => _service.UpdateClientAsync(other.Id, request), "Fire Co");

        Assert.Equal(2, (await ListAsync(new ClientQueryParameters())).TotalCount);
        Assert.Equal("omtextiles@example.com", (await _service.GetClientAsync(other.Id)).EmailAddress);
    }

    [Fact]
    public async Task Client_keeps_its_own_email_and_a_deleted_clients_email_can_be_reused()
    {
        var created = await _service.CreateClientAsync(FireCo());
        await _service.UpdateClientAsync(created.Id, FireCo());

        await _service.DeleteClientAsync(created.Id);
        await _service.CreateClientAsync(FireCo());
    }

    [Fact]
    public async Task Clients_that_already_share_an_email_can_still_be_edited()
    {
        var first = await _service.CreateClientAsync(FireCo());
        var second = await AddAsync("Om Textiles", "Naroda", "9000000003", cte: 30);
        (await _db.Clients.SingleAsync(c => c.Id == second.Id)).EmailAddress = first.EmailAddress; // saved before the rule
        await _db.SaveChangesAsync();

        var request = FireCo();
        request.Area = "Sanand";
        Assert.Equal("Sanand", (await _service.UpdateClientAsync(second.Id, request)).Area);
    }

    [Fact]
    public async Task Gpcb_id_is_trimmed_can_be_changed_and_blank_clears_it()
    {
        var request = FireCo();
        request.GpcbId = " 12345 ";
        var created = await _service.CreateClientAsync(request);
        Assert.Equal("12345", created.GpcbId);

        request.GpcbId = "67890";
        await _service.UpdateClientAsync(created.Id, request);
        Assert.Equal("67890", (await _service.GetClientAsync(created.Id)).GpcbId);

        request.GpcbId = "  ";
        Assert.Null((await _service.UpdateClientAsync(created.Id, request)).GpcbId);
    }

    [Fact]
    public async Task Several_other_services_are_saved_and_listed_with_the_services()
    {
        var created = await _service.CreateClientAsync(FireCo(
            new() { ServiceName = "  Fire NOC ", ExpiryDate = Today.AddDays(10) },
            new() { ServiceName = "Factory Licence", ExpiryDate = Today.AddDays(-3) }));

        Assert.Equal(["Factory Licence", "Fire NOC"], created.OtherServices.Select(o => o.ServiceName)); // by expiry
        Assert.Equal([ServiceType.CTE, ServiceType.Other, ServiceType.Other], created.Services.Select(s => s.ServiceType));
        var factory = created.Services.Single(s => s.OtherServiceName == "Factory Licence");
        Assert.Equal(ServiceStatus.Expired, factory.Status);
        Assert.Equal(created.OtherServices[0].Id, factory.OtherServiceId);
        Assert.Equal(ServiceStatus.Expired, created.OverallStatus);
        Assert.Equal(Today.AddDays(-3), created.NearestExpiryDate);

        // Filters see each other service.
        Assert.Equal(["Fire Co"], Names(await ListAsync(new ClientQueryParameters { ServiceType = ServiceType.Other })));
        Assert.Equal(["Fire Co"], Names(await ListAsync(new ClientQueryParameters
        {
            ServiceType = ServiceType.Other, Status = ServiceStatus.Expired
        })));
        Assert.Equal(["Fire Co"], Names(await ListAsync(new ClientQueryParameters
        {
            ServiceType = ServiceType.Other, ExpiryFrom = Today.AddDays(5), ExpiryTo = Today.AddDays(15)
        })));
        Assert.Empty(Names(await ListAsync(new ClientQueryParameters
        {
            ServiceType = ServiceType.Other, ExpiryFrom = Today.AddDays(20)
        })));

        // Reading it back gives the same services.
        var read = await _service.GetClientAsync(created.Id);
        Assert.Equal(2, read.OtherServices.Count);
    }

    [Fact]
    public async Task Saving_updates_known_other_services_adds_new_ones_and_removes_the_rest()
    {
        var created = await _service.CreateClientAsync(FireCo(
            new() { ServiceName = "Fire NOC", ExpiryDate = Today.AddDays(10) },
            new() { ServiceName = "Factory Licence", ExpiryDate = Today.AddDays(20) }));
        var fire = created.OtherServices.Single(o => o.ServiceName == "Fire NOC");

        var updated = await _service.UpdateClientAsync(created.Id, FireCo(
            new() { Id = fire.Id, ServiceName = "Fire NOC (renewed)", ExpiryDate = Today.AddDays(400) },
            new() { ServiceName = "Pollution Board", ExpiryDate = Today.AddDays(50) }));

        Assert.Equal(["Pollution Board", "Fire NOC (renewed)"], updated.OtherServices.Select(o => o.ServiceName));
        Assert.Equal(fire.Id, updated.OtherServices.Single(o => o.ServiceName == "Fire NOC (renewed)").Id); // same row
        Assert.Equal(2, _db.Set<ClientOtherService>().Count()); // Factory Licence was removed

        var cleared = await _service.UpdateClientAsync(created.Id, FireCo());
        Assert.Empty(cleared.OtherServices);
        Assert.Empty(_db.Set<ClientOtherService>());
    }

    [Fact]
    public async Task New_clients_each_get_their_own_personal_link_token()
    {
        var a = await AddAsync("Link One", "GIDC", "9876500001", cte: 10);
        var b = await AddAsync("Link Two", "GIDC", "9876500002", cte: 10);
        var tokens = _db.Clients.Where(c => c.Id == a.Id || c.Id == b.Id).Select(c => c.PushLinkToken).ToList();
        Assert.All(tokens, t => Assert.Matches("^[0-9a-f]{32}$", t));
        Assert.NotEqual(tokens[0], tokens[1]);
    }

    [Fact]
    public async Task Get_unknown_client_throws_not_found() =>
        await Assert.ThrowsAsync<NotFoundException>(() => _service.GetClientAsync(999));

    [Fact]
    public async Task Update_replaces_all_fields()
    {
        var created = await AddAsync("ABC Industries", "GIDC Vatva", "9000000001", cte: 7);

        var updated = await _service.UpdateClientAsync(created.Id, new ClientSaveRequest
        {
            ClientName = "ABC Industries Pvt Ltd",
            Area = "Sanand GIDC",
            PhoneNumber = "09123456789",
            EmailAddress = "accounts@abc.example.com",
            CCAExpiryDate = Today.AddDays(100)
        });

        Assert.Equal("ABC Industries Pvt Ltd", updated.ClientName);
        Assert.Equal("9123456789", updated.PhoneNumber);
        Assert.Null(updated.CTEExpiryDate); // removed service
        var service = Assert.Single(updated.Services);
        Assert.Equal(ServiceType.CCA, service.ServiceType);
        Assert.Equal(ServiceStatus.Active, updated.OverallStatus);
    }

    [Fact]
    public async Task Update_unknown_client_throws_not_found() =>
        await Assert.ThrowsAsync<NotFoundException>(() => _service.UpdateClientAsync(999, new ClientSaveRequest
        {
            ClientName = "X Y", Area = "Z", PhoneNumber = "9000000001", EmailAddress = "x@example.com",
            CTEExpiryDate = Today
        }));

    [Fact]
    public async Task Delete_is_soft_and_hides_the_client_everywhere()
    {
        var created = await AddAsync("ABC Industries", "GIDC Vatva", "9000000001", cte: 7);

        await _service.DeleteClientAsync(created.Id);

        await Assert.ThrowsAsync<NotFoundException>(() => _service.GetClientAsync(created.Id));
        await Assert.ThrowsAsync<NotFoundException>(() => _service.DeleteClientAsync(created.Id));
        Assert.Equal(0, (await ListAsync(new ClientQueryParameters())).TotalCount);
        Assert.Empty(await _service.GetAreasAsync());

        var row = await _db.Clients.IgnoreQueryFilters().SingleAsync(c => c.Id == created.Id);
        Assert.False(row.IsActive); // still in the table for notification history
    }

    [Fact]
    public async Task Search_matches_name_area_email_and_phone()
    {
        await SeedAsync();

        Assert.Equal(["ABC Industries"], Names(await ListAsync(new() { Search = "ABC" })));
        Assert.Equal(["Om Textiles"], Names(await ListAsync(new() { Search = "Naroda" })));
        Assert.Equal(["Krishna Pharma"], Names(await ListAsync(new() { Search = "krishnapharma@" })));
        Assert.Equal(["Gujarat Polymers"], Names(await ListAsync(new() { Search = "+91 90000 00005" })));
    }

    [Fact]
    public async Task Area_and_phone_filters_match_partially()
    {
        await SeedAsync();

        Assert.Equal(5, (await ListAsync(new() { Area = "GIDC" })).TotalCount);
        Assert.Equal(["Mahalaxmi Dyes"], Names(await ListAsync(new() { Phone = "000 08" })));
    }

    [Fact]
    public async Task Service_type_filter_returns_clients_holding_that_service()
    {
        await SeedAsync();

        var names = Names(await ListAsync(new() { ServiceType = ServiceType.CGWA }));

        Assert.Equal(["Gujarat Polymers", "Mahalaxmi Dyes", "Shree Ganesh Chemicals"], names);
    }

    [Theory]
    [InlineData(ServiceStatus.Expired, new[] { "Krishna Pharma", "Shree Ganesh Chemicals" })]
    [InlineData(ServiceStatus.ExpiringSoon, new[] { "ABC Industries", "Mahalaxmi Dyes", "Om Textiles", "Shree Ganesh Chemicals" })]
    [InlineData(ServiceStatus.Active, new[] { "ABC Industries", "Gujarat Polymers", "Shree Ganesh Chemicals" })]
    public async Task Status_filter_matches_any_service_in_that_status(ServiceStatus status, string[] expected)
    {
        await SeedAsync();

        Assert.Equal(expected, Names(await ListAsync(new() { Status = status })));
    }

    [Fact]
    public async Task Service_type_and_status_apply_to_the_same_service()
    {
        await SeedAsync();

        // Shree Ganesh: CTE expired, CCA expiring soon → must NOT match "CTE + ExpiringSoon".
        var names = Names(await ListAsync(new() { ServiceType = ServiceType.CTE, Status = ServiceStatus.ExpiringSoon }));

        Assert.Equal(["ABC Industries"], names);
    }

    [Fact]
    public async Task Expiry_date_range_is_inclusive()
    {
        await SeedAsync();

        var names = Names(await ListAsync(new() { ExpiryFrom = Today.AddDays(5), ExpiryTo = Today.AddDays(15) }));

        Assert.Equal(["ABC Industries", "Mahalaxmi Dyes", "Shree Ganesh Chemicals"], names);
    }

    [Fact]
    public async Task Sort_by_expiry_uses_each_clients_nearest_date()
    {
        await SeedAsync();

        var asc = Names(await ListAsync(new() { SortBy = ClientSortBy.Expiry, PageSize = 100 }));
        var desc = Names(await ListAsync(new() { SortBy = ClientSortBy.Expiry, SortDir = SortDirection.Desc, PageSize = 100 }));

        // Nearest: Krishna -45, Shree -10, Mahalaxmi 5, ABC 7, Om 30, Gujarat 365
        string[] expected = ["Krishna Pharma", "Shree Ganesh Chemicals", "Mahalaxmi Dyes", "ABC Industries", "Om Textiles", "Gujarat Polymers"];
        Assert.Equal(expected, asc);
        Assert.Equal(Enumerable.Reverse(expected), desc);
    }

    [Fact]
    public async Task Sort_by_a_service_puts_clients_without_it_last()
    {
        await SeedAsync();

        var desc = Names(await ListAsync(new() { SortBy = ClientSortBy.CgwaExpiry, SortDir = SortDirection.Desc, PageSize = 100 }));

        Assert.Equal(["Gujarat Polymers", "Shree Ganesh Chemicals", "Mahalaxmi Dyes"], desc[..3]);
    }

    [Fact]
    public async Task Paging_returns_the_requested_slice_and_totals()
    {
        await SeedAsync();

        var page2 = await ListAsync(new() { Page = 2, PageSize = 4 });

        Assert.Equal(6, page2.TotalCount);
        Assert.Equal(2, page2.TotalPages);
        Assert.Equal(["Om Textiles", "Shree Ganesh Chemicals"], Names(page2));
    }

    [Fact]
    public async Task Areas_are_distinct_and_sorted()
    {
        await AddAsync("A One", "Vapi GIDC", "9000000001", cte: 1);
        await AddAsync("B Two", "Changodar", "9000000002", cte: 1);
        await AddAsync("C Three", "Vapi GIDC", "9000000003", cte: 1);

        Assert.Equal(["Changodar", "Vapi GIDC"], await _service.GetAreasAsync());
    }
}
