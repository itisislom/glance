using System.Windows;
using Glance.Helpers;
using Glance.Services;
using Glance.Views;

namespace Glance;

/// <summary>
/// Routes startup to the appropriate window:
/// 1. First run → WelcomeView
/// 2. Engine not selected → EngineSelectionView
/// 3. Otherwise → MainWindow (browser)
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        
        var settings = SettingsService.Load();
        
        // Start DPI bypass in the background
        if (settings.DpiBypassEnabled)
        {
            DpiBypassService.Start();
            Environment.SetEnvironmentVariable("WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS", "--proxy-server=\"socks5://127.0.0.1:1080\"");
        }

        if (FirstRunHelper.IsFirstRun())
        {
            new WelcomeView().Show();
        }
        else
        {
            new MainWindow().Show();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        DpiBypassService.Stop();
        base.OnExit(e);
    }
}
