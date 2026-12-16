using System.ComponentModel.DataAnnotations;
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

/// <summary>InquiryService + InquiryRepository over the EF Core in-memory provider.</summary>
public class InquiryServiceTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 15);

    private readonly AppDbContext _db;
    private readonly InquiryService _service;

    public InquiryServiceTests()
    {
        _db = InMemoryAppDbContext.Create();
        var settings = new SettingsService(new Repository<ApplicationSetting>(_db), new MemoryCache(new MemoryCacheOptions()));
        _service = new InquiryService(new InquiryRepository(_db), new ClientRepository(_db), settings,
            new FixedClock(Today), NullLogger<InquiryService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    private static InquirySaveRequest Request(string name, params InquiryServiceType[] services) => new()
    {
        ClientName = name,
        Area = "GIDC Vatva",
        PhoneNumber = "+91 98765 43210",
        Services = services.ToList(),
        OtherServiceDetails = services.Contains(InquiryServiceType.Other) ? "Fire NOC" : null
    };

    [Fact]
    public async Task Create_NormalisesAndDefaultsTheInquiryDateToToday()
    {
        var request = Request("  ABC Industries ", InquiryServiceType.EPR, InquiryServiceType.CTE);
        request.EmailAddress = "   ";
        request.Remark = "Called from office.";

        var dto = await _service.CreateInquiryAsync(request);

        Assert.Equal("ABC Industries", dto.ClientName);
        Assert.Equal("9876543210", dto.PhoneNumber);
        Assert.Null(dto.EmailAddress);
        Assert.Equal(Today, dto.InquiryDate);
        Assert.Equal(InquiryStatus.New, dto.Status);
        Assert.Equal([InquiryServiceType.CTE, InquiryServiceType.EPR], dto.Services);
        Assert.Equal($"INQ-{dto.Id:D4}", dto.InquiryNumber);
        Assert.Equal("Called from office.", Assert.Single(dto.Remarks).Remark);
    }

    [Fact]
    public async Task Create_RejectsConvertedStatus()
    {
        var request = Request("ABC", InquiryServiceType.CTE);
        request.Status = InquiryStatus.Converted;

        await Assert.ThrowsAsync<BusinessValidationException>(() => _service.CreateInquiryAsync(request));
    }

    [Fact]
    public void Validation_NeedsAServiceAndOtherDetails()
    {
        var none = Request("ABC");
        Assert.Contains(Validate(none), r => r.MemberNames.Contains(nameof(InquirySaveRequest.Services)));

        var other = Request("ABC", InquiryServiceType.Other);
        other.OtherServiceDetails = " ";
        Assert.Contains(Validate(other), r => r.MemberNames.Contains(nameof(InquirySaveRequest.OtherServiceDetails)));

        Assert.Empty(Validate(Request("ABC", InquiryServiceType.STP)));
    }

    [Fact]
    public async Task Update_ReplacesServicesAndLogsStatusChange()
    {
        var created = await _service.CreateInquiryAsync(Request("ABC", InquiryServiceType.CTE, InquiryServiceType.ETP));

        var update = Request("ABC", InquiryServiceType.ETP, InquiryServiceType.STP);
        update.Status = InquiryStatus.QuotationSent;
        var dto = await _service.UpdateInquiryAsync(created.Id, update);

        Assert.Equal([InquiryServiceType.ETP, InquiryServiceType.STP], dto.Services);
        Assert.Equal(InquiryStatus.QuotationSent, dto.Status);
        Assert.Contains("Quotation sent", Assert.Single(dto.Remarks).Remark);
    }

    [Fact]
    public async Task AddRemark_CanMoveFollowUpAndStatus()
    {
        var created = await _service.CreateInquiryAsync(Request("ABC", InquiryServiceType.CGWA));

        var dto = await _service.AddRemarkAsync(created.Id, new InquiryRemarkRequest
        {
            Remark = " Site visit done. ",
            NextFollowUpDate = Today.AddDays(-1),
            Status = InquiryStatus.FollowUp
        });

        Assert.Equal(InquiryStatus.FollowUp, dto.Status);
        Assert.Equal(Today.AddDays(-1), dto.NextFollowUpDate);
        Assert.True(dto.IsFollowUpDue);
        Assert.Equal(2, dto.Remarks.Count); // status change + the remark
        Assert.Contains(dto.Remarks, r => r.Remark == "Site visit done.");
    }

    [Fact]
    public async Task Convert_CreatesClientAndLinksInquiry_Once()
    {
        var created = await _service.CreateInquiryAsync(Request("ABC Industries", InquiryServiceType.CTE, InquiryServiceType.EPR));

        var client = await _service.ConvertToClientAsync(created.Id, new ClientSaveRequest
        {
            ClientName = "ABC Industries Pvt Ltd",
            Area = "GIDC Vatva",
            PhoneNumber = "9876543210",
            EmailAddress = "abc@example.com",
            CTEExpiryDate = Today.AddYears(5),
            OtherServices = [new OtherServiceRequest { ServiceName = "EPR", ExpiryDate = Today.AddYears(1) }]
        });

        Assert.True(client.Id > 0);
        Assert.Equal(ClientAccountStatus.Active, client.AccountStatus);

        var inquiry = await _service.GetInquiryAsync(created.Id);
        Assert.Equal(InquiryStatus.Converted, inquiry.Status);
        Assert.Equal(client.Id, inquiry.ConvertedClientId);
        Assert.Equal("ABC Industries Pvt Ltd", inquiry.ConvertedClientName);
        Assert.NotNull(inquiry.ConvertedAt);
        Assert.Null(inquiry.NextFollowUpDate);
        Assert.Contains(inquiry.Remarks, r => r.Remark.StartsWith("Converted to client"));
        Assert.Equal(1, await _db.Clients.CountAsync());

        await Assert.ThrowsAsync<ConflictException>(() => _service.ConvertToClientAsync(created.Id, new ClientSaveRequest
        {
            ClientName = "Again", Area = "X", PhoneNumber = "9876543210", EmailAddress = "a@example.com", CTEExpiryDate = Today
        }));
    }

    [Fact]
    public async Task Convert_RejectsAnEmailAnotherClientUses()
    {
        ClientSaveRequest Client(string name) => new()
        {
            ClientName = name, Area = "X", PhoneNumber = "9876543210", EmailAddress = "a@example.com", CTEExpiryDate = Today
        };
        var first = await _service.CreateInquiryAsync(Request("First", InquiryServiceType.CTE));
        var second = await _service.CreateInquiryAsync(Request("Second", InquiryServiceType.CTE));
        await _service.ConvertToClientAsync(first.Id, Client("First"));

        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => _service.ConvertToClientAsync(second.Id, Client("Second")));

        Assert.Contains("emailAddress", error.Errors.Keys);
        Assert.Equal(InquiryStatus.New, (await _service.GetInquiryAsync(second.Id)).Status);
    }

    [Fact]
    public async Task ConvertedInquiry_StaysConvertedOnEdit()
    {
        var created = await _service.CreateInquiryAsync(Request("ABC", InquiryServiceType.CTE));
        await _service.ConvertToClientAsync(created.Id, new ClientSaveRequest
        {
            ClientName = "ABC", Area = "X", PhoneNumber = "9876543210", EmailAddress = "a@example.com", CTEExpiryDate = Today
        });

        var update = Request("ABC renamed", InquiryServiceType.CTE);
        update.Status = InquiryStatus.New;
        var dto = await _service.UpdateInquiryAsync(created.Id, update);

        Assert.Equal(InquiryStatus.Converted, dto.Status);
        Assert.Equal("ABC renamed", dto.ClientName);
    }

    [Fact]
    public async Task List_FiltersBySearchServiceOpenAndDueFollowUps()
    {
        var a = await _service.CreateInquiryAsync(Request("Alpha Chemicals", InquiryServiceType.ETP));
        var b = Request("Beta Mining", InquiryServiceType.ECMining);
        b.NextFollowUpDate = Today;
        await _service.CreateInquiryAsync(b);
        var c = Request("Gamma Builders", InquiryServiceType.ECConstruction);
        c.Status = InquiryStatus.Lost;
        c.NextFollowUpDate = Today.AddDays(-3); // lost: never "due"
        await _service.CreateInquiryAsync(c);

        string[] Names(PagedResult<InquiryDto> page) => page.Items.Select(i => i.ClientName).Order().ToArray();

        Assert.Equal(["Alpha Chemicals"], Names(await _service.GetInquiriesAsync(new() { Search = $"inq-{a.Id}" })));
        Assert.Equal(["Beta Mining"], Names(await _service.GetInquiriesAsync(new() { ServiceType = InquiryServiceType.ECMining })));
        Assert.Equal(["Alpha Chemicals", "Beta Mining"], Names(await _service.GetInquiriesAsync(new() { OpenOnly = true })));
        Assert.Equal(["Beta Mining"], Names(await _service.GetInquiriesAsync(new() { FollowUpDue = true })));

        var summary = await _service.GetSummaryAsync();
        Assert.Equal(3, summary.Total);
        Assert.Equal(2, summary.Open);
        Assert.Equal(1, summary.FollowUpsDue);
        Assert.Equal(1, summary.ByStatus[InquiryStatus.Lost]);
    }

    [Fact]
    public async Task Delete_IsSoft()
    {
        var created = await _service.CreateInquiryAsync(Request("ABC", InquiryServiceType.CTE));
        await _service.DeleteInquiryAsync(created.Id);

        await Assert.ThrowsAsync<NotFoundException>(() => _service.GetInquiryAsync(created.Id));
        Assert.Equal(1, await _db.Inquiries.IgnoreQueryFilters().CountAsync());
    }

    private static List<ValidationResult> Validate(object model)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);
        return results;
    }
}
