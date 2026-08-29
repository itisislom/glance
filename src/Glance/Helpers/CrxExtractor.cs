using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Glance.Models;

namespace Glance.Helpers;

/// <summary>
/// Handles unpacking and metadata parsing for Chrome/Chromium extensions (.crx, .zip, unpacked folders).
/// </summary>
public static class CrxExtractor
{
    private static readonly byte[] CrxMagic = "Cr24"u8.ToArray();
    private static readonly byte[] ZipMagic = [0x50, 0x4B, 0x03, 0x04];

    /// <summary>
    /// Extracts a .crx or .zip file into targetDirectory and parses its manifest.json.
    /// </summary>
    public static async Task<ExtensionModel?> ExtractAndParseAsync(string archiveFilePath, string targetDirectory)
    {
        if (!File.Exists(archiveFilePath)) return null;

        Directory.CreateDirectory(targetDirectory);

        byte[] rawBytes = await File.ReadAllBytesAsync(archiveFilePath);
        int zipOffset = FindZipOffset(rawBytes);

        if (zipOffset < 0 || zipOffset >= rawBytes.Length)
        {
            throw new InvalidDataException("Invalid CRX/ZIP format or corrupted archive header.");
        }

        using var memoryStream = new MemoryStream(rawBytes, zipOffset, rawBytes.Length - zipOffset);
        using var archive = new ZipArchive(memoryStream, ZipArchiveMode.Read);
        archive.ExtractToDirectory(targetDirectory, overwriteFiles: true);

        return await ParseFromDirectoryAsync(targetDirectory);
    }

    /// <summary>
    /// Parses an already unpacked extension folder.
    /// </summary>
    public static async Task<ExtensionModel?> ParseFromDirectoryAsync(string extensionDirectory)
    {
        string manifestPath = Path.Combine(extensionDirectory, "manifest.json");
        if (!File.Exists(manifestPath)) return null;

        string manifestJson = await File.ReadAllTextAsync(manifestPath);
        using var doc = JsonDocument.Parse(manifestJson);
        var root = doc.RootElement;

        string name = root.TryGetProperty("name", out var nameProp) ? nameProp.GetString() ?? "Unknown Extension" : "Unknown Extension";
        string version = root.TryGetProperty("version", out var verProp) ? verProp.GetString() ?? "1.0" : "1.0";
        string description = root.TryGetProperty("description", out var descProp) ? descProp.GetString() ?? "" : "";

        // Resolve localized messages (__MSG_...__)
        if (name.StartsWith("__MSG_") && name.EndsWith("__"))
        {
            name = ResolveLocalizedMessage(extensionDirectory, name) ?? Path.GetFileName(extensionDirectory);
        }
        if (description.StartsWith("__MSG_") && description.EndsWith("__"))
        {
            description = ResolveLocalizedMessage(extensionDirectory, description) ?? "";
        }

        // Popup path resolution (Manifest V3 "action" vs Manifest V2 "browser_action" vs "page_action")
        string popupPath = string.Empty;
        if (root.TryGetProperty("action", out var actionProp) && actionProp.TryGetProperty("default_popup", out var v3Popup))
        {
            popupPath = v3Popup.GetString() ?? string.Empty;
        }
        else if (root.TryGetProperty("browser_action", out var bActionProp) && bActionProp.TryGetProperty("default_popup", out var v2Popup))
        {
            popupPath = v2Popup.GetString() ?? string.Empty;
        }
        else if (root.TryGetProperty("page_action", out var pActionProp) && pActionProp.TryGetProperty("default_popup", out var pagePopup))
        {
            popupPath = pagePopup.GetString() ?? string.Empty;
        }
        else if (File.Exists(Path.Combine(extensionDirectory, "popup.html")))
        {
            popupPath = "popup.html";
        }
        else if (File.Exists(Path.Combine(extensionDirectory, "index.html")))
        {
            popupPath = "index.html";
        }

        // Options page resolution
        string optionsPath = string.Empty;
        if (root.TryGetProperty("options_ui", out var optUiProp) && optUiProp.TryGetProperty("page", out var optPage))
        {
            optionsPath = optPage.GetString() ?? string.Empty;
        }
        else if (root.TryGetProperty("options_page", out var optProp))
        {
            optionsPath = optProp.GetString() ?? string.Empty;
        }

        // Icon path resolution
        string iconPath = ResolveBestIcon(extensionDirectory, root);

        // Deterministic ID based on directory path or manifest key
        string extensionId = GenerateExtensionId(extensionDirectory, root);

        return new ExtensionModel
        {
            Id = extensionId,
            Name = name,
            Version = version,
            Description = description,
            IconPath = iconPath,
            PopupPath = popupPath,
            OptionsPath = optionsPath,
            InstallDirectory = extensionDirectory,
            IsEnabled = true,
            IsPinned = false
        };
    }

