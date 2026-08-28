using System.IO;
using System.Text.Json;

namespace Glance.Services;

public enum EngineType
{
    Chromium,
    Gecko
}

public enum SearchEngineType
{
    Google,
    Yandex,
    DuckDuckGo,
    Bing,
    Ecosia
}

public class AppSettings
{
    public EngineType Engine { get; set; } = EngineType.Chromium;
    public bool EngineSelected { get; set; } = false;
    public bool DpiBypassEnabled { get; set; } = true;
    public SearchEngineType SearchEngine { get; set; } = SearchEngineType.Google;
    public AppLanguage Language { get; set; } = AppLanguage.English;
}

/// <summary>
/// Persists user settings to %APPDATA%/Glance/settings.json.
/// </summary>
public static class SettingsService
{
    private static readonly string AppDataFolder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Glance");

    private static readonly string SettingsFile =
        Path.Combine(AppDataFolder, "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private static AppSettings? _cached;

    public static AppSettings Load()
    {
        if (_cached != null) return _cached;

        try
        {
            if (File.Exists(SettingsFile))
            {
                string json = File.ReadAllText(SettingsFile);
                _cached = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
                return _cached;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Glance] Failed to load settings: {ex.Message}");
        }

        _cached = new AppSettings();
        return _cached;
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(AppDataFolder);
            string json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(SettingsFile, json);
            _cached = settings;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Glance] Failed to save settings: {ex.Message}");
        }
    }

    public static void SetEngine(EngineType engine)
    {
        var settings = Load();
        settings.Engine = engine;
        settings.EngineSelected = true;
        Save(settings);
    }

    public static void SetSearchEngine(SearchEngineType searchEngine)
    {
        var settings = Load();
        settings.SearchEngine = searchEngine;
        Save(settings);
    }

    public static string GetSearchUrl(string query, SearchEngineType? engineType = null)
    {
        var type = engineType ?? Load().SearchEngine;
        string encoded = Uri.EscapeDataString(query);
        return type switch
        {
            SearchEngineType.Google => $"https://www.google.com/search?q={encoded}",
            SearchEngineType.Yandex => $"https://ya.ru/search/?text={encoded}",
            SearchEngineType.DuckDuckGo => $"https://duckduckgo.com/?q={encoded}",
            SearchEngineType.Bing => $"https://www.bing.com/search?q={encoded}",
            SearchEngineType.Ecosia => $"https://www.ecosia.org/search?q={encoded}",
            _ => $"https://www.google.com/search?q={encoded}"
        };
    }

    public static string GetHomeUrl(SearchEngineType? engineType = null)
    {
        var type = engineType ?? Load().SearchEngine;
        return type switch
        {
            SearchEngineType.Google => "https://www.google.com",
            SearchEngineType.Yandex => "https://ya.ru",
            SearchEngineType.DuckDuckGo => "https://duckduckgo.com",
            SearchEngineType.Bing => "https://www.bing.com",
            SearchEngineType.Ecosia => "https://www.ecosia.org",
            _ => "https://www.google.com"
        };
    }

    public static string GetSearchEngineName(SearchEngineType? engineType = null)
    {
        var type = engineType ?? Load().SearchEngine;
        return type switch
        {
            SearchEngineType.Google => "Google",
            SearchEngineType.Yandex => "Yandex",
            SearchEngineType.DuckDuckGo => "DuckDuckGo",
            SearchEngineType.Bing => "Bing",
            SearchEngineType.Ecosia => "Ecosia",
            _ => "Google"
        };
    }

    public static void SetDpiBypass(bool enabled)
    {
        var settings = Load();
        settings.DpiBypassEnabled = enabled;
        Save(settings);
    }
}
