using System.IO;
using System.Text.Json;
using Glance.Models;

namespace Glance.Services;

/// <summary>
/// Provides a persistent, thread-safe LocalStorage Key-Value storage engine
/// for the Glance Browser, persisted at %APPDATA%/Glance/local_storage.json.
/// </summary>
public static class LocalStorageService
{
    private static readonly string AppDataFolder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Glance");

    private static string StorageFile => ProfileService.GetActiveProfileStorageFile();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private static readonly object _lock = new();
    private static Dictionary<string, string>? _cache;

    public static void ReloadForActiveProfile()
    {
        lock (_lock)
        {
            _cache = null;
            EnsureLoaded();
        }
    }

    private static void EnsureLoaded()
    {
        if (_cache != null) return;

        lock (_lock)
        {
            if (_cache != null) return;

            try
            {
                string file = StorageFile;
                if (File.Exists(file))
                {
                    string json = File.ReadAllText(file);
                    _cache = JsonSerializer.Deserialize<Dictionary<string, string>>(json, JsonOptions) ?? [];
                    return;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Glance LocalStorage] Error loading: {ex.Message}");
            }

            _cache = [];
        }
    }

    private static void Flush()
    {
        lock (_lock)
        {
            if (_cache == null) return;

            try
            {
                string file = StorageFile;
                string dir = Path.GetDirectoryName(file)!;
                Directory.CreateDirectory(dir);
                string json = JsonSerializer.Serialize(_cache, JsonOptions);
                File.WriteAllText(file, json);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Glance LocalStorage] Error saving: {ex.Message}");
            }
        }
    }

    public static void SetString(string key, string value)
    {
        EnsureLoaded();
        lock (_lock)
        {
            _cache![key] = value;
            Flush();
        }
    }

    public static string GetString(string key, string defaultValue = "")
    {
        EnsureLoaded();
        lock (_lock)
        {
            return _cache!.TryGetValue(key, out var val) ? val : defaultValue;
        }
    }

    public static void Set<T>(string key, T value)
    {
        EnsureLoaded();
        string json = JsonSerializer.Serialize(value, JsonOptions);
        SetString(key, json);
    }

    public static T? Get<T>(string key, T? defaultValue = default)
    {
        EnsureLoaded();
        lock (_lock)
        {
            if (!_cache!.TryGetValue(key, out var val) || string.IsNullOrEmpty(val))
                return defaultValue;

            try
            {
                return JsonSerializer.Deserialize<T>(val, JsonOptions) ?? defaultValue;
            }
            catch
            {
                return defaultValue;
            }
        }
    }

    public static bool ContainsKey(string key)
    {
        EnsureLoaded();
        lock (_lock)
        {
            return _cache!.ContainsKey(key);
        }
    }

    public static bool Remove(string key)
    {
        EnsureLoaded();
        lock (_lock)
        {
            bool removed = _cache!.Remove(key);
            if (removed) Flush();
            return removed;
        }
    }

    public static void Clear()
    {
        EnsureLoaded();
        lock (_lock)
        {
            _cache!.Clear();
            Flush();
        }
    }

    public static IReadOnlyList<string> GetAllKeys()
    {
        EnsureLoaded();
        lock (_lock)
        {
            return _cache!.Keys.ToList();
        }
    }

    // ═══════════════════════════════════════════════════════════
    // Speed Dial / Quick Shortcuts
    // ═══════════════════════════════════════════════════════════

    private const string ShortcutsKey = "glance_speed_dial_shortcuts_v2";

    public static List<QuickShortcut> GetShortcuts()
    {
        var list = Get<List<QuickShortcut>>(ShortcutsKey);
        return list ?? [];
    }

    public static void SaveShortcuts(List<QuickShortcut> shortcuts)
    {
        Set(ShortcutsKey, shortcuts);
    }

    public static void AddShortcut(QuickShortcut shortcut)
    {
        var list = GetShortcuts();
        list.Add(shortcut);
        SaveShortcuts(list);
    }

    public static void DeleteShortcut(Guid id)
    {
        var list = GetShortcuts();
        list.RemoveAll(s => s.Id == id);
        SaveShortcuts(list);
    }

    public static void UpdateShortcut(QuickShortcut shortcut)
    {
        var list = GetShortcuts();
        int index = list.FindIndex(s => s.Id == shortcut.Id);
        if (index >= 0)
        {
            list[index] = shortcut;
            SaveShortcuts(list);
        }
    }

    // ═══════════════════════════════════════════════════════════
    // 24-Hour Recent Tabs / History Log
    // ═══════════════════════════════════════════════════════════

    private const string HistoryKey = "glance_recent_history_24h";

    public static List<HistoryEntry> GetRecentHistory24h()
    {
        var cutoff = DateTime.UtcNow.AddHours(-24);
        var list = Get<List<HistoryEntry>>(HistoryKey) ?? [];
        
        // Filter only last 24 hours and sort by latest visit
        var recent = list.Where(h => h.VisitedAt >= cutoff)
                         .OrderByDescending(h => h.VisitedAt)
                         .ToList();

        if (recent.Count != list.Count)
        {
            Set(HistoryKey, recent);
        }

        return recent;
    }

    public static void AddHistoryEntry(string title, string url)
    {
        if (string.IsNullOrWhiteSpace(url) || 
            url.Equals("glance://newtab", StringComparison.OrdinalIgnoreCase) ||
            url.Equals("about:blank", StringComparison.OrdinalIgnoreCase))
            return;

        var list = GetRecentHistory24h();

        // Remove existing entry for same URL so we bring it to the top with fresh timestamp
        list.RemoveAll(h => string.Equals(h.Url.TrimEnd('/'), url.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));

        string cleanTitle = string.IsNullOrWhiteSpace(title) || title == "New Tab" ? url : title;

        list.Insert(0, new HistoryEntry
        {
            Title = cleanTitle,
            Url = url,
            VisitedAt = DateTime.UtcNow
        });

        // Limit to 100 recent entries
        if (list.Count > 100)
        {
            list = list.Take(100).ToList();
        }

        Set(HistoryKey, list);
    }

    public static void ClearHistory()
    {
        Remove(HistoryKey);
    }

    // ═══════════════════════════════════════════════════════════
    // Extensions Configuration
    // ═══════════════════════════════════════════════════════════

    private const string PinnedExtensionsKey = "glance_pinned_extensions_v1";
    private const string InstalledExtensionsKey = "glance_installed_extensions_v1";

    public static HashSet<string> GetPinnedExtensionIds()
    {
        var list = Get<List<string>>(PinnedExtensionsKey);
        return list != null ? new HashSet<string>(list) : [];
    }

    public static void SavePinnedExtensionIds(IEnumerable<string> ids)
    {
        Set(PinnedExtensionsKey, ids.ToList());
    }

    public static HashSet<string> GetInstalledExtensionDirs()
    {
        var list = Get<List<string>>(InstalledExtensionsKey);
        return list != null ? new HashSet<string>(list) : [];
    }

    public static void SaveInstalledExtensionDirs(IEnumerable<string> dirs)
    {
        Set(InstalledExtensionsKey, dirs.ToList());
    }
}
