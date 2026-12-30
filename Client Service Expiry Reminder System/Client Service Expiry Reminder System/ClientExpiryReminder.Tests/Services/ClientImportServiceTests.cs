using ClientExpiryReminder.API.Data;
using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.Repositories;
using ClientExpiryReminder.API.Services;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClientExpiryReminder.Tests.Services;

public class ClientImportServiceTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 30);
    private static readonly DateTime Later = new(2027, 12, 31);

    // The headings of the company's own sheet, spelling included.
    private static readonly object?[] Headings = ["Name Of compnay", "CCA Up to Valid", "GPCB ID", "Mobile No", "Mail ID", "Area"];

    private readonly AppDbContext _db = InMemoryAppDbContext.Create();
    private readonly ClientImportService _service;

    public ClientImportServiceTests()
    {
        var settings = new SettingsService(new Repository<ApplicationSetting>(_db), new MemoryCache(new MemoryCacheOptions()));
        _service = new ClientImportService(new ClientRepository(_db), settings, new FixedClock(Today), NullLogger<ClientImportService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    /// <summary>A workbook with the headings on row 4, like the company's sheet; the first client is on row 5.</summary>
    private static MemoryStream Sheet(params object?[][] rows) => SheetWithHeadings(Headings, rows);

    private static MemoryStream SheetWithHeadings(object?[] headings, params object?[][] rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Sheet1");
        object?[][] all = [headings, .. rows];
        for (var r = 0; r < all.Length; r++)
        {
            for (var c = 0; c < all[r].Length; c++)
                sheet.Cell(r + 4, c + 1).Value = XLCellValue.FromObject(all[r][c]);
        }

        var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;
        return stream;
    }

    private static object?[] Row(string name, object? gpcb, string email, object? phone = null, object? cca = null) =>
        [name, cca ?? Later, gpcb, phone ?? 9978025420, email, "Ahmedabad City"];

    private async Task AddExistingAsync(bool isActive = true)
    {
        _db.Clients.Add(new Client
        {
            ClientName = "Jisha Metal", Area = "Ahmedabad City", PhoneNumber = "9714321439", EmailAddress = "jishametal@gmail.com",
            GpcbId = "210090", CCAExpiryDate = Today.AddDays(100), IsActive = isActive
        });
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task Imports_a_row_cleaning_up_its_values()
    {
        var result = await _service.ImportAsync(
            Sheet(Row("Shivam Metal Industries ", 133883, " shivam@gmail.com ", "90999 81211", new DateTime(2027, 3, 31))), preview: false);

        Assert.Equal((1, 0, 0), (result.NewCount, result.DuplicateCount, result.InvalidCount));
        var client = await _db.Clients.SingleAsync();
        Assert.Equal("Shivam Metal Industries", client.ClientName);
        Assert.Equal("Ahmedabad City", client.Area);
        Assert.Equal("9099981211", client.PhoneNumber);
        Assert.Equal("shivam@gmail.com", client.EmailAddress);
        Assert.Equal("133883", client.GpcbId);
        Assert.Equal(new DateOnly(2027, 3, 31), client.CCAExpiryDate);
        Assert.Null(client.CTEExpiryDate);
        Assert.Equal(ClientAccountStatus.Active, client.AccountStatus);
    }

    [Fact]
    public async Task Preview_saves_nothing()
    {
        var result = await _service.ImportAsync(Sheet(Row("A Co", 1, "a@x.com")), preview: true);

        Assert.True(result.Preview);
        Assert.Equal(1, result.NewCount);
        Assert.Empty(await _db.Clients.ToListAsync());
    }

    [Fact]
    public async Task Importing_the_same_file_twice_adds_nothing_the_second_time()
    {
        object?[][] rows = [Row("A Co", 1, "a@x.com"), Row("B Co", null, "b@x.com")];
        await _service.ImportAsync(Sheet(rows), preview: false);

        var second = await _service.ImportAsync(Sheet(rows), preview: false);

        Assert.Equal((0, 2), (second.NewCount, second.DuplicateCount));
        Assert.Equal(2, await _db.Clients.CountAsync());
    }

    [Theory]
    [InlineData("Other name", 210090, "new@x.com", "Same GPCB ID")]
    [InlineData("Other name", 5, "JishaMetal@Gmail.com ", "Same email address")]
    [InlineData("JISHA  METAL.", null, "new@x.com", "Same name and area")]
    public async Task Skips_a_client_that_is_already_in_the_system(string name, int? gpcb, string email, string reason)
    {
        await AddExistingAsync();

        var result = await _service.ImportAsync(Sheet(Row(name, gpcb, email)), preview: false);

        var row = Assert.Single(result.Rows);
        Assert.Equal(ClientImportOutcome.Duplicate, row.Outcome);
        Assert.Equal($"{reason} as Jisha Metal (already in the system).", row.Reason);
        Assert.Equal(1, await _db.Clients.CountAsync());
    }

    [Fact]
    public async Task Units_with_their_own_gpcb_id_and_clients_sharing_a_phone_are_not_duplicates()
    {
        await AddExistingAsync();

        var result = await _service.ImportAsync(
            Sheet(Row("Jisha Metal", 999, "unit2@x.com", 9714321439), Row("Other Co", null, "o@x.com", 9714321439)), preview: false);

        Assert.Equal(2, result.NewCount);
    }

    [Fact]
    public async Task A_deleted_client_can_be_imported_again()
    {
        await AddExistingAsync(isActive: false);

        var result = await _service.ImportAsync(Sheet(Row("Jisha Metal", 210090, "jishametal@gmail.com")), preview: false);

        Assert.Equal(1, result.NewCount);
    }

    [Fact]
    public async Task Skips_a_repeat_within_the_file_and_names_the_first_row()
    {
        var result = await _service.ImportAsync(
            Sheet(Row("Psp Projects", 155242, "psp@x.com"), Row("Radhekrishna Quarry", 155242, "rk@x.com")), preview: false);

        Assert.Equal(1, result.NewCount);
        Assert.Equal(6, result.Rows[1].RowNumber);
        Assert.Equal("Same GPCB ID as Psp Projects (row 5 of this file).", result.Rows[1].Reason);
    }

    [Fact]
    public async Task Skips_invalid_rows_with_the_reason_and_imports_the_rest()
    {
        var result = await _service.ImportAsync(Sheet(
            Row("Short Phone Co", 1, "s@x.com", "98765"),
            Row("No Phone Co", 2, "n@x.com", "-"),
            Row("Bad Date Co", 3, "d@x.com", cca: "31-02-2027"),
            Row("No Date Co", 4, "e@x.com", cca: "-"),
            Row("Good Co", 5, "g@x.com")), preview: false);

        Assert.Equal((1, 4), (result.NewCount, result.InvalidCount));
        Assert.Equal(ValidationMessages.InvalidMobile, result.Rows[0].Reason);
        Assert.Equal(ValidationMessages.InvalidMobile, result.Rows[1].Reason);
        Assert.Equal("CCA date \"31-02-2027\" is not a valid date (use dd-mm-yyyy).", result.Rows[2].Reason);
        Assert.Equal(ValidationMessages.AtLeastOneService, result.Rows[3].Reason);
        Assert.Equal("Good Co", (await _db.Clients.SingleAsync()).ClientName);
    }

    [Fact]
    public async Task Reads_other_headings_in_any_order_and_dates_as_text_or_plain_numbers()
    {
        object?[] headings = ["Area", "Email", "Phone", "Client Name", "CTE valid upto", "CCA", "CGWA expiry"];
        await _service.ImportAsync(SheetWithHeadings(headings,
            ["Vatva", "a@x.com", "+91 98765 43210", "A Co", "31/12/2027", 46477, "5-Jan-2028"]), preview: false);

        var client = await _db.Clients.SingleAsync();
        Assert.Equal(new DateOnly(2027, 12, 31), client.CTEExpiryDate);
        Assert.Equal(new DateOnly(2027, 3, 31), client.CCAExpiryDate);
        Assert.Equal(new DateOnly(2028, 1, 5), client.CGWAExpiryDate);
    }

    [Fact]
    public async Task Counts_new_clients_whose_reminders_start_straight_away()
    {
        var result = await _service.ImportAsync(Sheet(
            Row("Tomorrow Co", 1, "a@x.com", cca: new DateTime(2026, 12, 31)),
            Row("Expired Co", 2, "b@x.com", cca: new DateTime(2025, 1, 1)),
            Row("Later Co", 3, "c@x.com")), preview: true);

        Assert.Equal(1, result.ExpiringSoonCount);
    }

    [Fact]
    public async Task Rejects_files_it_cannot_use()
    {
        var notExcel = await Assert.ThrowsAsync<BusinessValidationException>(
            () => _service.ImportAsync(new MemoryStream("name,area"u8.ToArray()), preview: true));
        Assert.Contains(".xlsx", notExcel.Message);

        var noColumns = await Assert.ThrowsAsync<BusinessValidationException>(
            () => _service.ImportAsync(SheetWithHeadings(["Name", "Area", "CCA"]), preview: true));
        Assert.Contains("Mobile No, Mail ID", noColumns.Message);

        var empty = await Assert.ThrowsAsync<BusinessValidationException>(() => _service.ImportAsync(Sheet(), preview: true));
        Assert.Contains("no clients", empty.Message);
    }
}
