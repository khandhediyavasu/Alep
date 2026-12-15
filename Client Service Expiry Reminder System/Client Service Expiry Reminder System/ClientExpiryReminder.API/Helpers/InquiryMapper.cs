using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Models;

namespace ClientExpiryReminder.API.Helpers;

/// <summary>Maps between <see cref="Inquiry"/> and its DTOs.</summary>
public static class InquiryMapper
{
    public static InquiryDto ToDto(Inquiry inquiry, DateOnly today) => new()
    {
        Id = inquiry.Id,
        InquiryNumber = Inquiry.FormatNumber(inquiry.Id),
        ClientName = inquiry.ClientName,
        ContactPerson = inquiry.ContactPerson,
        Area = inquiry.Area,
        PhoneNumber = inquiry.PhoneNumber,
        EmailAddress = inquiry.EmailAddress,
        InquiryDate = inquiry.InquiryDate,
        Source = inquiry.Source,
        SourceLabel = SourceLabel(inquiry.Source),
        Status = inquiry.Status,
        StatusLabel = StatusLabel(inquiry.Status),
        Services = inquiry.Services.Select(s => s.ServiceType).Order().ToList(),
        OtherServiceDetails = inquiry.OtherServiceDetails,
        Requirement = inquiry.Requirement,
        QuotedAmount = inquiry.QuotedAmount,
        NextFollowUpDate = inquiry.NextFollowUpDate,
        IsFollowUpDue = Inquiry.IsOpen(inquiry.Status) && inquiry.NextFollowUpDate is { } next && next <= today,
        Remarks = inquiry.Remarks
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
            .Select(r => new InquiryRemarkDto { Id = r.Id, Remark = r.Remark, CreatedAt = r.CreatedAt })
            .ToList(),
        ConvertedClientId = inquiry.ConvertedClientId,
        ConvertedClientName = inquiry.ConvertedClient?.IsActive == true ? inquiry.ConvertedClient.ClientName : null,
        ConvertedAt = inquiry.ConvertedAt,
        CreatedAt = inquiry.CreatedAt,
        UpdatedAt = inquiry.UpdatedAt
    };

    public static string StatusLabel(InquiryStatus status) => status switch
    {
        InquiryStatus.New => "New",
        InquiryStatus.FollowUp => "In follow-up",
        InquiryStatus.QuotationSent => "Quotation sent",
        InquiryStatus.Confirmed => "Confirmed",
        InquiryStatus.Converted => "Converted to client",
        InquiryStatus.Lost => "Lost",
        _ => status.ToString()
    };

    public static string SourceLabel(InquirySource source) => source switch
    {
        InquirySource.PhoneCall => "Phone call",
        InquirySource.WalkIn => "Walk-in",
        InquirySource.Email => "Email",
        InquirySource.WhatsApp => "WhatsApp",
        InquirySource.Reference => "Reference",
        InquirySource.Website => "Website",
        _ => "Other"
    };

    /// <summary>Copies a validated request onto an entity (status is handled by the service).</summary>
    public static void Apply(InquirySaveRequest request, Inquiry inquiry, DateOnly today)
    {
        inquiry.ClientName = request.ClientName.Trim();
        inquiry.ContactPerson = NullIfBlank(request.ContactPerson);
        inquiry.Area = request.Area.Trim();
        inquiry.PhoneNumber = PhoneNumberHelper.Normalize(request.PhoneNumber);
        inquiry.EmailAddress = NullIfBlank(request.EmailAddress);
        inquiry.InquiryDate = request.InquiryDate ?? (inquiry.Id == 0 ? today : inquiry.InquiryDate);
        inquiry.Source = request.Source;
        inquiry.Requirement = NullIfBlank(request.Requirement);
        inquiry.QuotedAmount = request.QuotedAmount;
        inquiry.NextFollowUpDate = request.NextFollowUpDate;

        var wanted = (request.Services ?? []).Distinct().ToHashSet();
        inquiry.OtherServiceDetails = wanted.Contains(InquiryServiceType.Other) ? NullIfBlank(request.OtherServiceDetails) : null;

        foreach (var existing in inquiry.Services.Where(s => !wanted.Contains(s.ServiceType)).ToList())
            inquiry.Services.Remove(existing);
        foreach (var type in wanted.Where(t => inquiry.Services.All(s => s.ServiceType != t)))
            inquiry.Services.Add(new InquiryRequestedService { ServiceType = type });
    }

    public static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
