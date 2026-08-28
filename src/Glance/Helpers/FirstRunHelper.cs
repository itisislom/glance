using System.IO;

namespace Glance.Helpers;

/// <summary>
/// Manages first-run detection for the Glance browser.
/// Uses a flag file in %APPDATA%/Glance/ to track whether
/// the welcome screen has been shown.
/// </summary>
public static class FirstRunHelper
{
    private static readonly string AppDataFolder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Glance");

    private static readonly string FlagFile =
        Path.Combine(AppDataFolder, "first_run_complete");

    /// <summary>
    /// Returns true if this is the first time Glance is launched.
    /// </summary>
    public static bool IsFirstRun()
    {
        return !File.Exists(FlagFile);
    }

    /// <summary>
    /// Marks the first run as complete so the welcome screen
    /// won't show again on subsequent launches.
    /// </summary>
    public static void MarkFirstRunComplete()
    {
        try
        {
            Directory.CreateDirectory(AppDataFolder);
            File.WriteAllText(FlagFile, DateTime.UtcNow.ToString("O"));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Glance] Failed to mark first run complete: {ex.Message}");
        }
    }

    /// <summary>
    /// Resets the first-run flag (useful for development/testing).
    /// </summary>
    public static void ResetFirstRun()
    {
        try
        {
            if (File.Exists(FlagFile))
                File.Delete(FlagFile);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Glance] Failed to reset first run: {ex.Message}");
        }
    }
}
