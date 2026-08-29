using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Windows;
using Glance.Helpers;
using Glance.Models;
using Microsoft.Web.WebView2.Core;

namespace Glance.Services;

/// <summary>
/// Manages installed browser extensions, lifecycle, Web Store installation, and toolbar pinning.
/// </summary>
public class ExtensionService
{
    private static readonly HttpClient HttpClient = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 10,
        ConnectTimeout = TimeSpan.FromSeconds(20)
    })
    {
        DefaultRequestHeaders =
        {
            { "User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36" }
        }
    };

    public static string ExtensionsBaseDirectory
    {
        get
        {
            string profileDir = ProfileService.GetProfileDirectory(ProfileService.GetActiveProfileId());
            string extDir = Path.Combine(profileDir, "Extensions");
            Directory.CreateDirectory(extDir);
            return extDir;
        }
    }

    private CoreWebView2Profile? _profile;
    private readonly Dictionary<string, CoreWebView2BrowserExtension> _nativeExtensions = new();

    public ObservableCollection<ExtensionModel> Extensions { get; } = [];
    public ObservableCollection<ExtensionModel> PinnedExtensions { get; } = [];

    public event EventHandler? ExtensionsChanged;

    public async Task InitializeAsync(CoreWebView2Profile profile)
    {
        _profile = profile;
        string baseDir = ExtensionsBaseDirectory;

        Extensions.Clear();
        PinnedExtensions.Clear();
        _nativeExtensions.Clear();

        var pinnedIds = LocalStorageService.GetPinnedExtensionIds();
        var savedDirs = LocalStorageService.GetInstalledExtensionDirs();

        // Also check any directories in ExtensionsBaseDirectory
        foreach (var dir in Directory.GetDirectories(baseDir))
        {
            savedDirs.Add(dir);
        }

        // Register each directory with the WebView2 profile
        foreach (var dir in savedDirs)
        {
            if (Directory.Exists(dir) && File.Exists(Path.Combine(dir, "manifest.json")))
            {
                try
                {
                    var nativeExt = await _profile.AddBrowserExtensionAsync(dir);
                    if (nativeExt != null)
                    {
                        _nativeExtensions[nativeExt.Id] = nativeExt;
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[ExtensionService] Load error for {dir}: {ex.Message}");
                }
            }
        }

        // Fetch all active browser extensions from profile
        try
        {
            var profileExtensions = await _profile.GetBrowserExtensionsAsync();
            foreach (var native in profileExtensions)
            {
                _nativeExtensions[native.Id] = native;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[ExtensionService] GetBrowserExtensionsAsync error: {ex.Message}");
        }

        // Scan all folders in baseDir and savedDirs to construct models
        var validDirs = savedDirs.Where(d => Directory.Exists(d) && File.Exists(Path.Combine(d, "manifest.json"))).ToList();

        foreach (var dir in validDirs)
        {
            try
            {
                var model = await CrxExtractor.ParseFromDirectoryAsync(dir);
                if (model == null) continue;

                // Match with native extension
                var matchingNative = _nativeExtensions.Values.FirstOrDefault(n =>
                    string.Equals(n.Name, model.Name, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(n.Id, model.Id, StringComparison.OrdinalIgnoreCase));

                if (matchingNative != null)
                {
                    model.Id = matchingNative.Id;
                    model.IsEnabled = matchingNative.IsEnabled;
                }

                model.IsPinned = pinnedIds.Contains(model.Id);
                model.InstallDirectory = dir;

                if (!Extensions.Any(e => e.Id == model.Id))
                {
                    Extensions.Add(model);
                    if (model.IsPinned && model.IsEnabled)
                    {
                        PinnedExtensions.Add(model);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ExtensionService] Error parsing {dir}: {ex.Message}");
            }
        }

        SaveCurrentDirectories();
        ExtensionsChanged?.Invoke(this, EventArgs.Empty);
    }

    private static bool IsInternalSystemExtension(CoreWebView2BrowserExtension ext)
    {
        if (string.IsNullOrWhiteSpace(ext.Name)) return true;
        string name = ext.Name.ToLowerInvariant();
        return name.Contains("microsoft") || 
               name.Contains("pdf viewer") || 
               name.Contains("edge") || 
               name.StartsWith("chromium ") ||
               ext.Id.StartsWith("pkedc", StringComparison.OrdinalIgnoreCase) ||
               ext.Id.StartsWith("mhjfb", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Installs an extension from a local .crx or .zip file.
    /// </summary>
    public async Task<ExtensionModel?> InstallFromCrxAsync(string crxFilePath)
    {
        if (_profile == null || !File.Exists(crxFilePath)) return null;

        string tempFolder = Path.Combine(Path.GetTempPath(), "Glance_Ext_" + Guid.NewGuid().ToString("N"));
        try
        {
            var preview = await CrxExtractor.ExtractAndParseAsync(crxFilePath, tempFolder);
            if (preview == null) return null;

            string targetDir = Path.Combine(ExtensionsBaseDirectory, preview.Id);
            CopyDirectory(tempFolder, targetDir);
            try { Directory.Delete(tempFolder, true); } catch { }

            var nativeExt = await _profile.AddBrowserExtensionAsync(targetDir);
            if (nativeExt != null)
            {
                _nativeExtensions[nativeExt.Id] = nativeExt;
            }

            var model = await CrxExtractor.ParseFromDirectoryAsync(targetDir);
            if (model != null)
            {
                if (nativeExt != null)
                {
                    model.Id = nativeExt.Id;
                    model.IsEnabled = nativeExt.IsEnabled;
                }
                model.IsPinned = true;

                // Remove existing if any
                var existing = Extensions.FirstOrDefault(e => e.Id == model.Id);
                if (existing != null)
                {
                    Extensions.Remove(existing);
                    PinnedExtensions.Remove(existing);
                }

                Extensions.Add(model);
                if (model.IsEnabled)
                {
                    PinnedExtensions.Add(model);
                }

                var pinnedIds = Extensions.Where(e => e.IsPinned).Select(e => e.Id);
                LocalStorageService.SavePinnedExtensionIds(pinnedIds);

                SaveCurrentDirectories();
                ExtensionsChanged?.Invoke(this, EventArgs.Empty);
                return model;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[ExtensionService] InstallFromCrxAsync error: {ex}");
            throw;
        }
        finally
        {
            if (Directory.Exists(tempFolder))
            {
                try { Directory.Delete(tempFolder, true); } catch { }
            }
        }

        return null;
    }

    /// <summary>
    /// Installs an extension from an unpacked folder.
    /// </summary>
    public async Task<ExtensionModel?> InstallFromFolderAsync(string folderPath)
    {
        if (_profile == null || !Directory.Exists(folderPath)) return null;

        var model = await CrxExtractor.ParseFromDirectoryAsync(folderPath);
        if (model == null)
        {
            throw new InvalidOperationException("Selected folder does not contain a valid manifest.json file.");
        }

        try
        {
            // Copy folder into internal extensions repository
            string targetDir = Path.Combine(ExtensionsBaseDirectory, model.Id);
            if (!string.Equals(Path.GetFullPath(folderPath).TrimEnd('\\'), Path.GetFullPath(targetDir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                if (Directory.Exists(targetDir))
                {
                    Directory.Delete(targetDir, true);
                }
                CopyDirectory(folderPath, targetDir);
                model.InstallDirectory = targetDir;
            }

            var nativeExt = await _profile.AddBrowserExtensionAsync(model.InstallDirectory);
            if (nativeExt != null)
            {
                _nativeExtensions[nativeExt.Id] = nativeExt;
                model.Id = nativeExt.Id;
                model.IsEnabled = nativeExt.IsEnabled;
            }
            model.IsPinned = true;

            var existing = Extensions.FirstOrDefault(e => e.Id == model.Id);
            if (existing != null)
            {
                Extensions.Remove(existing);
                PinnedExtensions.Remove(existing);
            }

            Extensions.Add(model);
            if (model.IsEnabled)
            {
                PinnedExtensions.Add(model);
            }

            var pinnedIds = Extensions.Where(e => e.IsPinned).Select(e => e.Id);
            LocalStorageService.SavePinnedExtensionIds(pinnedIds);

            SaveCurrentDirectories();
            ExtensionsChanged?.Invoke(this, EventArgs.Empty);
            return model;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[ExtensionService] InstallFromFolderAsync error: {ex}");
            throw;
        }
    }

    /// <summary>
    /// Installs an extension directly from a Chrome Web Store URL.
    /// </summary>
    public async Task<ExtensionModel?> InstallFromWebStoreUrlAsync(string url)
    {
        string? extensionId = ExtractWebStoreExtensionId(url);
        if (string.IsNullOrEmpty(extensionId))
        {
            throw new InvalidOperationException("Could not extract a valid Chrome Web Store extension ID from the provided URL.");
        }

        string downloadUrl = $"https://clients2.google.com/service/update2/crx?response=redirect&prodversion=130.0&acceptformat=crx2,crx3&x=id%3D{extensionId}%26uc";
        string tempCrx = Path.Combine(Path.GetTempPath(), $"{extensionId}.crx");

        try
        {
            var response = await HttpClient.GetAsync(downloadUrl);
            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException($"Chrome Web Store returned HTTP {(int)response.StatusCode}: {response.ReasonPhrase}");
            }

            byte[] crxData = await response.Content.ReadAsByteArrayAsync();
            if (crxData.Length == 0)
            {
                throw new InvalidDataException("Downloaded CRX package is empty.");
            }
            await File.WriteAllBytesAsync(tempCrx, crxData);

            return await InstallFromCrxAsync(tempCrx);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[ExtensionService] InstallFromWebStoreUrlAsync error: {ex}");
            throw;
        }
        finally
        {
            if (File.Exists(tempCrx))
            {
                try { File.Delete(tempCrx); } catch { }
            }
        }
    }

    public async Task ToggleExtensionAsync(string extensionId, bool isEnabled)
    {
        var model = Extensions.FirstOrDefault(e => e.Id == extensionId);
        if (model == null) return;

        model.IsEnabled = isEnabled;

        if (_nativeExtensions.TryGetValue(extensionId, out var nativeExt))
        {
            try
            {
                await nativeExt.EnableAsync(isEnabled);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ExtensionService] EnableAsync error: {ex.Message}");
            }
        }

        // Update pinned visibility
        if (model.IsPinned)
        {
            if (isEnabled && !PinnedExtensions.Contains(model))
            {
                PinnedExtensions.Add(model);
            }
            else if (!isEnabled)
            {
                PinnedExtensions.Remove(model);
            }
        }

        ExtensionsChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task RemoveExtensionAsync(string extensionId)
    {
        var model = Extensions.FirstOrDefault(e => e.Id == extensionId);
        if (model == null) return;

        if (_nativeExtensions.TryGetValue(extensionId, out var nativeExt))
        {
            try
            {
                await nativeExt.RemoveAsync();
                _nativeExtensions.Remove(extensionId);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ExtensionService] RemoveAsync error: {ex.Message}");
            }
        }

        Extensions.Remove(model);
        PinnedExtensions.Remove(model);

        // Delete directory from disk
        if (Directory.Exists(model.InstallDirectory))
        {
            try
            {
                Directory.Delete(model.InstallDirectory, true);
            }
            catch { }
        }

        var pinnedIds = LocalStorageService.GetPinnedExtensionIds();
        pinnedIds.Remove(extensionId);
        LocalStorageService.SavePinnedExtensionIds(pinnedIds);

        SaveCurrentDirectories();
        ExtensionsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void TogglePinExtension(string extensionId)
    {
        var model = Extensions.FirstOrDefault(e => e.Id == extensionId);
        if (model == null) return;

        model.IsPinned = !model.IsPinned;

        if (model.IsPinned && model.IsEnabled)
        {
            if (!PinnedExtensions.Contains(model))
            {
                PinnedExtensions.Add(model);
            }
        }
        else
        {
            PinnedExtensions.Remove(model);
        }

        var pinnedIds = Extensions.Where(e => e.IsPinned).Select(e => e.Id);
        LocalStorageService.SavePinnedExtensionIds(pinnedIds);

        ExtensionsChanged?.Invoke(this, EventArgs.Empty);
    }

    public static string? ExtractWebStoreExtensionId(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;

        // Match standard 32-char lowercase alpha strings in Chrome Web Store URLs
        var match = Regex.Match(url, @"/([a-p]{32})(/|\?|#|$)", RegexOptions.IgnoreCase);
        if (match.Success)
        {
            return match.Groups[1].Value.ToLowerInvariant();
        }

        var paramMatch = Regex.Match(url, @"[?&]id=([a-p]{32})", RegexOptions.IgnoreCase);
        if (paramMatch.Success)
        {
            return paramMatch.Groups[1].Value.ToLowerInvariant();
        }

        return null;
    }

    private void SaveCurrentDirectories()
    {
        var dirs = Extensions.Select(e => e.InstallDirectory).Where(d => !string.IsNullOrEmpty(d));
        LocalStorageService.SaveInstalledExtensionDirs(dirs);
    }

    private static void CopyDirectory(string sourceDir, string destinationDir)
    {
        Directory.CreateDirectory(destinationDir);
        foreach (var file in Directory.GetFiles(sourceDir))
        {
            File.Copy(file, Path.Combine(destinationDir, Path.GetFileName(file)), true);
        }
        foreach (var subDir in Directory.GetDirectories(sourceDir))
        {
            CopyDirectory(subDir, Path.Combine(destinationDir, Path.GetFileName(subDir)));
        }
    }
}
