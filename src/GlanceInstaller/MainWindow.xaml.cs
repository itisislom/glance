using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;

namespace GlanceInstaller;

public partial class MainWindow : Window
{
    private string _targetDirectory;

    public MainWindow()
    {
        InitializeComponent();

        // Default path: %LocalAppData%\Programs\Glance Browser
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        _targetDirectory = Path.Combine(localAppData, "Programs", "Glance Browser");
        InstallPathText.Text = _targetDirectory;

        PopulateEulaText();
        StartMonogramPulseAnimation();
    }

    private void PopulateEulaText()
    {
        EulaText.Text =
@"GLANCE WEB BROWSER END-USER LICENSE AGREEMENT (EULA)

Copyright © 2026 Islom Sadriddinov Farhod O'g'li. All rights reserved.

DEVELOPER & PROPRIETARY OWNER:
Islom Sadriddinov Farhod O'g'li

1. GRANT OF LICENSE
This End-User License Agreement (""Agreement"") is a legal contract between you (either an individual or a single entity) and Islom Sadriddinov Farhod O'g'li for the Glance Web Browser software product (""Software""). By installing, copying, or using the Software, you agree to be bound by the terms of this Agreement.

2. INTELLECTUAL PROPERTY & OWNERSHIP
All title, copyrights, trademarks, software code, user interface designs, and intellectual property rights in and to Glance Browser are exclusively owned and retained by Islom Sadriddinov Farhod O'g'li. The Software is protected by copyright laws and international intellectual property treaties.

3. LOCAL-FIRST PRIVACY GUARANTEE
Glance Browser is built with strict privacy standards. Your personal browsing history, cookies, session states, and passwords are stored locally on your device in your user profile. No telemetry or browsing data is harvested or sold to third-party entities.

4. USER PERMISSIONS & RESTRICTIONS
You may install and use any number of copies of the Software on your personal and work machines. You may not reverse engineer, decompile, or disassemble the Software, except and only to the extent that such activity is expressly permitted by applicable law.

5. DISCLAIMER OF WARRANTIES
THE SOFTWARE IS PROVIDED ""AS IS"", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE, AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHOR, ISLOM SADRIDDINOV FARHOD O'G'LI, BE LIABLE FOR ANY CLAIM, DAMAGES, OR OTHER LIABILITY ARISING FROM THE USE OF THE SOFTWARE.

By checking the box below and clicking Continue, you acknowledge that you have read this agreement, understand it, and agree to be bound by its terms.";
    }

    private void StartMonogramPulseAnimation()
    {
        var anim = new DoubleAnimation(0.96, 1.04, TimeSpan.FromSeconds(2.4))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };

        if (BackgroundMonogram.RenderTransform is ScaleTransform st)
        {
            st.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void LicenseAcceptCheck_Changed(object sender, RoutedEventArgs e)
    {
        Step1NextBtn.IsEnabled = LicenseAcceptCheck.IsChecked == true;
    }

    private void Step1NextBtn_Click(object sender, RoutedEventArgs e)
    {
        Step1_License.Visibility = Visibility.Collapsed;
        Step2_Options.Visibility = Visibility.Visible;

        Step1NextBtn.Visibility = Visibility.Collapsed;
        Step2BackBtn.Visibility = Visibility.Visible;
        Step2InstallBtn.Visibility = Visibility.Visible;
    }

    private void Step2BackBtn_Click(object sender, RoutedEventArgs e)
    {
        Step2_Options.Visibility = Visibility.Collapsed;
        Step1_License.Visibility = Visibility.Visible;

        Step2BackBtn.Visibility = Visibility.Collapsed;
        Step2InstallBtn.Visibility = Visibility.Collapsed;
        Step1NextBtn.Visibility = Visibility.Visible;
    }

    private void BrowseBtn_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select Glance Browser Destination Folder",
            InitialDirectory = _targetDirectory
        };

