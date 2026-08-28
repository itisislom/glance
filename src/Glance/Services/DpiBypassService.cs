using System.Diagnostics;
using System.IO;

namespace Glance.Services;

public static class DpiBypassService
{
    private static Process? _dpiProcess;
    
    public static void Start()
    {
        if (!SettingsService.Load().DpiBypassEnabled)
            return;

        Stop(); // Ensure no duplicates

        string exePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resources", "DPI", "ciadpi.exe");

        if (!File.Exists(exePath))
        {
            System.Diagnostics.Debug.WriteLine("[Glance] ciadpi.exe not found at " + exePath);
            return;
        }

        try
        {
            _dpiProcess = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = exePath,
                    // By default ciadpi runs a SOCKS5 proxy. 
                    Arguments = "-i 127.0.0.1 -p 1080 -d 1 -d 3+s -s 6+s -d 9+s -s 12+s -d 15+s -s 20+s -d 25+s -s 30+s -d 35+s -r 1+s -A s -a 1",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                }
            };
            
            _dpiProcess.Start();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("[Glance] Failed to start DPI Bypass: " + ex.Message);
        }
    }

    public static void Stop()
    {
        if (_dpiProcess != null)
        {
            try
            {
                if (!_dpiProcess.HasExited)
                    _dpiProcess.Kill();
            }
            catch { }
            _dpiProcess.Dispose();
            _dpiProcess = null;
        }
    }
}
