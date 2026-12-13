using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.Repositories;

namespace ClientExpiryReminder.API.Services;

/// <summary>Dashboard cards, expiring/expired lists and the service-level expiry report.</summary>
public interface IDashboardService
{
    Task<DashboardSummaryDto> GetSummaryAsync(CancellationToken cancellationToken = default);

    /// <summary>Services expiring from today up to <paramref name="days"/> days ahead (default: the Expiring Soon threshold).</summary>
    Task<IReadOnlyList<ServiceExpiryRowDto>> GetExpiringServicesAsync(int? days, CancellationToken cancellationToken = default);

    /// <summary>Services already expired, oldest first.</summary>
    Task<IReadOnlyList<ServiceExpiryRowDto>> GetExpiredServicesAsync(CancellationToken cancellationToken = default);

    Task<PagedResult<ServiceExpiryRowDto>> GetExpiryReportAsync(ExpiryQueryParameters query, CancellationToken cancellationToken = default);
}

public class DashboardService(
    IClientRepository clients,
    IClientServiceRepository services,
    ISettingsService settings,
    IClock clock) : IDashboardService
{
    public async Task<DashboardSummaryDto> GetSummaryAsync(CancellationToken cancellationToken = default)
    {
        var today = clock.Today;
        var soonDays = await GetExpiringSoonDaysAsync(cancellationToken);

        var totalClients = await clients.CountAsync(cancellationToken);
        var counts = await services.CountByServiceTypeAsync(today, soonDays, cancellationToken);

        int TotalOf(ServiceType type) => counts.FirstOrDefault(c => c.ServiceType == type)?.Total ?? 0;
        var total = counts.Sum(c => c.Total);
        var expired = counts.Sum(c => c.Expired);
        var soon = counts.Sum(c => c.ExpiringSoon);

        return new DashboardSummaryDto
        {
            TotalClients = totalClients,
            TotalCteServices = TotalOf(ServiceType.CTE),
            TotalCcaServices = TotalOf(ServiceType.CCA),
            TotalCgwaServices = TotalOf(ServiceType.CGWA),
            ExpiringSoonServices = soon,
            ExpiredServices = expired,
            ActiveServices = total - expired - soon,
            ExpiringSoonDays = soonDays,
            Today = today
        };
    }

    public async Task<IReadOnlyList<ServiceExpiryRowDto>> GetExpiringServicesAsync(int? days, CancellationToken cancellationToken = default)
    {
        var today = clock.Today;
        var soonDays = await GetExpiringSoonDaysAsync(cancellationToken);
        var rows = await services.ListByExpiryAsync(today, today.AddDays(days ?? soonDays), cancellationToken);
        return rows.Select(r => ToRow(r, today, soonDays)).ToList();
    }

    public async Task<IReadOnlyList<ServiceExpiryRowDto>> GetExpiredServicesAsync(CancellationToken cancellationToken = default)
    {
        var today = clock.Today;
        var soonDays = await GetExpiringSoonDaysAsync(cancellationToken);
        var rows = await services.ListByExpiryAsync(null, today.AddDays(-1), cancellationToken);
        return rows.Select(r => ToRow(r, today, soonDays)).ToList();
    }

    public async Task<PagedResult<ServiceExpiryRowDto>> GetExpiryReportAsync(ExpiryQueryParameters query, CancellationToken cancellationToken = default)
    {
        var today = clock.Today;
        var soonDays = await GetExpiringSoonDaysAsync(cancellationToken);
        var (items, total) = await services.SearchAsync(query, today, soonDays, cancellationToken);

        return new PagedResult<ServiceExpiryRowDto>
        {
            Items = items.Select(r => ToRow(r, today, soonDays)).ToList(),
            Page = query.Page,
            PageSize = query.PageSize,
            TotalCount = total
        };
    }

    internal static ServiceExpiryRowDto ToRow(ClientServiceView row, DateOnly today, int soonDays)
    {
        var days = ServiceStatusCalculator.DaysRemaining(row.ExpiryDate, today);
        var status = ServiceStatusCalculator.GetStatus(days, soonDays);
        return new ServiceExpiryRowDto
        {
            ClientId = row.ClientId,
            ClientName = row.ClientName,
            Area = row.Area,
            PhoneNumber = row.PhoneNumber,
            EmailAddress = row.EmailAddress,
            AccountStatus = row.AccountStatus,
            AccountStatusLabel = ClientMapper.AccountStatusLabel(row.AccountStatus),
            ServiceType = row.ServiceType,
            OtherServiceId = row.OtherServiceId,
            OtherServiceName = row.OtherServiceName,
            ExpiryDate = row.ExpiryDate,
            DaysRemaining = days,
            Status = status,
            StatusLabel = ServiceStatusCalculator.ToLabel(status)
        };
    }

    private Task<int> GetExpiringSoonDaysAsync(CancellationToken cancellationToken) =>
        settings.GetIntAsync(SettingKeys.ReminderExpiringSoonDays, cancellationToken);
}
