namespace Glance.Models;

/// <summary>
/// Represents a user-defined speed dial shortcut / bookmark on the New Tab home page.
/// </summary>
public class QuickShortcut
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string? IconUrl { get; set; }
}
