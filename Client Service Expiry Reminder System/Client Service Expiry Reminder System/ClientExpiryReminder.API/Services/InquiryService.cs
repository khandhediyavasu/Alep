using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.Repositories;

namespace ClientExpiryReminder.API.Services;

public interface IInquiryService
{
    Task<PagedResult<InquiryDto>> GetInquiriesAsync(InquiryQueryParameters query, CancellationToken cancellationToken = default);
    Task<InquiryDto> GetInquiryAsync(int id, CancellationToken cancellationToken = default);
    Task<InquirySummaryDto> GetSummaryAsync(CancellationToken cancellationToken = default);
    Task<InquiryDto> CreateInquiryAsync(InquirySaveRequest request, CancellationToken cancellationToken = default);
    Task<InquiryDto> UpdateInquiryAsync(int id, InquirySaveRequest request, CancellationToken cancellationToken = default);
    Task DeleteInquiryAsync(int id, CancellationToken cancellationToken = default);
    Task<InquiryDto> AddRemarkAsync(int id, InquiryRemarkRequest request, CancellationToken cancellationToken = default);
    Task<InquiryDto> DeleteRemarkAsync(int id, int remarkId, CancellationToken cancellationToken = default);

    /// <summary>Creates a client from the inquiry and marks the inquiry Converted, in one save.</summary>
    Task<ClientDto> ConvertToClientAsync(int id, ClientSaveRequest request, CancellationToken cancellationToken = default);
}

