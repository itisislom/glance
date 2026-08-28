using System.IO;
using System.Text.Json;
using Glance.Models;

namespace Glance.Services;

/// <summary>
/// Manages completely isolated local user profiles with dedicated storage,
/// speed dial shortcuts, settings, and WebView2 UserDataFolders (cookies, logins, cache).
/// </summary>
public static class ProfileService
{
    private static readonly string AppDataGlanceFolder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Glance");

    private static readonly string ProfilesRootDirectory =
        Path.Combine(AppDataGlanceFolder, "Profiles");

    private static readonly string ActiveProfileTrackingFile =
        Path.Combine(AppDataGlanceFolder, "active_profile.txt");

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true
    };

    private static readonly object _lock = new();
    private static UserProfile? _cachedActiveProfile;

    static ProfileService()
    {
        EnsureBaseDirectories();
    }

    private static void EnsureBaseDirectories()
    {
        Directory.CreateDirectory(AppDataGlanceFolder);
        Directory.CreateDirectory(ProfilesRootDirectory);
    }

    /// <summary>
    /// Scans the profiles directory and discovers all existing local profiles.
    /// If none exist, automatically provisions the Default profile and migrates legacy data.
    /// </summary>
    public static List<UserProfile> GetProfiles()
    {
        lock (_lock)
        {
            EnsureBaseDirectories();
            var profiles = new List<UserProfile>();

            var subDirs = Directory.GetDirectories(ProfilesRootDirectory);
            foreach (var dir in subDirs)
            {
                string metaFile = Path.Combine(dir, "profile.json");
                if (File.Exists(metaFile))
                {
                    try
                    {
                        string json = File.ReadAllText(metaFile);
                        var prof = JsonSerializer.Deserialize<UserProfile>(json, JsonOpts);
                        if (prof != null)
                        {
                            profiles.Add(prof);
                        }
                    }
                    catch { }
                }
            }

            if (profiles.Count == 0)
            {
                // Initialize default profile
                var defaultProf = CreateProfileInternal("Default", "👤", "#3B82F6", "default");
                MigrateLegacyDataIfPresent(defaultProf.Id);
                profiles.Add(defaultProf);
            }

            string activeId = GetActiveProfileId();
            foreach (var p in profiles)
            {
                p.IsActive = string.Equals(p.Id, activeId, StringComparison.OrdinalIgnoreCase);
            }

            return profiles.OrderByDescending(p => p.LastUsedAt).ToList();
        }
    }

    public static UserProfile GetActiveProfile()
    {
        lock (_lock)
        {
            if (_cachedActiveProfile != null)
                return _cachedActiveProfile;

            var profiles = GetProfiles();
            string activeId = GetActiveProfileId();

            var active = profiles.FirstOrDefault(p => string.Equals(p.Id, activeId, StringComparison.OrdinalIgnoreCase))
                         ?? profiles.FirstOrDefault()
                         ?? CreateProfileInternal("Default", "👤", "#3B82F6", "default");

            active.IsActive = true;
            _cachedActiveProfile = active;
            return active;
        }
    }

    public static string GetActiveProfileId()
    {
        try
        {
            if (File.Exists(ActiveProfileTrackingFile))
            {
                string id = File.ReadAllText(ActiveProfileTrackingFile).Trim();
                if (!string.IsNullOrWhiteSpace(id))
                    return id;
            }
        }
        catch { }

        return "default";
    }

    public static void SetActiveProfile(string profileId)
    {
        lock (_lock)
        {
            try
            {
                File.WriteAllText(ActiveProfileTrackingFile, profileId.Trim());
                _cachedActiveProfile = null;

                // Update LastUsedAt timestamp on profile
                string metaFile = Path.Combine(GetProfileDirectory(profileId), "profile.json");
                if (File.Exists(metaFile))
                {
                    string json = File.ReadAllText(metaFile);
                    var prof = JsonSerializer.Deserialize<UserProfile>(json, JsonOpts);
                    if (prof != null)
                    {
                        prof.LastUsedAt = DateTime.UtcNow;
                        File.WriteAllText(metaFile, JsonSerializer.Serialize(prof, JsonOpts));
                    }
                }
            }
            catch { }
        }
    }

    public static UserProfile CreateProfile(string name, string emoji = "👤", string colorHex = "#3B82F6")
    {
        lock (_lock)
        {
            string safeId = Guid.NewGuid().ToString("N")[..8];
            var prof = CreateProfileInternal(name, emoji, colorHex, safeId);
            return prof;
        }
    }

    public static void UpdateProfile(UserProfile profile)
    {
        lock (_lock)
        {
            string dir = GetProfileDirectory(profile.Id);
            Directory.CreateDirectory(dir);
            string metaFile = Path.Combine(dir, "profile.json");
            File.WriteAllText(metaFile, JsonSerializer.Serialize(profile, JsonOpts));

            if (string.Equals(GetActiveProfileId(), profile.Id, StringComparison.OrdinalIgnoreCase))
            {
                _cachedActiveProfile = profile;
            }
        }
    }

    public static string? SaveProfileCustomImage(string profileId, string sourceImagePath)
    {
        try
        {
            if (!File.Exists(sourceImagePath)) return null;

            string dir = GetProfileDirectory(profileId);
            Directory.CreateDirectory(dir);
            string targetPath = Path.Combine(dir, "avatar.png");
            File.Copy(sourceImagePath, targetPath, true);
            return targetPath;
        }
        catch
        {
            return null;
        }
    }

    private static UserProfile CreateProfileInternal(string name, string emoji, string colorHex, string id)
    {
        string dir = GetProfileDirectory(id);
        Directory.CreateDirectory(dir);
        Directory.CreateDirectory(Path.Combine(dir, "WebView2Data"));

        var profile = new UserProfile
        {
            Id = id,
            Name = string.IsNullOrWhiteSpace(name) ? "Profile" : name.Trim(),
            AvatarEmoji = string.IsNullOrWhiteSpace(emoji) ? "👤" : emoji,
            ColorHex = string.IsNullOrWhiteSpace(colorHex) ? "#3B82F6" : colorHex,
            CreatedAt = DateTime.UtcNow,
            LastUsedAt = DateTime.UtcNow
        };

        string metaFile = Path.Combine(dir, "profile.json");
        File.WriteAllText(metaFile, JsonSerializer.Serialize(profile, JsonOpts));

        // Create empty storage.json
        string storageFile = Path.Combine(dir, "storage.json");
        if (!File.Exists(storageFile))
        {
            File.WriteAllText(storageFile, "{}");
        }

        return profile;
    }

    public static bool DeleteProfile(string profileId)
    {
        lock (_lock)
        {
            var profiles = GetProfiles();
            if (profiles.Count <= 1)
                return false; // Cannot delete the only profile

            string dir = GetProfileDirectory(profileId);
            try
            {
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, true);
                }

                if (string.Equals(GetActiveProfileId(), profileId, StringComparison.OrdinalIgnoreCase))
                {
                    var fallback = profiles.FirstOrDefault(p => !string.Equals(p.Id, profileId, StringComparison.OrdinalIgnoreCase));
                    if (fallback != null)
                    {
                        SetActiveProfile(fallback.Id);
                    }
                }

                _cachedActiveProfile = null;
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    public static string GetProfileDirectory(string profileId)
    {
        return Path.Combine(ProfilesRootDirectory, profileId);
    }

    public static string GetActiveProfileStorageFile()
    {
        var active = GetActiveProfile();
        string dir = GetProfileDirectory(active.Id);
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "storage.json");
    }

    public static string GetActiveProfileWebView2Folder()
    {
        var active = GetActiveProfile();
        string dir = Path.Combine(GetProfileDirectory(active.Id), "WebView2Data");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void MigrateLegacyDataIfPresent(string targetProfileId)
    {
        try
        {
            string legacyStorage = Path.Combine(AppDataGlanceFolder, "local_storage.json");
            string targetStorage = Path.Combine(GetProfileDirectory(targetProfileId), "storage.json");

            if (File.Exists(legacyStorage) && !File.Exists(targetStorage))
            {
                File.Copy(legacyStorage, targetStorage, true);
            }

            string legacyUserData = Path.Combine(AppDataGlanceFolder, "User Data");
            string targetUserData = Path.Combine(GetProfileDirectory(targetProfileId), "WebView2Data");

            if (Directory.Exists(legacyUserData) && (!Directory.Exists(targetUserData) || Directory.GetFileSystemEntries(targetUserData).Length == 0))
            {
                CopyDirectoryRecursive(legacyUserData, targetUserData);
            }
        }
        catch { }
    }

    private static void CopyDirectoryRecursive(string sourceDir, string targetDir)
    {
        Directory.CreateDirectory(targetDir);
        foreach (var file in Directory.GetFiles(sourceDir))
        {
            try
            {
                File.Copy(file, Path.Combine(targetDir, Path.GetFileName(file)), true);
            }
            catch { }
        }
        foreach (var sub in Directory.GetDirectories(sourceDir))
        {
            try
            {
                CopyDirectoryRecursive(sub, Path.Combine(targetDir, Path.GetFileName(sub)));
            }
            catch { }
        }
    }
}