        if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.FolderName))
        {
            _targetDirectory = dialog.FolderName;
            InstallPathText.Text = _targetDirectory;
        }
    }

    private async void Step2InstallBtn_Click(object sender, RoutedEventArgs e)
    {
        Step2_Options.Visibility = Visibility.Collapsed;
        Step2BackBtn.Visibility = Visibility.Collapsed;
        Step2InstallBtn.Visibility = Visibility.Collapsed;
        Step3_Installing.Visibility = Visibility.Visible;
        CloseBtn.IsEnabled = false;

        _targetDirectory = InstallPathText.Text.Trim();
        bool createDesktop = CreateDesktopShortcutCheck.IsChecked == true;
        bool createStartMenu = CreateStartMenuShortcutCheck.IsChecked == true;
        bool registerUninstall = RegisterUninstallCheck.IsChecked == true;

        await RunInstallationAsync(_targetDirectory, createDesktop, createStartMenu, registerUninstall);

        Step3_Installing.Visibility = Visibility.Collapsed;
        Step4_Completed.Visibility = Visibility.Visible;
        Step4FinishBtn.Visibility = Visibility.Visible;
        CloseBtn.IsEnabled = true;
    }

    private async Task RunInstallationAsync(string targetDir, bool createDesktop, bool createStartMenu, bool registerUninstall)
    {
        try
        {
            UpdateProgress(10, "Preparing installation environment...");
            
            // Terminate lingering instances of Glance or DPI bypass to avoid file lock conflicts
            KillProcessByName("Glance");
            KillProcessByName("ciadpi");
            KillProcessByName("msedgewebview2");
            await Task.Delay(400);

            // Ensure destination directory
            if (!Directory.Exists(targetDir))
            {
                Directory.CreateDirectory(targetDir);
            }

            UpdateProgress(25, "Extracting Glance Browser binaries & assets...");
            await Task.Delay(200);

            // Extract embedded payload.zip
            var assembly = Assembly.GetExecutingAssembly();
            using (var stream = assembly.GetManifestResourceStream("GlanceInstaller.payload.zip"))
            {
                if (stream != null)
                {
                    using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
                    int totalEntries = archive.Entries.Count;
                    int extracted = 0;

                    foreach (var entry in archive.Entries)
                    {
                        string destinationPath = Path.GetFullPath(Path.Combine(targetDir, entry.FullName));
                        if (entry.FullName.EndsWith("/") || entry.FullName.EndsWith("\\"))
                        {
                            Directory.CreateDirectory(destinationPath);
                            continue;
                        }

                        string? dir = Path.GetDirectoryName(destinationPath);
                        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                        {
                            Directory.CreateDirectory(dir);
                        }

                        SafeExtractEntry(entry, destinationPath);
                        extracted++;

                        int pct = 25 + (int)(extracted * 45.0 / Math.Max(1, totalEntries));
                        UpdateProgress(pct, $"Extracting: {entry.Name}...");
                        await Task.Delay(5);
                    }
                }
            }

            UpdateProgress(75, "Setting up application shortcuts...");
            await Task.Delay(200);

            string exePath = Path.Combine(targetDir, "Glance.exe");

            if (createDesktop)
            {
                string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string shortcutPath = Path.Combine(desktopDir, "Glance.lnk");
                CreateShortcut(exePath, shortcutPath, targetDir);
            }

            if (createStartMenu)
            {
                string startMenuDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs");
                string shortcutPath = Path.Combine(startMenuDir, "Glance Browser.lnk");
                CreateShortcut(exePath, shortcutPath, targetDir);
            }

            if (registerUninstall)
            {
                UpdateProgress(90, "Registering application in Windows...");
                await Task.Delay(200);
                RegisterInWindows(targetDir, exePath);
            }

            UpdateProgress(100, "Installation completed!");
            await Task.Delay(400);
        }
        catch (Exception ex)
        {
            InstallStatusText.Text = $"Error: {ex.Message}";
            InstallStatusText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EF4444"));
        }
    }

    private static void SafeExtractEntry(ZipArchiveEntry entry, string destinationPath)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (File.Exists(destinationPath))
                {
                    try
                    {
                        File.SetAttributes(destinationPath, FileAttributes.Normal);
                        File.Delete(destinationPath);
                    }
                    catch { }
                }

                entry.ExtractToFile(destinationPath, overwrite: true);
                return;
            }
            catch (IOException)
            {
                KillProcessByName("Glance");
                KillProcessByName("ciadpi");
                KillProcessByName("msedgewebview2");
                System.Threading.Thread.Sleep(300);
            }
            catch (UnauthorizedAccessException)
            {
                KillProcessByName("Glance");
                KillProcessByName("ciadpi");
                KillProcessByName("msedgewebview2");
                System.Threading.Thread.Sleep(300);
            }
        }

        try
        {
            entry.ExtractToFile(destinationPath, overwrite: true);
        }
        catch
        {
            string backupPath = destinationPath + ".old_" + Guid.NewGuid().ToString("N")[..6];
            if (File.Exists(destinationPath))
            {
                try { File.Move(destinationPath, backupPath); } catch { }
            }
            entry.ExtractToFile(destinationPath, overwrite: true);
        }
    }

    private static void KillProcessByName(string processName)
    {
        try
        {
            foreach (var proc in Process.GetProcessesByName(processName))
            {
                try
                {
                    proc.Kill();
                    proc.WaitForExit(800);
                }
                catch { }
            }
        }
        catch { }
    }

    private void UpdateProgress(int percentage, string status)
    {
        InstallStatusText.Text = status;
        double targetWidth = (percentage / 100.0) * 480.0;

        var anim = new DoubleAnimation(ProgressBarFill.Width, targetWidth, TimeSpan.FromMilliseconds(200))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        ProgressBarFill.BeginAnimation(WidthProperty, anim);
    }

    private void CreateShortcut(string targetExePath, string shortcutLocation, string workingDirectory)
    {
        try
        {
            string iconPath = Path.Combine(workingDirectory, "icon.ico");
            string iconSpec = File.Exists(iconPath) ? iconPath : (targetExePath + ",0");

            Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType != null)
            {
                dynamic? shell = Activator.CreateInstance(shellType);
                if (shell != null)
                {
                    dynamic shortcut = shell.CreateShortcut(shortcutLocation);
                    shortcut.TargetPath = targetExePath;
                    shortcut.WorkingDirectory = workingDirectory;
                    shortcut.Description = "Glance Web Browser";
                    shortcut.IconLocation = iconSpec;
                    shortcut.Save();
                }
            }
        }
        catch
        {
            // Fallback: silently proceed if COM is restricted
        }
    }

    private void RegisterInWindows(string targetDir, string exePath)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\GlanceBrowser");
            if (key != null)
            {
                key.SetValue("DisplayName", "Glance Browser");
                key.SetValue("DisplayVersion", "1.0.0");
                key.SetValue("Publisher", "Islom Sadriddinov Farhod O'g'li");
                key.SetValue("DisplayIcon", exePath);
                key.SetValue("InstallLocation", targetDir);
                key.SetValue("UninstallString", $"cmd.exe /c rmdir /s /q \"{targetDir}\" & reg delete HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\GlanceBrowser /f");
                key.SetValue("EstimatedSize", 185000);
            }
        }
        catch
        {
            // Non-critical registration fallback
        }
    }

    private void Step4FinishBtn_Click(object sender, RoutedEventArgs e)
    {
        if (LaunchOnFinishCheck.IsChecked == true)
        {
            try
            {
                string exePath = Path.Combine(_targetDirectory, "Glance.exe");
                if (File.Exists(exePath))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = exePath,
                        WorkingDirectory = _targetDirectory,
                        UseShellExecute = true
                    });
                }
            }
            catch
            {
            }
        }

        Close();
    }
}
