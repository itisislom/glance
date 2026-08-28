using System.Text.Json.Serialization;

namespace Glance.Models;

/// <summary>
/// Represents a local user profile containing completely isolated website data,
/// cookies, logins, shortcuts, and preferences.
/// </summary>
public class UserProfile
{
    public string Id { get; set; } = "default";
    public string Name { get; set; } = "Default";
    public string AvatarEmoji { get; set; } = "👤";
    public string? AvatarImagePath { get; set; }
    public string ColorHex { get; set; } = "#3B82F6";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastUsedAt { get; set; } = DateTime.UtcNow;

    [JsonIgnore]
    public bool IsActive { get; set; } = false;
}