    private static int FindZipOffset(byte[] data)
    {
        if (data.Length < 4) return -1;

        // Check raw zip
        if (data[0] == ZipMagic[0] && data[1] == ZipMagic[1] && data[2] == ZipMagic[2] && data[3] == ZipMagic[3])
        {
            return 0;
        }

        // Check CRX magic "Cr24"
        if (data[0] == CrxMagic[0] && data[1] == CrxMagic[1] && data[2] == CrxMagic[2] && data[3] == CrxMagic[3])
        {
            uint version = BitConverter.ToUInt32(data, 4);
            if (version == 2)
            {
                uint pubKeyLen = BitConverter.ToUInt32(data, 8);
                uint sigLen = BitConverter.ToUInt32(data, 12);
                return (int)(16 + pubKeyLen + sigLen);
            }
            if (version == 3)
            {
                uint headerLen = BitConverter.ToUInt32(data, 8);
                return (int)(12 + headerLen);
            }
        }

        // Scan for ZIP magic header
        for (int i = 0; i < Math.Min(data.Length - 4, 4096); i++)
        {
            if (data[i] == ZipMagic[0] && data[i + 1] == ZipMagic[1] && data[i + 2] == ZipMagic[2] && data[i + 3] == ZipMagic[3])
            {
                return i;
            }
        }

        return -1;
    }

    private static string ResolveBestIcon(string directory, JsonElement root)
    {
        string? relativeIcon = null;

        if (root.TryGetProperty("icons", out var iconsProp) && iconsProp.ValueKind == JsonValueKind.Object)
        {
            foreach (var size in new[] { "128", "64", "48", "32", "16" })
            {
                if (iconsProp.TryGetProperty(size, out var iconElem))
                {
                    relativeIcon = iconElem.GetString();
                    if (!string.IsNullOrEmpty(relativeIcon)) break;
                }
            }
        }

        if (string.IsNullOrEmpty(relativeIcon))
        {
            if (root.TryGetProperty("action", out var actionProp) && actionProp.TryGetProperty("default_icon", out var actIcon))
            {
                relativeIcon = actIcon.ValueKind == JsonValueKind.String ? actIcon.GetString() : null;
            }
        }

        if (!string.IsNullOrEmpty(relativeIcon))
        {
            string fullPath = Path.Combine(directory, relativeIcon.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(fullPath)) return fullPath;
        }

        // Search for any icon in root or icons folder
        var candidate = Directory.GetFiles(directory, "*icon*.*", SearchOption.AllDirectories)
            .FirstOrDefault(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".ico", StringComparison.OrdinalIgnoreCase));

        return candidate ?? string.Empty;
    }

    private static string? ResolveLocalizedMessage(string directory, string msgKey)
    {
        string key = msgKey.Trim('_');
        if (key.StartsWith("MSG_", StringComparison.OrdinalIgnoreCase))
        {
            key = key.Substring(4);
        }

        // Check _locales/en/messages.json or _locales/ru/messages.json
        string[] localeCandidates = ["en", "en_US", "en_GB", "ru", "default"];
        foreach (var loc in localeCandidates)
        {
            string localePath = Path.Combine(directory, "_locales", loc, "messages.json");
            if (File.Exists(localePath))
            {
                try
                {
                    string json = File.ReadAllText(localePath);
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty(key, out var msgProp) && msgProp.TryGetProperty("message", out var val))
                    {
                        return val.GetString();
                    }
                }
                catch { }
            }
        }

        return null;
    }

    public static string GenerateExtensionId(string directory, JsonElement root)
    {
        if (root.TryGetProperty("key", out var keyProp) && !string.IsNullOrEmpty(keyProp.GetString()))
        {
            try
            {
                byte[] keyBytes = Convert.FromBase64String(keyProp.GetString()!);
                byte[] hash = SHA256.HashData(keyBytes);
                var sb = new StringBuilder(32);
                for (int i = 0; i < 16; i++)
                {
                    sb.Append((char)('a' + (hash[i] % 26)));
                }
                return sb.ToString();
            }
            catch { }
        }

        // Hash normalized folder name
        byte[] pathHash = SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFileName(directory).ToLowerInvariant()));
        var idBuilder = new StringBuilder(32);
        for (int i = 0; i < 16; i++)
        {
            idBuilder.Append((char)('a' + (pathHash[i] % 26)));
        }
        return idBuilder.ToString();
    }
}
