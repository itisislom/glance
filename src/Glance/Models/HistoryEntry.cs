using System.Text.Json.Serialization;

namespace Glance.Models;

/// <summary>
/// Represents a visited page entry in the 24-hour history log.
/// </summary>
public class HistoryEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public DateTime VisitedAt { get; set; } = DateTime.UtcNow;

    [JsonIgnore]
    public string Host
    {
        get
        {
            try
            {
                var uri = new Uri(Url.StartsWith("http") ? Url : "https://" + Url);
                return uri.Host;
            }
            catch
            {
                return Url;
            }
        }
    }

    [JsonIgnore]
    public string RelativeTime
    {
        get
        {
            var diff = DateTime.UtcNow - VisitedAt;
            if (diff.TotalMinutes < 1) return "Just now";
            if (diff.TotalMinutes < 60) return $"{(int)diff.TotalMinutes}m ago";
            if (diff.TotalHours < 24) return $"{(int)diff.TotalHours}h ago";
            return VisitedAt.ToLocalTime().ToString("g");
        }
    }
}