public class InquiryService(
    IInquiryRepository inquiries,
    IClientRepository clients,
    ISettingsService settings,
    IClock clock,
    ILogger<InquiryService> logger) : IInquiryService
{
    private const string Entity = "Inquiry";

    public async Task<PagedResult<InquiryDto>> GetInquiriesAsync(InquiryQueryParameters query, CancellationToken cancellationToken = default)
    {
        var today = clock.Today;
        var (items, total) = await inquiries.SearchAsync(query, today, cancellationToken);
        return new PagedResult<InquiryDto>
        {
            Items = items.Select(i => InquiryMapper.ToDto(i, today)).ToList(),
            Page = query.Page,
            PageSize = query.PageSize,
            TotalCount = total
        };
    }

    public async Task<InquiryDto> GetInquiryAsync(int id, CancellationToken cancellationToken = default)
    {
        var inquiry = await inquiries.GetActiveAsync(id, cancellationToken) ?? throw NotFoundException.For(Entity, id);
        return InquiryMapper.ToDto(inquiry, clock.Today);
    }

    public async Task<InquirySummaryDto> GetSummaryAsync(CancellationToken cancellationToken = default)
    {
        var (byStatus, due) = await inquiries.GetSummaryAsync(clock.Today, cancellationToken);
        return new InquirySummaryDto
        {
            Total = byStatus.Values.Sum(),
            Open = byStatus.Where(kv => Inquiry.IsOpen(kv.Key)).Sum(kv => kv.Value),
            FollowUpsDue = due,
            ByStatus = byStatus
        };
    }

    public async Task<InquiryDto> CreateInquiryAsync(InquirySaveRequest request, CancellationToken cancellationToken = default)
    {
        EnsureNotConvertedStatus(request.Status);

        var inquiry = new Inquiry { Status = request.Status };
        InquiryMapper.Apply(request, inquiry, clock.Today);
        if (InquiryMapper.NullIfBlank(request.Remark) is { } remark)
            inquiry.Remarks.Add(new InquiryRemark { Remark = remark });

        await inquiries.AddAsync(inquiry, cancellationToken);
        await inquiries.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Inquiry {InquiryId} '{ClientName}' created", inquiry.Id, inquiry.ClientName);
        return InquiryMapper.ToDto(inquiry, clock.Today);
    }

    public async Task<InquiryDto> UpdateInquiryAsync(int id, InquirySaveRequest request, CancellationToken cancellationToken = default)
    {
        var inquiry = await inquiries.GetForUpdateAsync(id, cancellationToken) ?? throw NotFoundException.For(Entity, id);

        InquiryMapper.Apply(request, inquiry, clock.Today);
        // A converted inquiry stays converted; otherwise Converted can only be reached by converting.
        if (inquiry.Status != InquiryStatus.Converted)
        {
            EnsureNotConvertedStatus(request.Status);
            ChangeStatus(inquiry, request.Status);
        }

        await inquiries.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Inquiry {InquiryId} '{ClientName}' updated", inquiry.Id, inquiry.ClientName);
        return InquiryMapper.ToDto(inquiry, clock.Today);
    }

    /// <summary>Soft delete. A converted inquiry can be deleted too; the client it became is kept.</summary>
    public async Task DeleteInquiryAsync(int id, CancellationToken cancellationToken = default)
    {
        var inquiry = await inquiries.GetForUpdateAsync(id, cancellationToken) ?? throw NotFoundException.For(Entity, id);
        inquiry.IsActive = false;
        await inquiries.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Inquiry {InquiryId} '{ClientName}' deleted (soft)", inquiry.Id, inquiry.ClientName);
    }

    public async Task<InquiryDto> AddRemarkAsync(int id, InquiryRemarkRequest request, CancellationToken cancellationToken = default)
    {
        var inquiry = await inquiries.GetForUpdateAsync(id, cancellationToken) ?? throw NotFoundException.For(Entity, id);

        if (request.Status is { } status && status != inquiry.Status)
        {
            if (inquiry.Status == InquiryStatus.Converted)
                throw BusinessValidationException.ForField("status", "This inquiry is already converted to a client.");
            EnsureNotConvertedStatus(status);
            ChangeStatus(inquiry, status);
        }

        if (request.NextFollowUpDate is { } next)
        {
            if (!DateLimits.IsWithinLimits(next))
                throw BusinessValidationException.ForField("nextFollowUpDate", ValidationMessages.DateOutOfRange);
            inquiry.NextFollowUpDate = next;
        }

        inquiry.Remarks.Add(new InquiryRemark { Remark = request.Remark.Trim() });
        inquiry.UpdatedAt = clock.UtcNow; // the inquiry row itself may be unchanged
        await inquiries.SaveChangesAsync(cancellationToken);

        return InquiryMapper.ToDto(inquiry, clock.Today);
    }

    public async Task<InquiryDto> DeleteRemarkAsync(int id, int remarkId, CancellationToken cancellationToken = default)
    {
        var inquiry = await inquiries.GetForUpdateAsync(id, cancellationToken) ?? throw NotFoundException.For(Entity, id);
        var remark = inquiry.Remarks.FirstOrDefault(r => r.Id == remarkId) ?? throw NotFoundException.For("Remark", remarkId);

        inquiry.Remarks.Remove(remark); // deleted as an orphan on save
        await inquiries.SaveChangesAsync(cancellationToken);
        return InquiryMapper.ToDto(inquiry, clock.Today);
    }

    public async Task<ClientDto> ConvertToClientAsync(int id, ClientSaveRequest request, CancellationToken cancellationToken = default)
    {
        var inquiry = await inquiries.GetForUpdateAsync(id, cancellationToken) ?? throw NotFoundException.For(Entity, id);
        if (inquiry.Status == InquiryStatus.Converted)
            throw new ConflictException($"{Inquiry.FormatNumber(inquiry.Id)} is already converted to a client.");

        await ClientService.EnsureEmailIsFreeAsync(clients, request.EmailAddress, null, cancellationToken);

        var client = new Client();
        ClientMapper.Apply(request, client);
        await clients.AddAsync(client, cancellationToken);

        var previous = inquiry.Status;
        inquiry.Status = InquiryStatus.Converted;
        inquiry.ConvertedClient = client;
        inquiry.ConvertedAt = clock.UtcNow;
        inquiry.NextFollowUpDate = null;
        inquiry.Remarks.Add(new InquiryRemark
        {
            Remark = $"Converted to client \"{client.ClientName}\" (was {InquiryMapper.StatusLabel(previous)})."
        });

        // One SaveChanges: the client and the inquiry's link to it are written in a single transaction.
        await inquiries.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Inquiry {InquiryId} converted to client {ClientId} '{ClientName}'", inquiry.Id, client.Id, client.ClientName);
        var soonDays = await settings.GetIntAsync(SettingKeys.ReminderExpiringSoonDays, cancellationToken);
        return ClientMapper.ToDto(client, clock.Today, soonDays);
    }

    /// <summary>Sets the status and logs the change as a remark, so the history shows how the inquiry moved.</summary>
    private static void ChangeStatus(Inquiry inquiry, InquiryStatus status)
    {
        if (inquiry.Status == status) return;
        inquiry.Remarks.Add(new InquiryRemark
        {
            Remark = $"Status changed from {InquiryMapper.StatusLabel(inquiry.Status)} to {InquiryMapper.StatusLabel(status)}."
        });
        inquiry.Status = status;
    }

    private static void EnsureNotConvertedStatus(InquiryStatus status)
    {
        if (status == InquiryStatus.Converted)
            throw BusinessValidationException.ForField("status", "Use \"Convert to client\" to convert an inquiry.");
    }
}
