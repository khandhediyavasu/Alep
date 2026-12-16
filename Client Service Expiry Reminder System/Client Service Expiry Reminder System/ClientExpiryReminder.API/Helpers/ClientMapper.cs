using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Models;

namespace ClientExpiryReminder.API.Helpers;

/// <summary>Maps between <see cref="Client"/> and its DTOs, computing service status for "today".</summary>
public static class ClientMapper
{
    public static ClientDto ToDto(Client client, DateOnly today, int expiringSoonDays)
    {
        var services = ToServices(client, today, expiringSoonDays);
        var overall = ServiceStatusCalculator.MostUrgent(services.Select(s => s.Status));

        return new ClientDto
        {
            Id = client.Id,
            ClientName = client.ClientName,
            Area = client.Area,
            PhoneNumber = client.PhoneNumber,
            EmailAddress = client.EmailAddress,
            GpcbId = client.GpcbId,
            CTEExpiryDate = client.CTEExpiryDate,
            CCAExpiryDate = client.CCAExpiryDate,
            CGWAExpiryDate = client.CGWAExpiryDate,
            OtherServices = client.OtherServices
                .OrderBy(o => o.ExpiryDate).ThenBy(o => o.ServiceName)
                .Select(o => new OtherServiceDto { Id = o.Id, ServiceName = o.ServiceName, ExpiryDate = o.ExpiryDate })
                .ToList(),
            Services = services,
            NearestExpiryDate = services.Count == 0 ? null : services.Min(s => s.ExpiryDate),
            OverallStatus = overall,
            OverallStatusLabel = services.Count == 0 ? "No services yet" : ServiceStatusCalculator.ToLabel(overall),
            AccountStatus = client.AccountStatus,
            AccountStatusLabel = AccountStatusLabel(client.AccountStatus),
            CreatedAt = client.CreatedAt,
            UpdatedAt = client.UpdatedAt
        };
    }

    public static string AccountStatusLabel(ClientAccountStatus status) => status switch
    {
        ClientAccountStatus.OnHold => "On hold",
        ClientAccountStatus.Inactive => "Inactive",
        ClientAccountStatus.Enquiry => "Enquiry",
        _ => "Active"
    };

    /// <summary>The standard services the client holds (CTE, CCA, CGWA order), then their other services by expiry date.</summary>
    public static List<ServiceExpiryDto> ToServices(Client client, DateOnly today, int expiringSoonDays) =>
        client.AllServices().Select(s =>
        {
            var days = ServiceStatusCalculator.DaysRemaining(s.ExpiryDate, today);
            var status = ServiceStatusCalculator.GetStatus(days, expiringSoonDays);
            return new ServiceExpiryDto
            {
                ServiceType = s.ServiceType,
                OtherServiceId = s.OtherServiceId,
                OtherServiceName = s.OtherServiceName,
                ExpiryDate = s.ExpiryDate,
                DaysRemaining = days,
                Status = status,
                StatusLabel = ServiceStatusCalculator.ToLabel(status)
            };
        }).ToList();

    /// <summary>Copies a validated request onto an entity, trimming text and normalising the phone number.</summary>
    public static void Apply(ClientSaveRequest request, Client client)
    {
        client.ClientName = request.ClientName.Trim();
        client.Area = request.Area.Trim();
        client.PhoneNumber = PhoneNumberHelper.Normalize(request.PhoneNumber);
        client.EmailAddress = request.EmailAddress.Trim();
        client.GpcbId = string.IsNullOrWhiteSpace(request.GpcbId) ? null : request.GpcbId.Trim();
        client.CTEExpiryDate = request.CTEExpiryDate;
        client.CCAExpiryDate = request.CCAExpiryDate;
        client.CGWAExpiryDate = request.CGWAExpiryDate;
        if (request.AccountStatus is { } accountStatus)
            client.AccountStatus = accountStatus;
        ApplyOtherServices(request.OtherServices ?? [], client);
    }

    /// <summary>
    /// Makes the client's other services match the request: rows with a known id are updated, rows without
    /// one are added, and services missing from the request are removed.
    /// </summary>
    private static void ApplyOtherServices(IReadOnlyList<OtherServiceRequest> requested, Client client)
    {
        var wanted = requested
            .Select(o => (o.Id, Name: o.ServiceName!.Trim(), Date: o.ExpiryDate!.Value))
            .ToList();

        foreach (var existing in client.OtherServices.ToList())
        {
            var index = wanted.FindIndex(w => w.Id == existing.Id);
            if (index < 0)
            {
                client.OtherServices.Remove(existing); // deleted as an orphan on save
                continue;
            }
            existing.ServiceName = wanted[index].Name;
            existing.ExpiryDate = wanted[index].Date;
            wanted.RemoveAt(index);
        }

        foreach (var (_, name, date) in wanted)
            client.OtherServices.Add(new ClientOtherService { ServiceName = name, ExpiryDate = date });
    }
}
