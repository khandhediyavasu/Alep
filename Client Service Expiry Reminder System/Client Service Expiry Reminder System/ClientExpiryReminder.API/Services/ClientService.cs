using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.Repositories;

namespace ClientExpiryReminder.API.Services;

public interface IClientService
{
    Task<PagedResult<ClientDto>> GetClientsAsync(ClientQueryParameters query, CancellationToken cancellationToken = default);
    Task<ClientDto> GetClientAsync(int id, CancellationToken cancellationToken = default);
    Task<ClientDto> CreateClientAsync(ClientSaveRequest request, CancellationToken cancellationToken = default);
    Task<ClientDto> UpdateClientAsync(int id, ClientSaveRequest request, CancellationToken cancellationToken = default);
    Task DeleteClientAsync(int id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<string>> GetAreasAsync(CancellationToken cancellationToken = default);
}

public class ClientService(
    IClientRepository clients,
    ISettingsService settings,
    IClock clock,
    ILogger<ClientService> logger) : IClientService
{
    public async Task<PagedResult<ClientDto>> GetClientsAsync(ClientQueryParameters query, CancellationToken cancellationToken = default)
    {
        var today = clock.Today;
        var soonDays = await GetExpiringSoonDaysAsync(cancellationToken);

        var (items, total) = await clients.SearchAsync(query, today, soonDays, cancellationToken);

        return new PagedResult<ClientDto>
        {
            Items = items.Select(c => ClientMapper.ToDto(c, today, soonDays)).ToList(),
            Page = query.Page,
            PageSize = query.PageSize,
            TotalCount = total
        };
    }

    public async Task<ClientDto> GetClientAsync(int id, CancellationToken cancellationToken = default)
    {
        var client = await clients.GetActiveAsync(id, cancellationToken)
                     ?? throw NotFoundException.For("Client", id);
        return ClientMapper.ToDto(client, clock.Today, await GetExpiringSoonDaysAsync(cancellationToken));
    }

    public async Task<ClientDto> CreateClientAsync(ClientSaveRequest request, CancellationToken cancellationToken = default)
    {
        await EnsureEmailIsFreeAsync(clients, request.EmailAddress, null, cancellationToken);

        var client = new Client();
        ClientMapper.Apply(request, client);

        await clients.AddAsync(client, cancellationToken);
        await clients.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Client {ClientId} '{ClientName}' created", client.Id, client.ClientName);
        return ClientMapper.ToDto(client, clock.Today, await GetExpiringSoonDaysAsync(cancellationToken));
    }

    public async Task<ClientDto> UpdateClientAsync(int id, ClientSaveRequest request, CancellationToken cancellationToken = default)
    {
        var client = await clients.GetForUpdateAsync(id, cancellationToken)
                     ?? throw NotFoundException.For("Client", id);

        // Only when the email changes, so clients that already shared one can still be edited.
        if (!string.Equals(client.EmailAddress, request.EmailAddress.Trim(), StringComparison.OrdinalIgnoreCase))
            await EnsureEmailIsFreeAsync(clients, request.EmailAddress, id, cancellationToken);

        ClientMapper.Apply(request, client);
        await clients.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Client {ClientId} '{ClientName}' updated", client.Id, client.ClientName);
        return ClientMapper.ToDto(client, clock.Today, await GetExpiringSoonDaysAsync(cancellationToken));
    }

    /// <summary>Soft delete: the client disappears from lists, dashboards, reports and reminders; history is kept.</summary>
    public async Task DeleteClientAsync(int id, CancellationToken cancellationToken = default)
    {
        var client = await clients.GetForUpdateAsync(id, cancellationToken)
                     ?? throw NotFoundException.For("Client", id);

        client.IsActive = false;
        await clients.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Client {ClientId} '{ClientName}' deleted (soft)", client.Id, client.ClientName);
    }

    public Task<IReadOnlyList<string>> GetAreasAsync(CancellationToken cancellationToken = default) =>
        clients.GetAreasAsync(cancellationToken);

    /// <summary>Two clients cannot have the same email address (deleted clients don't count).</summary>
    internal static async Task EnsureEmailIsFreeAsync(
        IClientRepository clients, string emailAddress, int? exceptId, CancellationToken cancellationToken)
    {
        if (await clients.GetNameByEmailAsync(emailAddress, exceptId, cancellationToken) is { } name)
            throw BusinessValidationException.ForField("emailAddress", $"This email address is already used by {name}.");
    }

    private Task<int> GetExpiringSoonDaysAsync(CancellationToken cancellationToken) =>
        settings.GetIntAsync(SettingKeys.ReminderExpiringSoonDays, cancellationToken);
}
