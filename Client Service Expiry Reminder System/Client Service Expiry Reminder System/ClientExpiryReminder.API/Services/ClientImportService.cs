using System.ComponentModel.DataAnnotations;
using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.Repositories;
using Microsoft.EntityFrameworkCore;

namespace ClientExpiryReminder.API.Services;

public interface IClientImportService
{
    /// <summary>
    /// Adds the clients of an Excel file that are not in the system yet. Existing clients are never changed.
    /// With <paramref name="preview"/> nothing is saved; the result says what would happen.
    /// </summary>
    Task<ClientImportResultDto> ImportAsync(Stream file, bool preview, CancellationToken cancellationToken = default);
}

public class ClientImportService(
    IClientRepository clients,
    ISettingsService settings,
    IClock clock,
    ILogger<ClientImportService> logger) : IClientImportService
{
    public async Task<ClientImportResultDto> ImportAsync(Stream file, bool preview, CancellationToken cancellationToken = default)
    {
        var rows = ClientImportSheet.Read(file);

        // Deleted clients don't count, as when adding a client by hand.
        var existing = await clients.Query()
            .OrderBy(c => c.Id)
            .Select(c => new { c.ClientName, c.Area, c.EmailAddress, c.GpcbId })
            .ToListAsync(cancellationToken);
        var known = new KnownClients();
        foreach (var c in existing)
            known.Add(c.ClientName, c.Area, c.EmailAddress, c.GpcbId, $"{c.ClientName} (already in the system)");

        var today = clock.Today;
        var soonDays = await settings.GetIntAsync(SettingKeys.ReminderExpiringSoonDays, cancellationToken);
        var results = new List<ClientImportRowDto>();
        var added = new List<Client>();

        foreach (var row in rows)
        {
            var request = row.Request;
            var outcome = ClientImportOutcome.New;

            // Duplicates first: a client we already have needs no fixing in the file.
            var reason = known.FindDuplicate(request);
            if (reason is not null)
            {
                outcome = ClientImportOutcome.Duplicate;
            }
            else if (Validate(row) is { } problem)
            {
                outcome = ClientImportOutcome.Invalid;
                reason = problem;
            }
            else
            {
                var client = new Client();
                ClientMapper.Apply(request, client);
                added.Add(client);
                known.Add(client.ClientName, client.Area, client.EmailAddress, client.GpcbId,
                    $"{client.ClientName} (row {row.RowNumber} of this file)");
            }

            results.Add(new ClientImportRowDto
            {
                RowNumber = row.RowNumber,
                ClientName = request.ClientName,
                Area = request.Area,
                Outcome = outcome,
                Reason = reason
            });
        }

        if (!preview && added.Count > 0)
        {
            foreach (var client in added)
                await clients.AddAsync(client, cancellationToken);
            await clients.SaveChangesAsync(cancellationToken); // one transaction: all or none
            logger.LogInformation("{Count} clients imported from a file", added.Count);
        }

        return new ClientImportResultDto
        {
            Preview = preview,
            NewCount = added.Count,
            DuplicateCount = results.Count(r => r.Outcome == ClientImportOutcome.Duplicate),
            InvalidCount = results.Count(r => r.Outcome == ClientImportOutcome.Invalid),
            ExpiringSoonCount = added.Count(c => c.AllServices().Any(
                s => ServiceStatusCalculator.GetStatus(s.ExpiryDate, today, soonDays) == ServiceStatus.ExpiringSoon)),
            Rows = results
        };
    }

    /// <summary>The same rules as adding a client by hand. Null when the row is fine.</summary>
    private static string? Validate(ClientImportRow row)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(row.Request, new ValidationContext(row.Request), results, validateAllProperties: true);

        var messages = results.Select(r => r.ErrorMessage!)
            .Where(m => row.DateErrors.Count == 0 || m != ValidationMessages.AtLeastOneService)
            .Concat(row.DateErrors)
            .Distinct()
            .ToList();
        return messages.Count == 0 ? null : string.Join(" ", messages);
    }

    /// <summary>
    /// Clients already in the system or earlier in the file. A row is a duplicate when it has the same GPCB ID,
    /// the same email address, or the same name and area. Same name and area with two different GPCB IDs
    /// are separate units of one company. A shared phone number is fine: one person can look after many clients.
    /// </summary>
    private sealed class KnownClients
    {
        private readonly Dictionary<string, string> _byEmail = [];
        private readonly Dictionary<string, string> _byGpcbId = [];
        private readonly Dictionary<string, List<(string GpcbId, string Label)>> _byNameAndArea = [];

        public void Add(string name, string area, string email, string? gpcbId, string label)
        {
            _byEmail.TryAdd(EmailKey(email), label);

            var id = Key(gpcbId);
            if (id.Length > 0)
                _byGpcbId.TryAdd(id, label);

            var nameKey = NameKey(name, area);
            if (!_byNameAndArea.TryGetValue(nameKey, out var sameName))
                _byNameAndArea[nameKey] = sameName = [];
            sameName.Add((id, label));
        }

        public string? FindDuplicate(ClientSaveRequest request)
        {
            var id = Key(request.GpcbId);
            if (id.Length > 0 && _byGpcbId.TryGetValue(id, out var label))
                return $"Same GPCB ID as {label}.";

            if (_byEmail.TryGetValue(EmailKey(request.EmailAddress), out label))
                return $"Same email address as {label}.";

            if (_byNameAndArea.TryGetValue(NameKey(request.ClientName, request.Area), out var sameName))
            {
                foreach (var other in sameName)
                {
                    if (id.Length == 0 || other.GpcbId.Length == 0)
                        return $"Same name and area as {other.Label}.";
                }
            }
            return null;
        }

        private static string EmailKey(string email) => email.Trim().ToLowerInvariant();

        private static string NameKey(string name, string area) => $"{Key(name)}|{Key(area)}";

        /// <summary>Letters and digits only, so "ABC Pvt. Ltd," equals "Abc Pvt Ltd".</summary>
        private static string Key(string? text) =>
            new((text ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
    }
}
