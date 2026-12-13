namespace ClientExpiryReminder.API.Models;

/// <summary>A business setting editable from the Settings page. Never holds secrets.</summary>
public class ApplicationSetting : IHasUpdatedAt
{
    public int Id { get; set; }
    public string SettingName { get; set; } = string.Empty;
    public string SettingValue { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime UpdatedAt { get; set; }
}
