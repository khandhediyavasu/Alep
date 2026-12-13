using System.Globalization;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ClientExpiryReminder.API.Services;

/// <summary>
/// Typed, cached access to <c>ApplicationSettings</c>. Values are cached for a few minutes
/// (the background job reads them every minute) and the cache is cleared on every write.
/// Missing rows fall back to the defaults in <see cref="SettingKeys"/>.
/// </summary>
public interface ISettingsService
{
    Task<IReadOnlyDictionary<string, string>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<string> GetStringAsync(string name, CancellationToken cancellationToken = default);
    Task<int> GetIntAsync(string name, CancellationToken cancellationToken = default);
    Task<bool> GetBoolAsync(string name, CancellationToken cancellationToken = default);

    /// <summary>Parses a comma-separated list of integers (e.g. "30,15,7,3,1,0"), sorted descending, distinct.</summary>
    Task<IReadOnlyList<int>> GetIntListAsync(string name, CancellationToken cancellationToken = default);

    Task SetAsync(string name, string value, CancellationToken cancellationToken = default);

    /// <summary>Writes several settings in one save (all or nothing).</summary>
    Task SetManyAsync(IReadOnlyDictionary<string, string> values, CancellationToken cancellationToken = default);
}

public class SettingsService(IRepository<ApplicationSetting> repository, IMemoryCache cache) : ISettingsService
{
    private const string CacheKey = "ApplicationSettings:All";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);

    public async Task<IReadOnlyDictionary<string, string>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        if (cache.TryGetValue(CacheKey, out IReadOnlyDictionary<string, string>? cached) && cached is not null)
            return cached;

        var rows = await repository.Query()
            .ToDictionaryAsync(s => s.SettingName, s => s.SettingValue, StringComparer.OrdinalIgnoreCase, cancellationToken);

        // Fill gaps with defaults so callers never see a missing key.
        foreach (var definition in SettingKeys.Definitions)
            rows.TryAdd(definition.Name, definition.DefaultValue);

        cache.Set(CacheKey, (IReadOnlyDictionary<string, string>)rows, CacheDuration);
        return rows;
    }

    public async Task<string> GetStringAsync(string name, CancellationToken cancellationToken = default)
    {
        var all = await GetAllAsync(cancellationToken);
        return all.TryGetValue(name, out var value) ? value : SettingKeys.DefaultFor(name);
    }

    public async Task<int> GetIntAsync(string name, CancellationToken cancellationToken = default)
    {
        var value = await GetStringAsync(name, cancellationToken);
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
            return result;

        return int.Parse(SettingKeys.DefaultFor(name), CultureInfo.InvariantCulture);
    }

    public async Task<bool> GetBoolAsync(string name, CancellationToken cancellationToken = default)
    {
        var value = await GetStringAsync(name, cancellationToken);
        return bool.TryParse(value, out var result) ? result : bool.Parse(SettingKeys.DefaultFor(name));
    }

    public async Task<IReadOnlyList<int>> GetIntListAsync(string name, CancellationToken cancellationToken = default)
    {
        var value = await GetStringAsync(name, cancellationToken);
        var parsed = ParseIntList(value);
        return parsed.Count > 0 ? parsed : ParseIntList(SettingKeys.DefaultFor(name));
    }

    public Task SetAsync(string name, string value, CancellationToken cancellationToken = default) =>
        SetManyAsync(new Dictionary<string, string> { [name] = value }, cancellationToken);

    public async Task SetManyAsync(IReadOnlyDictionary<string, string> values, CancellationToken cancellationToken = default)
    {
        var names = values.Keys.ToList();
        var existing = await repository.Query().AsTracking()
            .Where(s => names.Contains(s.SettingName))
            .ToListAsync(cancellationToken);

        foreach (var (name, value) in values)
        {
            var setting = existing.FirstOrDefault(s => s.SettingName.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (setting is not null)
            {
                setting.SettingValue = value;
                continue;
            }

            var definition = SettingKeys.Definitions.FirstOrDefault(d => d.Name == name)
                ?? throw BusinessValidationException.ForField("settingName", $"Unknown setting '{name}'.");
            await repository.AddAsync(new ApplicationSetting
            {
                SettingName = definition.Name,
                SettingValue = value,
                Description = definition.Description
            }, cancellationToken);
        }

        await repository.SaveChangesAsync(cancellationToken);
        cache.Remove(CacheKey);
    }

    private static List<int> ParseIntList(string value) =>
        value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : -1)
            .Where(n => n >= 0)
            .Distinct()
            .OrderDescending()
            .ToList();
}
