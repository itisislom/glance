using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Glance.Models;
using Glance.Services;
using Glance.Helpers;

namespace Glance;

/// <summary>
/// Main browser window with tab management, navigation bar, and WebView2 rendering.
/// </summary>
public partial class MainWindow : Window
{
    private readonly ObservableCollection<BrowserTab> _tabs = [];
    private BrowserTab? _activeTab;
    private readonly Dictionary<Guid, WebView2> _webViews = [];
    private bool _isUrlHidden = false;
    private readonly ExtensionService _extensionService = new();
    private bool _extensionsInitialized = false;

    public enum PaneSide { Left, Right }

    private bool _isSplitActive = false;
    private BrowserTab? _leftTab = null;
    private BrowserTab? _rightTab = null;
    private PaneSide _focusedPane = PaneSide.Left;
    private bool _isDraggingSplitter = false;

    private bool _isFullScreen = false;
    private WindowState _prevWindowState = WindowState.Maximized;
    private ResizeMode _prevResizeMode = ResizeMode.CanResize;
    private WindowChrome? _savedChrome = null;

    public MainWindow()
    {
        InitializeComponent();
        LoadAppIconSafely();
        Loaded += MainWindow_Loaded;
        StateChanged += (_, _) => UpdateMaximizeButton();
    }

    private void LoadAppIconSafely()
    {
        try
        {
            string iconPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "icon.png");
            if (System.IO.File.Exists(iconPath))
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(iconPath, UriKind.Absolute);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                this.Icon = bmp;
            }
        }
        catch { }
    }

    private void UpdateMaximizeButton()
    {
        MaximizeBtn.Content = WindowState == WindowState.Maximized ? "❐" : "□";
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        UpdateTitleBasedOnEngine();
        ApplyLocalization();
        AddNewTab("glance://newtab");
    }

    public void UpdateTitleBasedOnEngine()
    {
        Title = "Glance";
    }

    // ═══════════════════════════════════════════════════════════
    // Tab Management
    // ═══════════════════════════════════════════════════════════

    private void AddNewTab(string? url = null)
    {
        url ??= "glance://newtab";
        var tab = new BrowserTab { Url = url, Title = url == "glance://newtab" ? "New Tab" : "Loading..." };
        _tabs.Add(tab);

        var webView = new WebView2
        {
            DefaultBackgroundColor = System.Drawing.Color.Black
        };

        _webViews[tab.Id] = webView;

        // Switch to the tab first (adds WebView to visual tree)
        SwitchToTab(tab);

        // Then initialize WebView2 asynchronously
        InitializeWebViewAsync(webView, tab, url);
    }

    private static CoreWebView2Environment? _sharedEnvironment;

    private static async Task<CoreWebView2Environment> GetSharedEnvironmentAsync()
    {
        if (_sharedEnvironment != null)
            return _sharedEnvironment;

        var settings = SettingsService.Load();
        var options = new CoreWebView2EnvironmentOptions
        {
            AreBrowserExtensionsEnabled = true
        };

        if (settings.DpiBypassEnabled)
        {
            // Route all traffic and remote DNS resolution through the local ByeDPI SOCKS5 engine
            options.AdditionalBrowserArguments = "--proxy-server=\"socks5://127.0.0.1:1080\" --host-resolver-rules=\"MAP * ~NOTFOUND , EXCLUDE 127.0.0.1\"";
        }

        // Dedicated Profile UserDataFolder for website LocalStorage, IndexedDB, Cookies, and Cache
        string userDataFolder = ProfileService.GetActiveProfileWebView2Folder();
        Directory.CreateDirectory(userDataFolder);

        _sharedEnvironment = await CoreWebView2Environment.CreateAsync(null, userDataFolder, options);
        return _sharedEnvironment;
    }

    private async void InitializeWebViewAsync(WebView2 webView, BrowserTab tab, string url)
    {
        try
        {
            // Initialize the WebView2 environment with proxy & DPI settings
            var env = await GetSharedEnvironmentAsync();
            await webView.EnsureCoreWebView2Async(env);

            if (webView.CoreWebView2 == null) return;

            // Set dark background and enable mobile touch/swipe gestures
            webView.CoreWebView2.Settings.IsStatusBarEnabled = false;
            webView.CoreWebView2.Settings.IsSwipeNavigationEnabled = true;
            webView.CoreWebView2.Settings.IsPinchZoomEnabled = true;

            if (!_extensionsInitialized)
            {
                _extensionsInitialized = true;
                _ = InitializeExtensionsAsync(webView.CoreWebView2.Profile);
            }

            webView.CoreWebView2.DownloadStarting += CoreWebView2_DownloadStarting;

            // Bridge Chrome Web Store in-page "Add to Chrome" buttons directly to Glance native installer
            string webstoreBridgeScript = @"
            (function() {
                if (!window.location.hostname.includes('chromewebstore.google.com') && 
                    !window.location.hostname.includes('chrome.google.com')) return;

                document.addEventListener('click', function(e) {
                    const btn = e.target.closest('button, [role=""button""]');
                    if (!btn) return;
                    const text = (btn.innerText || btn.textContent || '').trim().toLowerCase();
                    if (text.includes('add to chrome') || text.includes('установить') || text.includes('добавить в chrome')) {
                        e.preventDefault();
                        e.stopPropagation();
                        window.chrome.webview.postMessage(JSON.stringify({
                            type: 'GLANCE_WEBSTORE_INSTALL',
                            url: window.location.href,
                            title: document.title
                        }));
                    }
                }, true);
            })();";

            await webView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(webstoreBridgeScript);

            webView.CoreWebView2.WebMessageReceived += (s, args) =>
            {
                try
                {
                    string json = args.TryGetWebMessageAsString();
                    if (string.IsNullOrEmpty(json)) return;

                    using var doc = System.Text.Json.JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("type", out var typeProp) && 
                        typeProp.GetString() == "GLANCE_WEBSTORE_INSTALL")
                    {
                        Dispatcher.Invoke(() =>
                        {
                            InstallWebStoreBarBtn_Click(this, new RoutedEventArgs());
                        });
                    }
                }
                catch { }
            };

            // Subscribe to events after initialization
            webView.CoreWebView2.DocumentTitleChanged += (s, _) =>
            {
                Dispatcher.Invoke(() =>
                {
                    string title = webView.CoreWebView2.DocumentTitle ?? "New Tab";
                    tab.Title = title.Length > 25 ? title[..25] + "…" : title;
                    RebuildTabUI();
                    if (!string.IsNullOrWhiteSpace(tab.Url) && tab.Url != "glance://newtab" && !tab.Url.StartsWith("about:"))
                    {
                        LocalStorageService.AddHistoryEntry(tab.Title, tab.Url);
                    }
                });
                UpdateTabFavicon(tab, webView);
            };

            webView.CoreWebView2.SourceChanged += (s, _) =>
            {
                Dispatcher.Invoke(() =>
                {
                    tab.Url = webView.CoreWebView2.Source;
                    if (_activeTab == tab)
                        AddressBar.Text = tab.Url;
                    UpdateNavButtons();
                });
            };

            webView.CoreWebView2.NavigationCompleted += (s, _) =>
            {
                Dispatcher.Invoke(() =>
                {
                    tab.IsLoading = false;
                    UpdateNavButtons();
                    if (!string.IsNullOrWhiteSpace(tab.Url) && tab.Url != "glance://newtab" && !tab.Url.StartsWith("about:"))
                    {
                        LocalStorageService.AddHistoryEntry(tab.Title, tab.Url);
                    }
                });
                UpdateTabFavicon(tab, webView);
            };

            webView.CoreWebView2.HistoryChanged += (s, _) =>
            {
                Dispatcher.Invoke(UpdateNavButtons);
            };

            webView.CoreWebView2.NavigationStarting += (s, args) =>
            {
                Dispatcher.Invoke(() =>
                {
                    tab.IsLoading = true;
                    if (_activeTab == tab)
                        AddressBar.Text = args.Uri;
                });
            };

            // Favicon support for browser tabs
            webView.CoreWebView2.FaviconChanged += (s, _) =>
            {
                UpdateTabFavicon(tab, webView);
            };

            // Global Fullscreen shortcuts inside WebView2 (F11 and Escape)
            webView.PreviewKeyDown += (s, args) =>
            {
                if (args.Key == Key.F11)
                {
                    args.Handled = true;
                    ToggleFullScreen();
                }
                else if (args.Key == Key.Escape && _isFullScreen)
                {
                    args.Handled = true;
                    ToggleFullScreen();
                }
            };
            webView.KeyDown += (s, args) =>
            {
                if (args.Key == Key.F11)
                {
                    args.Handled = true;
                    ToggleFullScreen();
                }
                else if (args.Key == Key.Escape && _isFullScreen)
                {
                    args.Handled = true;
                    ToggleFullScreen();
                }
            };

            // Intercept target="_blank" and window.open links to open in Glance tabs instead of new OS windows
            webView.CoreWebView2.NewWindowRequested += (s, args) =>
            {
                args.Handled = true;
                string targetUri = args.Uri;
                Dispatcher.Invoke(() =>
                {
                    if (!string.IsNullOrWhiteSpace(targetUri) && targetUri != "about:blank")
                    {
                        AddNewTab(targetUri);
                    }
                    else
                    {
                        AddNewTab();
                    }
                });
            };

            // Navigate to the URL if not native new tab
            if (!string.IsNullOrWhiteSpace(url) && url != "glance://newtab")
            {
                webView.CoreWebView2.Navigate(url);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Glance] WebView2 init failed: {ex.Message}");
            MessageBox.Show(
                $"Failed to initialize browser engine:\n{ex.Message}\n\nMake sure WebView2 Runtime is installed.",
                "Glance — Engine Error",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void UpdateTabFavicon(BrowserTab tab, WebView2 webView)
    {
        Dispatcher.Invoke(async () =>
        {
            try
            {
                if (webView.CoreWebView2 == null) return;

                // 1. Try GetFaviconAsync stream directly from WebView2
                try
                {
                    using var stream = await webView.CoreWebView2.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png);
                    if (stream != null && stream.Length > 0)
                    {
                        var ms = new MemoryStream();
                        await stream.CopyToAsync(ms);
                        ms.Position = 0;

                        var bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.StreamSource = ms;
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.EndInit();
                        bmp.Freeze();

                        tab.Favicon = bmp;
                        RebuildTabUI();
                        return;
                    }
                }
                catch { }

                // 2. Try FaviconUri property
                string faviconUri = webView.CoreWebView2.FaviconUri;
                if (!string.IsNullOrWhiteSpace(faviconUri) && Uri.TryCreate(faviconUri, UriKind.Absolute, out var parsedFaviconUri))
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.UriSource = parsedFaviconUri;
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.EndInit();
                    if (bmp.IsDownloading)
                    {
                        bmp.DownloadCompleted += (_, _) =>
                        {
                            try
                            {
                                bmp.Freeze();
                                tab.Favicon = bmp;
                                RebuildTabUI();
                            }
                            catch { }
                        };
                    }
                    else
                    {
                        bmp.Freeze();
                        tab.Favicon = bmp;
                        RebuildTabUI();
                    }
                    return;
                }

                // 3. Fallback: Query Google Favicon Resolver by domain
                if (Uri.TryCreate(tab.Url, UriKind.Absolute, out var pageUri) &&
                    !string.IsNullOrWhiteSpace(pageUri.Host) &&
                    (pageUri.Scheme == "http" || pageUri.Scheme == "https"))
                {
                    string iconUrl = $"https://www.google.com/s2/favicons?domain={pageUri.Host}&sz=32";
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.UriSource = new Uri(iconUrl);
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.EndInit();
                    bmp.DownloadCompleted += (_, _) =>
                    {
                        try
                        {
                            bmp.Freeze();
                            tab.Favicon = bmp;
                            RebuildTabUI();
                        }
                        catch { }
                    };
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Glance Favicon] Error: {ex.Message}");
            }
        });
    }

    private void SwitchToTab(BrowserTab tab)
    {
        if (_activeTab != null && !_isSplitActive)
            _activeTab.IsActive = false;

        _activeTab = tab;
        tab.IsActive = true;

        if (_isSplitActive)
        {
            if (_focusedPane == PaneSide.Left)
                _leftTab = tab;
            else
                _rightTab = tab;

            MountSplitPanes();
            AddressBar.Text = tab.Url == "glance://newtab" ? "" : tab.Url;
            UpdatePaneFocusUI();
        }
        else
        {
            bool isNewTab = string.Equals(tab.Url, "glance://newtab", StringComparison.OrdinalIgnoreCase);

            if (isNewTab)
            {
                WebViewContainer.Visibility = Visibility.Collapsed;
                NewTabHomeView.Visibility = Visibility.Visible;
                AddressBar.Text = "";
                UpdateHomeSearchPlaceholder();
                RebuildShortcutsUI();
            }
            else
            {
                NewTabHomeView.Visibility = Visibility.Collapsed;
                WebViewContainer.Visibility = Visibility.Visible;

                // Swap WebView in container
                WebViewContainer.Children.Clear();
                if (_webViews.TryGetValue(tab.Id, out var webView))
                {
                    WebViewContainer.Children.Add(webView);
                }

                AddressBar.Text = tab.Url;
            }
        }

        bool isNew = string.Equals(tab.Url, "glance://newtab", StringComparison.OrdinalIgnoreCase);
        if (_isUrlHidden && !isNew && !string.IsNullOrEmpty(tab.Url))
        {
            AddressBar.Opacity = 0;
            MaskedUrlText.Visibility = Visibility.Visible;
            MaskedUrlText.Opacity = 1;
            AddressBarPlaceholder.Visibility = Visibility.Collapsed;
        }
        else
        {
            AddressBar.Opacity = 1;
            MaskedUrlText.Visibility = Visibility.Collapsed;
            MaskedUrlText.Opacity = 0;
            AddressBarPlaceholder.Visibility = isNew || string.IsNullOrEmpty(tab.Url)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        UpdateNavButtons();
        RebuildTabUI();
    }

    private void CloseTab(BrowserTab tab)
    {
        if (_tabs.Count <= 1)
        {
            ShowModal(CloseConfirmModal);
            return;
        }

        // When in split mode, clicking '✕' on a split tab un-splits / ungroups both tabs back to their original separate state with their sites intact!
        if (_isSplitActive && (tab == _leftTab || tab == _rightTab))
        {
            SeparateTabs();
            return;
        }

        int index = _tabs.IndexOf(tab);
        _tabs.Remove(tab);

        if (_webViews.TryGetValue(tab.Id, out var webView))
        {
            WebViewContainer.Children.Remove(webView);
            RightWebViewContainer.Children.Remove(webView);
            webView.Dispose();
            _webViews.Remove(tab.Id);
        }

        if (tab == _activeTab)
        {
            int newIndex = Math.Min(index, _tabs.Count - 1);
            SwitchToTab(_tabs[newIndex]);
        }
        else
        {
            RebuildTabUI();
        }
    }

    // ═══════════════════════════════════════════════════════════
    // Tab UI rendering
    // ═══════════════════════════════════════════════════════════

    private static FrameworkElement CreateSplitMenuIcon(bool isSeparate = false)
    {
        if (isSeparate)
        {
            return new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 3 3 L 11 11 M 11 3 L 3 11"),
                Stroke = new SolidColorBrush(Color.FromRgb(248, 113, 113)),
                StrokeThickness = 1.6,
                Width = 12,
                Height = 12,
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        return new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 2 3 C 2 2.4 2.4 2 3 2 L 13 2 C 13.6 2 14 2.4 14 3 L 14 11 C 14 11.6 13.6 12 13 12 L 3 12 C 2.4 12 2 11.6 2 11 Z M 8 2.5 L 8 11.5"),
            Stroke = new SolidColorBrush(Color.FromRgb(59, 130, 246)),
            StrokeThickness = 1.5,
            Width = 13,
            Height = 11,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private void RebuildTabUI()
    {
        TabsContainer.Items.Clear();

        foreach (var tab in _tabs)
        {
            TabsContainer.Items.Add(CreateTabElement(tab));
        }
    }

    private Border CreateTabElement(BrowserTab tab)
    {
        bool isSplitTab = _isSplitActive && (tab == _leftTab || tab == _rightTab);
        bool isFocusedSplit = isSplitTab && tab == _activeTab;

        Brush bgBrush;
        Brush borderBrush;
        Thickness borderThick;

        if (isFocusedSplit)
        {
            bgBrush = new SolidColorBrush(Color.FromArgb(32, 59, 130, 246));
            borderBrush = new SolidColorBrush(Color.FromArgb(120, 59, 130, 246));
            borderThick = new Thickness(1, 1, 1, 0);
        }
        else if (isSplitTab)
        {
            bgBrush = new SolidColorBrush(Color.FromArgb(14, 59, 130, 246));
            borderBrush = new SolidColorBrush(Color.FromArgb(60, 59, 130, 246));
            borderThick = new Thickness(1, 1, 1, 0);
        }
        else if (tab.IsActive)
        {
            bgBrush = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255));
            borderBrush = Brushes.Transparent;
            borderThick = new Thickness(0);
        }
        else
        {
            bgBrush = Brushes.Transparent;
            borderBrush = Brushes.Transparent;
            borderThick = new Thickness(0);
        }

        var border = new Border
        {
            Background = bgBrush,
            BorderBrush = borderBrush,
            BorderThickness = borderThick,
            CornerRadius = new CornerRadius(8, 8, 0, 0),
            Padding = new Thickness(12, 0, 6, 0),
            Margin = new Thickness(1, 6, 1, 0),
            MinWidth = 160,
            MaxWidth = 260,
            Height = 34,
            Cursor = Cursors.Hand,
            Tag = tab
        };
        WindowChrome.SetIsHitTestVisibleInChrome(border, true);

        // Context Menu for Tab
        var contextMenu = new ContextMenu();

        if (isSplitTab)
        {
            var separateItem = new MenuItem
            {
                Header = LocalizationService.Get("SeparateTabs"),
                Icon = CreateSplitMenuIcon(true)
            };
            separateItem.Click += (_, _) => SeparateTabs();
            contextMenu.Items.Add(separateItem);
        }
        else
        {
            int index = _tabs.IndexOf(tab);

            if (index > 0)
            {
                var leftNeighbor = _tabs[index - 1];
                string leftTitle = leftNeighbor.Title.Length > 18 ? leftNeighbor.Title[..18] + "…" : leftNeighbor.Title;
                var joinLeftItem = new MenuItem
                {
                    Header = string.Format(LocalizationService.Get("JoinWithLeftTab"), leftTitle),
                    Icon = CreateSplitMenuIcon(false)
                };
                joinLeftItem.Click += (_, _) => JoinTabs(leftNeighbor, tab);
                contextMenu.Items.Add(joinLeftItem);
            }

            if (index < _tabs.Count - 1)
            {
                var rightNeighbor = _tabs[index + 1];
                string rightTitle = rightNeighbor.Title.Length > 18 ? rightNeighbor.Title[..18] + "…" : rightNeighbor.Title;
                var joinRightItem = new MenuItem
                {
                    Header = string.Format(LocalizationService.Get("JoinWithRightTab"), rightTitle),
                    Icon = CreateSplitMenuIcon(false)
                };
                joinRightItem.Click += (_, _) => JoinTabs(tab, rightNeighbor);
                contextMenu.Items.Add(joinRightItem);
            }
        }

        if (contextMenu.Items.Count > 0)
        {
            border.ContextMenu = contextMenu;
        }

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        FrameworkElement iconElement;
        if (tab.Favicon != null)
        {
            iconElement = new Image
            {
                Source = tab.Favicon,
                Width = 14,
                Height = 14,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
        }
        else
        {
            iconElement = new TextBlock
            {
                Text = isSplitTab ? "◫" : "🌐",
                FontSize = 11,
                Opacity = isSplitTab ? 0.95 : 0.5,
                Foreground = isSplitTab ? new SolidColorBrush(Color.FromRgb(59, 130, 246)) : Brushes.White,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
        }
        Grid.SetColumn(iconElement, 0);

        var title = new TextBlock
        {
            Text = tab.Title,
            FontSize = 12,
            FontFamily = (FontFamily)FindResource("InterFont"),
            Foreground = new SolidColorBrush(tab.IsActive || isSplitTab
                ? Color.FromRgb(225, 225, 235)
                : Color.FromRgb(136, 136, 136)),
            FontWeight = isFocusedSplit ? FontWeights.SemiBold : FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 6, 0)
        };
        Grid.SetColumn(title, 1);

        var closeBtn = new Button
        {
            Content = "✕",
            FontSize = 10,
            Foreground = new SolidColorBrush(Color.FromRgb(110, 110, 130)),
            Width = 20,
            Height = 20,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            Tag = tab
        };
        closeBtn.Click += (s, e) =>
        {
            e.Handled = true;
            if (s is Button btn && btn.Tag is BrowserTab t)
                CloseTab(t);
        };

        var closeBtnTemplate = new ControlTemplate(typeof(Button));
        var closeBorderFactory = new FrameworkElementFactory(typeof(Border));
        closeBorderFactory.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        closeBorderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        closeBorderFactory.Name = "Bg";
        var closeContent = new FrameworkElementFactory(typeof(ContentPresenter));
        closeContent.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        closeContent.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        closeBorderFactory.AppendChild(closeContent);
        closeBtnTemplate.VisualTree = closeBorderFactory;

        var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty,
            new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)), "Bg"));
        hoverTrigger.Setters.Add(new Setter(Control.ForegroundProperty,
            new SolidColorBrush(Color.FromRgb(248, 113, 113))));
        closeBtnTemplate.Triggers.Add(hoverTrigger);
        closeBtn.Template = closeBtnTemplate;
        Grid.SetColumn(closeBtn, 2);

        grid.Children.Add(iconElement);
        grid.Children.Add(title);
        grid.Children.Add(closeBtn);
        border.Child = grid;

        border.MouseLeftButtonDown += (s, _) =>
        {
            if (s is Border b && b.Tag is BrowserTab t)
            {
                if (_isSplitActive)
                {
                    if (t == _leftTab)
                    {
                        _focusedPane = PaneSide.Left;
                        _activeTab = _leftTab;
                    }
                    else if (t == _rightTab)
                    {
                        _focusedPane = PaneSide.Right;
                        _activeTab = _rightTab;
                    }
                    else
                    {
                        SwitchToTab(t);
                        return;
                    }
                    AddressBar.Text = _activeTab.Url == "glance://newtab" ? "" : _activeTab.Url;
                    UpdatePaneFocusUI();
                    UpdateNavButtons();
                    RebuildTabUI();
                }
                else
                {
                    SwitchToTab(t);
                }
            }
        };

        border.MouseEnter += (s, _) =>
        {
            if (s is Border b && b.Tag is BrowserTab t && !t.IsActive && !isSplitTab)
                b.Background = new SolidColorBrush(Color.FromArgb(10, 255, 255, 255));
        };
        border.MouseLeave += (s, _) =>
        {
            if (s is Border b && b.Tag is BrowserTab t && !t.IsActive && !isSplitTab)
                b.Background = Brushes.Transparent;
        };

        return border;
    }

    // ═══════════════════════════════════════════════════════════
    // Navigation
    // ═══════════════════════════════════════════════════════════

    private WebView2? GetActiveWebView()
    {
        if (_activeTab == null) return null;
        return _webViews.GetValueOrDefault(_activeTab.Id);
    }

    private void NavigateTo(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return;

        string query = input.Trim();
        if (query.Equals("glance://newtab", StringComparison.OrdinalIgnoreCase))
        {
            if (_activeTab != null)
            {
                _activeTab.Url = "glance://newtab";
                _activeTab.Title = "New Tab";
                _activeTab.Favicon = null;
                SwitchToTab(_activeTab);
            }
            return;
        }

        string url;
        if (query.Contains('.') && !query.Contains(' ') && !query.StartsWith("?"))
        {
            url = query;
            if (!url.StartsWith("http://") && !url.StartsWith("https://"))
                url = "https://" + url;
        }
        else
        {
            url = SettingsService.GetSearchUrl(query);
        }

        if (_activeTab != null)
            _activeTab.Url = url;

        if (_isSplitActive)
        {
            MountSplitPanes();
            if (_activeTab != null && _webViews.TryGetValue(_activeTab.Id, out var wv))
            {
                if (wv.CoreWebView2 != null)
                {
                    wv.CoreWebView2.Navigate(url);
                }
                else
                {
                    InitializeWebViewAsync(wv, _activeTab, url);
                }
            }
        }
        else
        {
            NewTabHomeView.Visibility = Visibility.Collapsed;
            WebViewContainer.Visibility = Visibility.Visible;

            // Mount and navigate active webview
            if (_activeTab != null && _webViews.TryGetValue(_activeTab.Id, out var wv))
            {
                if (!WebViewContainer.Children.Contains(wv))
                {
                    WebViewContainer.Children.Clear();
                    WebViewContainer.Children.Add(wv);
                }

                if (wv.CoreWebView2 != null)
                {
                    wv.CoreWebView2.Navigate(url);
                }
                else
                {
                    InitializeWebViewAsync(wv, _activeTab, url);
                }
            }
        }

        UpdateNavButtons();
    }

    private void AnimateNavButton(Button btn, bool show, double targetWidth = 34)
    {
        bool isCurrentlyVisible = btn.Visibility == Visibility.Visible && btn.Width > 0;
        if (show == isCurrentlyVisible) return;

        if (show)
        {
            btn.Visibility = Visibility.Visible;
            var widthAnim = new DoubleAnimation(0, targetWidth, TimeSpan.FromSeconds(0.2))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            var opacityAnim = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.2));
            btn.BeginAnimation(WidthProperty, widthAnim);
            btn.BeginAnimation(OpacityProperty, opacityAnim);
        }
        else
        {
            var widthAnim = new DoubleAnimation(btn.ActualWidth > 0 ? btn.ActualWidth : targetWidth, 0, TimeSpan.FromSeconds(0.18))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };
            var opacityAnim = new DoubleAnimation(1, 0, TimeSpan.FromSeconds(0.15));
            widthAnim.Completed += (_, _) =>
            {
                btn.Visibility = Visibility.Collapsed;
            };
            btn.BeginAnimation(WidthProperty, widthAnim);
            btn.BeginAnimation(OpacityProperty, opacityAnim);
        }
    }

    private void UpdateNavButtons()
    {
        var wv = GetActiveWebView();
        bool isHome = _activeTab == null || string.IsNullOrWhiteSpace(_activeTab.Url) || _activeTab.Url.Equals("glance://newtab", StringComparison.OrdinalIgnoreCase);
        bool canGoBack = !isHome && wv?.CoreWebView2 != null && wv.CanGoBack;
        bool canGoForward = !isHome && wv?.CoreWebView2 != null && wv.CanGoForward;

        AnimateNavButton(BackBtn, canGoBack, 34);
        AnimateNavButton(ForwardBtn, canGoForward, 34);
        AnimateNavButton(ReloadBtn, !isHome, 34);
        AnimateNavButton(ToggleUrlPrivacyBtn, !isHome, 28);

        string activeUrl = _activeTab?.Url ?? "";
        string? extId = ExtensionService.ExtractWebStoreExtensionId(activeUrl);
        InstallWebStoreBarBtn.Visibility = !string.IsNullOrEmpty(extId) ? Visibility.Visible : Visibility.Collapsed;
    }

    // ═══════════════════════════════════════════════════════════
    // Navigation & Shortcuts
    // ═══════════════════════════════════════════════════════════

    private void TriggerReload()
    {
        var wv = GetActiveWebView();
        if (wv?.CoreWebView2 != null)
        {
            AnimateReloadButton();
            wv.Reload();
        }
    }

    private void AnimateReloadButton()
    {
        if (ReloadBtn.Template.FindName("ReloadIcon", ReloadBtn) is TextBlock icon)
        {
            var rotateAnim = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.6))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
            };
            if (icon.RenderTransform is RotateTransform rt)
            {
                rt.BeginAnimation(RotateTransform.AngleProperty, rotateAnim);
            }
            else
            {
                var newRt = new RotateTransform(0);
                icon.RenderTransform = newRt;
                newRt.BeginAnimation(RotateTransform.AngleProperty, rotateAnim);
            }
        }
    }

    private async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // F11 -> Toggle Full Screen
        if (e.Key == Key.F11)
        {
            e.Handled = true;
            ToggleFullScreen();
            return;
        }

        // Escape -> Exit Full Screen
        if (e.Key == Key.Escape && _isFullScreen)
        {
            e.Handled = true;
            ToggleFullScreen();
            return;
        }

        // Ctrl + Shift + F5 -> Clear Cookies and Cache
        if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.F5)
        {
            e.Handled = true;
            await ClearCookiesAndCacheAsync();
            return;
        }

        // Ctrl + R or F5 -> Reload Page
        if ((Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.R) || (Keyboard.Modifiers == ModifierKeys.None && e.Key == Key.F5))
        {
            e.Handled = true;
            TriggerReload();
            return;
        }
    }

    public void ToggleFullScreen()
    {
        _isFullScreen = !_isFullScreen;

        if (_isFullScreen)
        {
            _prevWindowState = WindowState;
            _prevResizeMode = ResizeMode;
            _savedChrome = WindowChrome.GetWindowChrome(this);

            TabBarRow.Height = new GridLength(40);
            NavBarRow.Height = new GridLength(44);

            // Hide window controls (close, minimize, maximize) in fullscreen mode
            WindowControlsPanel.Visibility = Visibility.Collapsed;

            // Detach WindowChrome so it doesn't restrict to WorkArea (excluding Taskbar)
            WindowChrome.SetWindowChrome(this, null);
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Normal;
            WindowState = WindowState.Maximized;

            Topmost = true; // Guarantees covering the Windows Taskbar

            ShowToast(LocalizationService.Get("FullScreenToast"));
        }
        else
        {
            Topmost = false;

            TabBarRow.Height = new GridLength(40);
            NavBarRow.Height = new GridLength(44);

            // Restore window controls in normal mode
            WindowControlsPanel.Visibility = Visibility.Visible;

            if (_savedChrome != null)
            {
                WindowChrome.SetWindowChrome(this, _savedChrome);
            }
            else
            {
                WindowChrome.SetWindowChrome(this, new WindowChrome
                {
                    CaptionHeight = 40,
                    GlassFrameThickness = new Thickness(0),
                    ResizeBorderThickness = new Thickness(8),
                    CornerRadius = new CornerRadius(0),
                    UseAeroCaptionButtons = false
                });
            }

            ResizeMode = _prevResizeMode;
            WindowState = _prevWindowState;
        }
    }

    private async Task ClearCookiesAndCacheAsync()
    {
        var wv = GetActiveWebView();
        if (wv?.CoreWebView2 != null)
        {
            try
            {
                wv.CoreWebView2.CookieManager.DeleteAllCookies();
                await wv.CoreWebView2.Profile.ClearBrowsingDataAsync(
                    CoreWebView2BrowsingDataKinds.Cookies |
                    CoreWebView2BrowsingDataKinds.CacheStorage |
                    CoreWebView2BrowsingDataKinds.DiskCache);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Glance] Error clearing cache: {ex.Message}");
            }
        }

        ShowToast("Cookies & Cache cleared!");
    }

    private void ShowToast(string message)
    {
        ActionToastText.Text = message;
        ActionToast.BeginAnimation(UIElement.OpacityProperty, null);
        var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.15));
        ActionToast.BeginAnimation(UIElement.OpacityProperty, fadeIn);

        Task.Delay(2000).ContinueWith(_ =>
        {
            Dispatcher.Invoke(() =>
            {
                var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromSeconds(0.4));
                ActionToast.BeginAnimation(UIElement.OpacityProperty, fadeOut);
            });
        });
    }

    // ═══════════════════════════════════════════════════════════
    // Event handlers
    // ═══════════════════════════════════════════════════════════

    private void NewTabButton_Click(object sender, RoutedEventArgs e)
        => AddNewTab();

    private void BackBtn_Click(object sender, RoutedEventArgs e)
    {
        var wv = GetActiveWebView();
        if (wv?.CoreWebView2 != null && wv.CanGoBack) wv.GoBack();
    }

    private void ForwardBtn_Click(object sender, RoutedEventArgs e)
    {
        var wv = GetActiveWebView();
        if (wv?.CoreWebView2 != null && wv.CanGoForward) wv.GoForward();
    }

    private void ReloadBtn_Click(object sender, RoutedEventArgs e)
    {
        TriggerReload();
    }

    private void AddressBar_TextChanged(object sender, TextChangedEventArgs e)
    {
        bool isEmpty = string.IsNullOrEmpty(AddressBar.Text);
        if (isEmpty)
        {
            AddressBarPlaceholder.Visibility = Visibility.Visible;
            MaskedUrlText.Visibility = Visibility.Collapsed;
            MaskedUrlText.Opacity = 0;
        }
        else
        {
            AddressBarPlaceholder.Visibility = Visibility.Collapsed;
            if (_isUrlHidden)
            {
                MaskedUrlText.Visibility = Visibility.Visible;
                MaskedUrlText.Opacity = 1;
                AddressBar.Opacity = 0;
            }
            else
            {
                MaskedUrlText.Visibility = Visibility.Collapsed;
                MaskedUrlText.Opacity = 0;
                AddressBar.Opacity = 1;
            }
        }
    }

    private void AddressBar_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            NavigateTo(AddressBar.Text);
            Keyboard.ClearFocus();
            if (_isUrlHidden)
            {
                ApplyUrlPrivacyState(animated: true);
            }
        }
    }

    private void AddressBar_GotFocus(object sender, RoutedEventArgs e)
    {
        if (_isUrlHidden)
        {
            // Temporarily show real text for comfortable editing
            MaskedUrlText.Visibility = Visibility.Collapsed;
            AddressBar.Opacity = 1;
        }
        AddressBar.SelectAll();
    }

    private void AddressBar_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_isUrlHidden)
        {
            MaskedUrlText.Visibility = Visibility.Visible;
            MaskedUrlText.Opacity = 1;
            AddressBar.Opacity = 0;
        }
    }

    private void ToggleUrlPrivacyBtn_Click(object sender, RoutedEventArgs e)
    {
        _isUrlHidden = !_isUrlHidden;
        ApplyUrlPrivacyState(animated: true);
    }

    private void ApplyUrlPrivacyState(bool animated)
    {
        var eyeSlash = ToggleUrlPrivacyBtn.Template.FindName("EyeSlashIcon", ToggleUrlPrivacyBtn) as System.Windows.Shapes.Path;
        var eyeCheck = ToggleUrlPrivacyBtn.Template.FindName("EyeCheckIcon", ToggleUrlPrivacyBtn) as System.Windows.Shapes.Path;
        var iconScale = ToggleUrlPrivacyBtn.Template.FindName("IconScale", ToggleUrlPrivacyBtn) as ScaleTransform;

        // Button icon micro-bounce animation
        if (animated && iconScale != null)
        {
            var scaleAnim = new DoubleAnimation(0.75, 1, TimeSpan.FromSeconds(0.25))
            {
                EasingFunction = new BackEase { Amplitude = 0.5, EasingMode = EasingMode.EaseOut }
            };
            iconScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            iconScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
        }

        bool hasUrl = !string.IsNullOrEmpty(AddressBar.Text) && AddressBar.Text != "glance://newtab";

        if (_isUrlHidden)
        {
            ToggleUrlPrivacyBtn.ToolTip = "Show URL";

            // Fade out EyeSlash, Fade in EyeCheck
            if (eyeSlash != null && eyeCheck != null)
            {
                eyeSlash.Visibility = Visibility.Collapsed;
                eyeCheck.Visibility = Visibility.Visible;
                if (animated)
                {
                    var fade = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.2));
                    eyeCheck.BeginAnimation(UIElement.OpacityProperty, fade);
                }
                else
                {
                    eyeCheck.Opacity = 1;
                }
            }

            if (hasUrl)
            {
                // Animate URL masking
                MaskedUrlText.Visibility = Visibility.Visible;
                AddressBarPlaceholder.Visibility = Visibility.Collapsed;

                if (animated)
                {
                    var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromSeconds(0.18));
                    var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.18));
                    AddressBar.BeginAnimation(UIElement.OpacityProperty, fadeOut);
                    MaskedUrlText.BeginAnimation(UIElement.OpacityProperty, fadeIn);
                }
                else
                {
                    AddressBar.Opacity = 0;
                    MaskedUrlText.Opacity = 1;
                }
            }
            else
            {
                // No URL to mask (on empty home page)
                MaskedUrlText.Visibility = Visibility.Collapsed;
                MaskedUrlText.Opacity = 0;
                AddressBarPlaceholder.Visibility = Visibility.Visible;
                AddressBar.Opacity = 1;
            }
        }
        else
        {
            ToggleUrlPrivacyBtn.ToolTip = "Hide URL";

            // Fade out EyeCheck, Fade in EyeSlash
            if (eyeSlash != null && eyeCheck != null)
            {
                eyeCheck.Visibility = Visibility.Collapsed;
                eyeSlash.Visibility = Visibility.Visible;
                if (animated)
                {
                    var fade = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.2));
                    eyeSlash.BeginAnimation(UIElement.OpacityProperty, fade);
                }
                else
                {
                    eyeSlash.Opacity = 1;
                }
            }

            // Animate URL revealing
            if (animated)
            {
                var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromSeconds(0.18));
                var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.18));
                fadeOut.Completed += (_, _) => MaskedUrlText.Visibility = Visibility.Collapsed;
                MaskedUrlText.BeginAnimation(UIElement.OpacityProperty, fadeOut);
                AddressBar.BeginAnimation(UIElement.OpacityProperty, fadeIn);
            }
            else
            {
                MaskedUrlText.Visibility = Visibility.Collapsed;
                MaskedUrlText.Opacity = 0;
                AddressBar.Opacity = 1;
            }

            AddressBarPlaceholder.Visibility = string.IsNullOrEmpty(AddressBar.Text) ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    // ═══════════════════════════════════════════════════════════
    // Window controls & TitleBar Dragging
    // ═══════════════════════════════════════════════════════════

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            MaximizeBtn_Click(sender, e);
            return;
        }
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void MinimizeBtn_Click(object sender, RoutedEventArgs e)
        => WindowState = WindowState.Minimized;

    private void MaximizeBtn_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
        UpdateMaximizeButton();
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
        => Close();

    private void SettingsMenuItem_Click(object sender, RoutedEventArgs e)
    {
        MenuBtn.IsChecked = false;
        
        var settings = SettingsService.Load();
        
        RadioGoogle.Checked -= SearchEngine_Checked;
        RadioYandex.Checked -= SearchEngine_Checked;
        RadioDuckDuckGo.Checked -= SearchEngine_Checked;
        RadioBing.Checked -= SearchEngine_Checked;
        RadioEcosia.Checked -= SearchEngine_Checked;
        RadioLangEnglish.Checked -= Language_Checked;
        RadioLangRussian.Checked -= Language_Checked;
        RadioLangUzbek.Checked -= Language_Checked;

        switch (settings.SearchEngine)
        {
            case SearchEngineType.Yandex: RadioYandex.IsChecked = true; break;
            case SearchEngineType.DuckDuckGo: RadioDuckDuckGo.IsChecked = true; break;
            case SearchEngineType.Bing: RadioBing.IsChecked = true; break;
            case SearchEngineType.Ecosia: RadioEcosia.IsChecked = true; break;
            default: RadioGoogle.IsChecked = true; break;
        }

        switch (settings.Language)
        {
            case AppLanguage.Russian: RadioLangRussian.IsChecked = true; break;
            case AppLanguage.Uzbek: RadioLangUzbek.IsChecked = true; break;
            default: RadioLangEnglish.IsChecked = true; break;
        }
            
        RadioGoogle.Checked += SearchEngine_Checked;
        RadioYandex.Checked += SearchEngine_Checked;
        RadioDuckDuckGo.Checked += SearchEngine_Checked;
        RadioBing.Checked += SearchEngine_Checked;
        RadioEcosia.Checked += SearchEngine_Checked;
        RadioLangEnglish.Checked += Language_Checked;
        RadioLangRussian.Checked += Language_Checked;
        RadioLangUzbek.Checked += Language_Checked;

        PopulateSettingsProfiles();
        ShowModal(SettingsModal);
    }

    private void Language_Checked(object sender, RoutedEventArgs e)
    {
        if (RadioLangEnglish.IsChecked == true)
            LocalizationService.CurrentLanguage = AppLanguage.English;
        else if (RadioLangRussian.IsChecked == true)
            LocalizationService.CurrentLanguage = AppLanguage.Russian;
        else if (RadioLangUzbek.IsChecked == true)
            LocalizationService.CurrentLanguage = AppLanguage.Uzbek;

        ApplyLocalization();
    }
    
    // ═══════════════════════════════════════════════════════════
    // Modals & Fullscreen Overlays
    // ═══════════════════════════════════════════════════════════

    private async void ShowModal(FrameworkElement modal)
    {
        // Capture active webpage screenshot for 90% hardware-accelerated blurred backdrop
        var wv = GetActiveWebView();
        if (wv?.CoreWebView2 != null && _activeTab?.Url != "glance://newtab")
        {
            try
            {
                using var ms = new MemoryStream();
                await wv.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, ms);
                ms.Position = 0;
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.StreamSource = ms;
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();
                ModalBackdropSnapshot.Source = bmp;
                ModalBackdropSnapshot.Visibility = Visibility.Visible;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Glance Snapshot] Error: {ex.Message}");
                ModalBackdropSnapshot.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            ModalBackdropSnapshot.Visibility = Visibility.Collapsed;
        }

        // Hide WebView2 to fix WPF Airspace issue (HwndHost draws over WPF elements)
        WebViewContainer.Visibility = Visibility.Hidden;
        
        OverlayLayer.Visibility = Visibility.Visible;
        OverlayLayer.Opacity = 0;
        modal.Visibility = Visibility.Visible;
        
        var bgFade = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.2));
        OverlayLayer.BeginAnimation(UIElement.OpacityProperty, bgFade);

        // Apply 90% Blur to New Tab Home View
        NewTabHomeView.Effect = new System.Windows.Media.Effects.BlurEffect
        {
            Radius = 40,
            RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance
        };

        if (modal.RenderTransform is ScaleTransform scaleTransform)
        {
            scaleTransform.ScaleX = 0.95;
            scaleTransform.ScaleY = 0.95;
            var scaleAnim = new DoubleAnimation(0.95, 1, TimeSpan.FromSeconds(0.25)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
        }

        var fadeAnim = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.2));
        modal.BeginAnimation(UIElement.OpacityProperty, fadeAnim);
    }

    private void HideModal(FrameworkElement modal)
    {
        var bgFade = new DoubleAnimation(1, 0, TimeSpan.FromSeconds(0.2));
        var fadeAnim = new DoubleAnimation(1, 0, TimeSpan.FromSeconds(0.2));

        bgFade.Completed += (_, _) => 
        {
            OverlayLayer.Visibility = Visibility.Collapsed;
            modal.Visibility = Visibility.Collapsed;
            ModalBackdropSnapshot.Source = null;
            ModalBackdropSnapshot.Visibility = Visibility.Collapsed;
            
            // Remove Blur
            NewTabHomeView.Effect = null;

            // Restore WebView2 if not on newtab
            if (_activeTab?.Url != "glance://newtab")
            {
                WebViewContainer.Visibility = Visibility.Visible;
            }
        };

        OverlayLayer.BeginAnimation(UIElement.OpacityProperty, bgFade);
        modal.BeginAnimation(UIElement.OpacityProperty, fadeAnim);
        
        if (modal.RenderTransform is ScaleTransform scaleTransform)
        {
            var scaleAnim = new DoubleAnimation(1, 0.95, TimeSpan.FromSeconds(0.2)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
            scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
        }
    }

    private void ShowSuccessToast()
    {
        SuccessToast.BeginAnimation(UIElement.OpacityProperty, null);
        var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.15));
        SuccessToast.BeginAnimation(UIElement.OpacityProperty, fadeIn);

        Task.Delay(1800).ContinueWith(_ =>
        {
            Dispatcher.Invoke(() => 
            {
                var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromSeconds(0.4));
                SuccessToast.BeginAnimation(UIElement.OpacityProperty, fadeOut);
            });
        });
    }



    private void SearchEngine_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        SearchEngineType engine = SearchEngineType.Google;
        if (RadioYandex.IsChecked == true) engine = SearchEngineType.Yandex;
        else if (RadioDuckDuckGo.IsChecked == true) engine = SearchEngineType.DuckDuckGo;
        else if (RadioBing.IsChecked == true) engine = SearchEngineType.Bing;
        else if (RadioEcosia.IsChecked == true) engine = SearchEngineType.Ecosia;

        SettingsService.SetSearchEngine(engine);
        UpdateHomeSearchPlaceholder();
        ShowSuccessToast();
    }

    private void Settings_Close_Click(object sender, RoutedEventArgs e)
    {
        HideModal(SettingsModal);
    }
    
    private void CloseConfirm_Cancel_Click(object sender, RoutedEventArgs e)
    {
        HideModal(CloseConfirmModal);
    }

    private void CloseConfirm_Exit_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    // ═══════════════════════════════════════════════════════════
    // Clear Site LocalStorage & Data
    // ═══════════════════════════════════════════════════════════

    private void ClearSiteStorage_Click(object sender, RoutedEventArgs e)
    {
        ClearStorageConfirmModal.Visibility = Visibility.Visible;
        ClearStorageConfirmModal.Opacity = 0;

        if (ClearStorageConfirmModal.RenderTransform is ScaleTransform st)
        {
            st.ScaleX = 0.92;
            st.ScaleY = 0.92;
            var scaleAnim = new DoubleAnimation(0.92, 1, TimeSpan.FromSeconds(0.2))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
        }

        var fadeAnim = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.18));
        ClearStorageConfirmModal.BeginAnimation(UIElement.OpacityProperty, fadeAnim);
    }

    private void ClearStorageConfirm_Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (ClearStorageConfirmModal.RenderTransform is ScaleTransform st)
        {
            var scaleAnim = new DoubleAnimation(1, 0.92, TimeSpan.FromSeconds(0.18))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
        }

        var fadeAnim = new DoubleAnimation(1, 0, TimeSpan.FromSeconds(0.15));
        fadeAnim.Completed += (_, _) =>
        {
            ClearStorageConfirmModal.Visibility = Visibility.Collapsed;
        };
        ClearStorageConfirmModal.BeginAnimation(UIElement.OpacityProperty, fadeAnim);
    }

    private async void ClearStorageConfirm_Proceed_Click(object sender, RoutedEventArgs e)
    {
        ClearStorageConfirm_Cancel_Click(sender, e);
        await ClearSiteLocalStorageAsync();
    }

    private async Task ClearSiteLocalStorageAsync()
    {
        var wv = GetActiveWebView();
        if (wv?.CoreWebView2 != null)
        {
            try
            {
                // Clear site LocalStorage, IndexedDB, WebSql, ServiceWorkers, and Cache
                await wv.CoreWebView2.Profile.ClearBrowsingDataAsync(
                    CoreWebView2BrowsingDataKinds.LocalStorage |
                    CoreWebView2BrowsingDataKinds.IndexedDb |
                    CoreWebView2BrowsingDataKinds.WebSql |
                    CoreWebView2BrowsingDataKinds.ServiceWorkers |
                    CoreWebView2BrowsingDataKinds.CacheStorage |
                    CoreWebView2BrowsingDataKinds.DiskCache);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Glance] Error clearing site storage: {ex.Message}");
            }
        }

        ShowSuccessToast();
    }

    // ═══════════════════════════════════════════════════════════
    // Apple-Style New Tab Home Page & Shortcuts Management
    // ═══════════════════════════════════════════════════════════

    private void UpdateHomeSearchPlaceholder()
    {
        string engineName = SettingsService.GetSearchEngineName();
        HomeSearchPlaceholder.Text = $"Search with {engineName} or type a URL...";
    }

    private void HomeSearchBar_TextChanged(object sender, TextChangedEventArgs e)
    {
        HomeSearchPlaceholder.Visibility = string.IsNullOrEmpty(HomeSearchBar.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void HomeSearchBar_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            NavigateTo(HomeSearchBar.Text);
            HomeSearchBar.Text = "";
            Keyboard.ClearFocus();
        }
    }

    private void HomeSearchBtn_Click(object sender, RoutedEventArgs e)
    {
        NavigateTo(HomeSearchBar.Text);
        HomeSearchBar.Text = "";
    }

    private void RebuildShortcutsUI()
    {
        ShortcutsWrapPanel.Children.Clear();
        var shortcuts = LocalStorageService.GetShortcuts();

        foreach (var shortcut in shortcuts)
        {
            ShortcutsWrapPanel.Children.Add(CreateShortcutTile(shortcut));
        }

        ShortcutsWrapPanel.Children.Add(CreateAddShortcutTile());
        ShortcutsWrapPanel.HorizontalAlignment = HorizontalAlignment.Center;
    }

    private FrameworkElement CreateShortcutTile(QuickShortcut shortcut)
    {
        var border = new Border
        {
            Width = 100,
            Height = 100,
            Margin = new Thickness(7),
            Background = new SolidColorBrush(Color.FromRgb(18, 18, 21)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(34, 34, 40)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Cursor = Cursors.Hand,
            Tag = shortcut
        };

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Center icon badge
        var iconBadge = new Border
        {
            Width = 44,
            Height = 44,
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Color.FromRgb(28, 28, 34)),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        string initial = !string.IsNullOrEmpty(shortcut.Title) ? shortcut.Title[0].ToString().ToUpper() : "★";
        var letterText = new TextBlock
        {
            Text = initial,
            FontSize = 16,
            FontWeight = FontWeights.Bold,
            FontFamily = (FontFamily)FindResource("InterFont"),
            Foreground = new SolidColorBrush(Color.FromRgb(240, 240, 240)),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        // Try load favicon
        string faviconUrl = "";
        try
        {
            var uri = new Uri(shortcut.Url.StartsWith("http") ? shortcut.Url : "https://" + shortcut.Url);
            faviconUrl = $"https://www.google.com/s2/favicons?domain={uri.Host}&sz=64";
        }
        catch { }

        if (!string.IsNullOrEmpty(faviconUrl))
        {
            var img = new Image
            {
                Width = 24,
                Height = 24,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(faviconUrl, UriKind.Absolute);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bmp.EndInit();
            bmp.DownloadCompleted += (_, _) => { iconBadge.Child = img; };
            bmp.DownloadFailed += (_, _) => { iconBadge.Child = letterText; };
            img.Source = bmp;
            iconBadge.Child = img;
        }
        else
        {
            iconBadge.Child = letterText;
        }

        Grid.SetRow(iconBadge, 0);

        // Title
        var titleText = new TextBlock
        {
            Text = shortcut.Title,
            FontSize = 12,
            FontFamily = (FontFamily)FindResource("InterFont"),
            Foreground = new SolidColorBrush(Color.FromRgb(205, 205, 210)),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(6, 0, 6, 10)
        };
        Grid.SetRow(titleText, 1);

        // Three Dots '⋯' button in top-right
        var dotsBtn = new Button
        {
            Content = "⋯",
            FontSize = 14,
            FontWeight = FontWeights.Bold,
            Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.FromArgb(220, 36, 36, 44)),
            BorderThickness = new Thickness(0),
            Width = 24,
            Height = 24,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 5, 5, 0),
            Opacity = 0,
            Cursor = Cursors.Hand
        };

        var dotsTemplate = new ControlTemplate(typeof(Button));
        var dotsBorderFactory = new FrameworkElementFactory(typeof(Border));
        dotsBorderFactory.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(40, 40, 48)));
        dotsBorderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
        var dotsContent = new FrameworkElementFactory(typeof(ContentPresenter));
        dotsContent.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        dotsContent.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        dotsBorderFactory.AppendChild(dotsContent);
        dotsTemplate.VisualTree = dotsBorderFactory;
        dotsBtn.Template = dotsTemplate;

        // Custom Dark Apple-Style Popup Menu (Zero White Margins)
        var popup = new System.Windows.Controls.Primitives.Popup
        {
            PlacementTarget = dotsBtn,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true,
            PopupAnimation = System.Windows.Controls.Primitives.PopupAnimation.Fade
        };

        var menuBorder = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(20, 20, 24)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(44, 44, 54)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(4),
            Margin = new Thickness(0, 4, 0, 0),
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 16,
                ShadowDepth = 3,
                Opacity = 0.5,
                Color = Colors.Black
            }
        };

        var menuStack = new StackPanel { Width = 126 };

        const string editPathData = "M3 17.25V21h3.75L17.81 9.94l-3.75-3.75L3 17.25zM20.71 7.04c.39-.39.39-1.02 0-1.41l-2.34-2.34c-.39-.39-1.02-.39-1.41 0l-1.83 1.83 3.75 3.75 1.83-1.83z";
        const string deletePathData = "M6 19c0 1.1.9 2 2 2h8c1.1 0 2-.9 2-2V7H6v12zM19 4h-3.5l-1-1h-5l-1 1H5v2h14V4z";

        var editBtn = CreateMenuItemButton(editPathData, LocalizationService.Get("Edit"), Color.FromRgb(240, 240, 245), Color.FromRgb(255, 255, 255), Color.FromRgb(38, 38, 48));
        editBtn.Click += (s, ev) =>
        {
            ev.Handled = true;
            popup.IsOpen = false;
            ShowEditShortcutModal(shortcut);
        };

        var deleteBtn = CreateMenuItemButton(deletePathData, LocalizationService.Get("Delete"), Color.FromRgb(248, 113, 113), Color.FromRgb(248, 113, 113), Color.FromRgb(52, 20, 24));
        deleteBtn.Click += (s, ev) =>
        {
            ev.Handled = true;
            popup.IsOpen = false;
            LocalStorageService.DeleteShortcut(shortcut.Id);
            RebuildShortcutsUI();
            ShowToast(LocalizationService.Get("ProfileDeleted"));
        };

        menuStack.Children.Add(editBtn);
        menuStack.Children.Add(deleteBtn);
        menuBorder.Child = menuStack;
        popup.Child = menuBorder;

        dotsBtn.Click += (s, ev) =>
        {
            ev.Handled = true;
            popup.IsOpen = true;
        };

        grid.Children.Add(iconBadge);
        grid.Children.Add(titleText);
        grid.Children.Add(dotsBtn);
        grid.Children.Add(popup);
        border.Child = grid;

        border.MouseEnter += (_, _) =>
        {
            border.Background = new SolidColorBrush(Color.FromRgb(28, 28, 34));
            border.BorderBrush = new SolidColorBrush(Color.FromRgb(56, 56, 66));
            dotsBtn.Opacity = 1;
        };

        border.MouseLeave += (_, _) =>
        {
            border.Background = new SolidColorBrush(Color.FromRgb(18, 18, 21));
            border.BorderBrush = new SolidColorBrush(Color.FromRgb(34, 34, 40));
            if (!popup.IsOpen)
                dotsBtn.Opacity = 0;
        };

        popup.Closed += (_, _) =>
        {
            if (!border.IsMouseOver)
                dotsBtn.Opacity = 0;
        };

        // Smooth Drag-and-Drop Reordering + Click Handling
        Point? dragStartPoint = null;
        bool isDraggingTile = false;

        border.MouseLeftButtonDown += (s, ev) =>
        {
            if (ev.OriginalSource is DependencyObject dep && (dep == dotsBtn || dep is TextBlock tb && tb.Text == "⋯"))
                return;

            dragStartPoint = ev.GetPosition(ShortcutsWrapPanel);
            isDraggingTile = false;
            border.CaptureMouse();
        };

        border.MouseMove += (s, ev) =>
        {
            if (dragStartPoint.HasValue && ev.LeftButton == MouseButtonState.Pressed)
            {
                var currentPos = ev.GetPosition(ShortcutsWrapPanel);
                var diff = currentPos - dragStartPoint.Value;

                if (!isDraggingTile && (Math.Abs(diff.X) > 6 || Math.Abs(diff.Y) > 6))
                {
                    isDraggingTile = true;
                    Panel.SetZIndex(border, 100);
                    border.Opacity = 0.8;
                    border.RenderTransform = new ScaleTransform(1.06, 1.06);
                    border.Effect = new System.Windows.Media.Effects.DropShadowEffect
                    {
                        BlurRadius = 24,
                        ShadowDepth = 6,
                        Opacity = 0.6,
                        Color = Colors.Black
                    };
                }

                if (isDraggingTile)
                {
                    for (int i = 0; i < ShortcutsWrapPanel.Children.Count; i++)
                    {
                        if (ShortcutsWrapPanel.Children[i] is Border targetTile && targetTile != border && targetTile.Tag is QuickShortcut)
                        {
                            var targetBounds = targetTile.TransformToAncestor(ShortcutsWrapPanel).TransformBounds(new Rect(0, 0, targetTile.ActualWidth, targetTile.ActualHeight));
                            if (targetBounds.Contains(currentPos))
                            {
                                int oldIdx = ShortcutsWrapPanel.Children.IndexOf(border);
                                int newIdx = i;
                                if (oldIdx >= 0 && newIdx >= 0 && oldIdx != newIdx)
                                {
                                    ShortcutsWrapPanel.Children.RemoveAt(oldIdx);
                                    ShortcutsWrapPanel.Children.Insert(newIdx, border);
                                }
                                break;
                            }
                        }
                    }
                }
            }
        };

        border.MouseLeftButtonUp += (s, ev) =>
        {
            if (border.IsMouseCaptured)
                border.ReleaseMouseCapture();

            if (isDraggingTile)
            {
                isDraggingTile = false;
                Panel.SetZIndex(border, 0);
                border.Opacity = 1.0;
                border.RenderTransform = null;
                border.Effect = null;

                // Persist new shortcuts order
                var newOrder = new List<QuickShortcut>();
                foreach (UIElement child in ShortcutsWrapPanel.Children)
                {
                    if (child is Border b && b.Tag is QuickShortcut sc)
                    {
                        newOrder.Add(sc);
                    }
                }
                LocalStorageService.SaveShortcuts(newOrder);
            }
            else if (dragStartPoint.HasValue)
            {
                NavigateTo(shortcut.Url);
            }

            dragStartPoint = null;
        };

        return border;
    }

    private Button CreateMenuItemButton(string pathData, string text, Color textColor, Color iconColor, Color hoverBg)
    {
        var btn = new Button
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            Height = 32,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 1, 0, 1)
        };

        var template = new ControlTemplate(typeof(Button));
        var borderFactory = new FrameworkElementFactory(typeof(Border));
        borderFactory.Name = "ItemBorder";
        borderFactory.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        borderFactory.SetValue(Border.PaddingProperty, new Thickness(10, 0, 12, 0));

        var stackFactory = new FrameworkElementFactory(typeof(StackPanel));
        stackFactory.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        stackFactory.SetValue(StackPanel.VerticalAlignmentProperty, VerticalAlignment.Center);

        var iconPath = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
        iconPath.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse(pathData));
        iconPath.SetValue(System.Windows.Shapes.Path.FillProperty, new SolidColorBrush(iconColor));
        iconPath.SetValue(System.Windows.Shapes.Path.WidthProperty, 13.0);
        iconPath.SetValue(System.Windows.Shapes.Path.HeightProperty, 13.0);
        iconPath.SetValue(System.Windows.Shapes.Path.StretchProperty, Stretch.Uniform);
        iconPath.SetValue(System.Windows.Shapes.Path.MarginProperty, new Thickness(0, 0, 10, 0));
        iconPath.SetValue(System.Windows.Shapes.Path.VerticalAlignmentProperty, VerticalAlignment.Center);

        var textBlock = new FrameworkElementFactory(typeof(TextBlock));
        textBlock.SetValue(TextBlock.TextProperty, text);
        textBlock.SetValue(TextBlock.FontSizeProperty, 12.5);
        textBlock.SetValue(TextBlock.FontFamilyProperty, (FontFamily)FindResource("InterFont"));
        textBlock.SetValue(TextBlock.FontWeightProperty, FontWeights.Medium);
        textBlock.SetValue(TextBlock.ForegroundProperty, new SolidColorBrush(textColor));
        textBlock.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);

        stackFactory.AppendChild(iconPath);
        stackFactory.AppendChild(textBlock);
        borderFactory.AppendChild(stackFactory);
        template.VisualTree = borderFactory;

        var trigger = new Trigger { Property = Button.IsMouseOverProperty, Value = true };
        trigger.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(hoverBg), "ItemBorder"));
        template.Triggers.Add(trigger);

        btn.Template = template;
        return btn;
    }

    private FrameworkElement CreateAddShortcutTile()
    {
        var border = new Border
        {
            Width = 100,
            Height = 100,
            Margin = new Thickness(7),
            Background = Brushes.Transparent,
            BorderBrush = new SolidColorBrush(Color.FromRgb(44, 44, 52)),
            BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(16),
            Cursor = Cursors.Hand
        };

        var stack = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        var plusText = new TextBlock
        {
            Text = "+",
            FontSize = 24,
            FontWeight = FontWeights.Light,
            FontFamily = (FontFamily)FindResource("InterFont"),
            Foreground = new SolidColorBrush(Color.FromRgb(119, 119, 130)),
            HorizontalAlignment = HorizontalAlignment.Center
        };

        var labelText = new TextBlock
        {
            Text = LocalizationService.Get("AddSite"),
            FontSize = 11,
            FontFamily = (FontFamily)FindResource("InterFont"),
            Foreground = new SolidColorBrush(Color.FromRgb(119, 119, 130)),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 0)
        };

        stack.Children.Add(plusText);
        stack.Children.Add(labelText);
        border.Child = stack;

        border.MouseEnter += (_, _) =>
        {
            border.Background = new SolidColorBrush(Color.FromRgb(18, 18, 22));
            border.BorderBrush = new SolidColorBrush(Color.FromRgb(85, 85, 102));
            plusText.Foreground = Brushes.White;
            labelText.Foreground = Brushes.White;
        };

        border.MouseLeave += (_, _) =>
        {
            border.Background = Brushes.Transparent;
            border.BorderBrush = new SolidColorBrush(Color.FromRgb(44, 44, 52));
            plusText.Foreground = new SolidColorBrush(Color.FromRgb(119, 119, 130));
            labelText.Foreground = new SolidColorBrush(Color.FromRgb(119, 119, 130));
        };

        border.MouseLeftButtonDown += (_, _) =>
        {
            ShowAddShortcutModal();
        };

        return border;
    }

    private Guid? _editingShortcutId = null;

    private void ShowAddShortcutModal()
    {
        _editingShortcutId = null;
        ShortcutModalTitle.Text = LocalizationService.Get("AddShortcutTitle");
        ShortcutModalSubtitle.Text = LocalizationService.Get("ShortcutSubtitle");
        ShortcutModalActionBtn.Content = LocalizationService.Get("Add");
        BtnShortcutCancel.Content = LocalizationService.Get("Cancel");
        NewShortcutTitleInput.Text = "";
        NewShortcutUrlInput.Text = "https://";
        ShowModal(AddShortcutModal);
        NewShortcutTitleInput.Focus();
    }

    private void ShowEditShortcutModal(QuickShortcut shortcut)
    {
        _editingShortcutId = shortcut.Id;
        ShortcutModalTitle.Text = LocalizationService.Get("EditShortcutTitle");
        ShortcutModalSubtitle.Text = LocalizationService.Get("ShortcutSubtitle");
        ShortcutModalActionBtn.Content = LocalizationService.Get("Save");
        BtnShortcutCancel.Content = LocalizationService.Get("Cancel");
        NewShortcutTitleInput.Text = shortcut.Title;
        NewShortcutUrlInput.Text = shortcut.Url;
        ShowModal(AddShortcutModal);
        NewShortcutTitleInput.Focus();
    }

    private void AddShortcut_Cancel_Click(object sender, RoutedEventArgs e)
    {
        HideModal(AddShortcutModal);
    }

    private void AddShortcut_Save_Click(object sender, RoutedEventArgs e)
    {
        string title = NewShortcutTitleInput.Text.Trim();
        string url = NewShortcutUrlInput.Text.Trim();

        if (string.IsNullOrWhiteSpace(title))
            title = "Site";

        if (string.IsNullOrWhiteSpace(url) || url == "https://")
        {
            return;
        }

        if (!url.StartsWith("http://") && !url.StartsWith("https://"))
            url = "https://" + url;

        if (_editingShortcutId == null)
        {
            LocalStorageService.AddShortcut(new QuickShortcut
            {
                Title = title,
                Url = url
            });
            ShowToast("Shortcut added!");
        }
        else
        {
            LocalStorageService.UpdateShortcut(new QuickShortcut
            {
                Id = _editingShortcutId.Value,
                Title = title,
                Url = url
            });
            ShowToast("Shortcut updated!");
        }

        HideModal(AddShortcutModal);
        RebuildShortcutsUI();
    }

    // ═══════════════════════════════════════════════════════════
    // 24-Hour Visited Tabs & History Dropdown
    // ═══════════════════════════════════════════════════════════

    private void RecentHistoryBtn_Click(object sender, RoutedEventArgs e)
    {
        if (RecentHistoryPopup.IsOpen)
        {
            RecentHistoryPopup.IsOpen = false;
        }
        else
        {
            PopulateRecentHistory();
            RecentHistoryPopup.IsOpen = true;
        }
    }

    private void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        LocalStorageService.ClearHistory();
        PopulateRecentHistory();
        ShowToast("Recent history cleared");
    }

    private void PopulateRecentHistory()
    {
        RecentHistoryItemsStack.Children.Clear();
        var history = LocalStorageService.GetRecentHistory24h();

        if (history.Count == 0)
        {
            var emptyPanel = new StackPanel
            {
                Margin = new Thickness(0, 32, 0, 32),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            var emptyIcon = new TextBlock
            {
                Text = "🕒",
                FontSize = 24,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 8)
            };
            var emptyText = new TextBlock
            {
                Text = "No websites visited in the last 24 hours",
                FontSize = 12,
                FontFamily = (FontFamily)FindResource("InterFont"),
                Foreground = new SolidColorBrush(Color.FromRgb(102, 102, 112)),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            emptyPanel.Children.Add(emptyIcon);
            emptyPanel.Children.Add(emptyText);
            RecentHistoryItemsStack.Children.Add(emptyPanel);
            return;
        }

        foreach (var entry in history)
        {
            RecentHistoryItemsStack.Children.Add(CreateHistoryRow(entry));
        }
    }

    private FrameworkElement CreateHistoryRow(HistoryEntry entry)
    {
        var border = new Border
        {
            Height = 46,
            CornerRadius = new CornerRadius(8),
            Background = Brushes.Transparent,
            Margin = new Thickness(0, 1, 0, 1),
            Padding = new Thickness(8, 4, 8, 4),
            Cursor = Cursors.Hand,
            Tag = entry
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Favicon badge
        var iconBadge = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(7),
            Background = new SolidColorBrush(Color.FromRgb(30, 30, 38)),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0)
        };

        string faviconUrl = $"https://www.google.com/s2/favicons?domain={entry.Host}&sz=64";
        var img = new Image
        {
            Width = 16,
            Height = 16,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);

        var letterText = new TextBlock
        {
            Text = !string.IsNullOrEmpty(entry.Title) ? entry.Title[0].ToString().ToUpper() : "🌐",
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            FontFamily = (FontFamily)FindResource("InterFont"),
            Foreground = new SolidColorBrush(Color.FromRgb(220, 220, 230)),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.UriSource = new Uri(faviconUrl, UriKind.Absolute);
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
        bmp.EndInit();
        bmp.DownloadCompleted += (_, _) => { iconBadge.Child = img; };
        bmp.DownloadFailed += (_, _) => { iconBadge.Child = letterText; };
        img.Source = bmp;
        iconBadge.Child = img;

        Grid.SetColumn(iconBadge, 0);

        // Titles & Host Stack
        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var titleBlock = new TextBlock
        {
            Text = entry.Title,
            FontSize = 12.5,
            FontWeight = FontWeights.Medium,
            FontFamily = (FontFamily)FindResource("InterFont"),
            Foreground = new SolidColorBrush(Color.FromRgb(230, 230, 235)),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var subtitleBlock = new TextBlock
        {
            Text = $"{entry.Host} • {entry.RelativeTime}",
            FontSize = 10.5,
            FontFamily = (FontFamily)FindResource("InterFont"),
            Foreground = new SolidColorBrush(Color.FromRgb(119, 119, 133)),
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 1, 0, 0)
        };
        textStack.Children.Add(titleBlock);
        textStack.Children.Add(subtitleBlock);
        Grid.SetColumn(textStack, 1);

        // Arrow icon
        var arrowBlock = new TextBlock
        {
            Text = "↗",
            FontSize = 14,
            Foreground = new SolidColorBrush(Color.FromRgb(90, 90, 105)),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 2, 0)
        };
        Grid.SetColumn(arrowBlock, 2);

        grid.Children.Add(iconBadge);
        grid.Children.Add(textStack);
        grid.Children.Add(arrowBlock);
        border.Child = grid;

        border.MouseEnter += (_, _) =>
        {
            border.Background = new SolidColorBrush(Color.FromRgb(30, 30, 38));
            titleBlock.Foreground = Brushes.White;
            arrowBlock.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
        };

        border.MouseLeave += (_, _) =>
        {
            border.Background = Brushes.Transparent;
            titleBlock.Foreground = new SolidColorBrush(Color.FromRgb(230, 230, 235));
            arrowBlock.Foreground = new SolidColorBrush(Color.FromRgb(90, 90, 105));
        };

        border.MouseLeftButtonDown += (_, _) =>
        {
            RecentHistoryPopup.IsOpen = false;
            if (_activeTab?.Url == "glance://newtab")
            {
                NavigateTo(entry.Url);
            }
            else
            {
                AddNewTab(entry.Url);
            }
        };

        return border;
    }

    // ═══════════════════════════════════════════════════════════
    // Local Profiles Management
    // ═══════════════════════════════════════════════════════════

    private string _selectedProfileEmoji = "👤";
    private string? _customPhotoPath = null;
    private string? _editingProfileId = null;

    private void UpdateAvatarControl(Image img, TextBlock txt, UserProfile prof)
    {
        if (!string.IsNullOrEmpty(prof.AvatarImagePath) && File.Exists(prof.AvatarImagePath))
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(prof.AvatarImagePath, UriKind.Absolute);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                img.Source = bmp;
                img.Visibility = Visibility.Visible;
                txt.Visibility = Visibility.Collapsed;
                return;
            }
            catch { }
        }

        img.Source = null;
        img.Visibility = Visibility.Collapsed;
        txt.Text = prof.AvatarEmoji;
        txt.Visibility = Visibility.Visible;
    }

    private void UpdateModalAvatarPreview()
    {
        if (!string.IsNullOrEmpty(_customPhotoPath) && File.Exists(_customPhotoPath))
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(_customPhotoPath, UriKind.Absolute);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                ProfileModalPreviewImg.Source = bmp;
                ProfileModalPreviewImg.Visibility = Visibility.Visible;
                ProfileModalPreviewTxt.Visibility = Visibility.Collapsed;
                ResetProfilePhotoBtn.Visibility = Visibility.Visible;
                return;
            }
            catch { }
        }

        ProfileModalPreviewImg.Source = null;
        ProfileModalPreviewImg.Visibility = Visibility.Collapsed;
        ProfileModalPreviewTxt.Text = _selectedProfileEmoji;
        ProfileModalPreviewTxt.Visibility = Visibility.Visible;
        ResetProfilePhotoBtn.Visibility = Visibility.Collapsed;
    }

    private void TopMenuPopup_Opened(object sender, EventArgs e)
    {
        var active = ProfileService.GetActiveProfile();
        UpdateAvatarControl(MenuProfileAvatarImg, MenuProfileAvatarTxt, active);
        MenuProfileName.Text = active.Name;

        MenuProfilesList.Children.Clear();
        var allProfiles = ProfileService.GetProfiles();

        foreach (var prof in allProfiles)
        {
            if (prof.IsActive) continue;

            var switchBtn = new Button
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Height = 34,
                Margin = new Thickness(0, 1, 0, 1),
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var avatarBorder = new Border
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Color.FromRgb(36, 36, 48)),
                Margin = new Thickness(0, 0, 8, 0),
                ClipToBounds = true,
                VerticalAlignment = VerticalAlignment.Center
            };
            var aGrid = new Grid();
            var img = new Image { Stretch = Stretch.UniformToFill, Visibility = Visibility.Collapsed };
            var txt = new TextBlock { Text = prof.AvatarEmoji, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            aGrid.Children.Add(img);
            aGrid.Children.Add(txt);
            avatarBorder.Child = aGrid;
            UpdateAvatarControl(img, txt, prof);
            Grid.SetColumn(avatarBorder, 0);

            var nameBlock = new TextBlock
            {
                Text = prof.Name,
                FontSize = 12.5,
                FontFamily = (FontFamily)FindResource("InterFont"),
                Foreground = new SolidColorBrush(Color.FromRgb(220, 220, 230)),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(nameBlock, 1);

            grid.Children.Add(avatarBorder);
            grid.Children.Add(nameBlock);

            var template = new ControlTemplate(typeof(Button));
            var borderFactory = new FrameworkElementFactory(typeof(Border));
            borderFactory.Name = "ItemBorder";
            borderFactory.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            borderFactory.SetValue(Border.PaddingProperty, new Thickness(8, 0, 8, 0));
            template.VisualTree = borderFactory;

            var trigger = new Trigger { Property = Button.IsMouseOverProperty, Value = true };
            trigger.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(34, 34, 44)), "ItemBorder"));
            template.Triggers.Add(trigger);

            switchBtn.Template = template;
            switchBtn.Content = grid;

            string targetId = prof.Id;
            switchBtn.Click += (_, _) =>
            {
                MenuBtn.IsChecked = false;
                SwitchToProfile(targetId);
            };

            MenuProfilesList.Children.Add(switchBtn);
        }
    }

    private void MenuEditActiveProfile_Click(object sender, RoutedEventArgs e)
    {
        MenuBtn.IsChecked = false;
        var active = ProfileService.GetActiveProfile();
        ShowEditProfileModal(active);
    }

    private void MenuAddProfile_Click(object sender, RoutedEventArgs e)
    {
        MenuBtn.IsChecked = false;
        ShowCreateProfileModal();
    }

    private void SettingsAddProfile_Click(object sender, RoutedEventArgs e)
    {
        ShowCreateProfileModal();
    }

    private void ShowCreateProfileModal()
    {
        _editingProfileId = null;
        _customPhotoPath = null;
        ProfileModalTitle.Text = LocalizationService.Get("CreateProfileTitle");
        ProfileModalSubtitle.Text = LocalizationService.Get("CreateProfileSubtitle");
        ProfileModalSaveBtn.Content = LocalizationService.Get("Create");
        BtnProfileCancel.Content = LocalizationService.Get("Cancel");
        TxtProfilePicLabel.Text = LocalizationService.Get("ProfilePictureLabel");
        BtnUploadPhoto.Content = $"📁  {LocalizationService.Get("UploadPhoto")}";
        ResetProfilePhotoBtn.Content = LocalizationService.Get("Reset");
        TxtProfileNameLabel.Text = LocalizationService.Get("ProfileNameLabel");
        TxtChooseEmojiLabel.Text = LocalizationService.Get("ChooseEmoji");
        NewProfileNameInput.Text = "";
        _selectedProfileEmoji = "👤";
        UpdateModalAvatarPreview();
        SetupProfileEmojiPicker();
        ShowModal(CreateProfileModal);
        NewProfileNameInput.Focus();
    }

    private void ShowEditProfileModal(UserProfile prof)
    {
        _editingProfileId = prof.Id;
        _customPhotoPath = prof.AvatarImagePath;
        _selectedProfileEmoji = prof.AvatarEmoji;
        ProfileModalTitle.Text = LocalizationService.Get("EditProfileTitle");
        ProfileModalSubtitle.Text = LocalizationService.Get("EditProfileSubtitle");
        ProfileModalSaveBtn.Content = LocalizationService.Get("Save");
        BtnProfileCancel.Content = LocalizationService.Get("Cancel");
        TxtProfilePicLabel.Text = LocalizationService.Get("ProfilePictureLabel");
        BtnUploadPhoto.Content = $"📁  {LocalizationService.Get("UploadPhoto")}";
        ResetProfilePhotoBtn.Content = LocalizationService.Get("Reset");
        TxtProfileNameLabel.Text = LocalizationService.Get("ProfileNameLabel");
        TxtChooseEmojiLabel.Text = LocalizationService.Get("ChooseEmoji");
        NewProfileNameInput.Text = prof.Name;
        UpdateModalAvatarPreview();
        SetupProfileEmojiPicker();
        ShowModal(CreateProfileModal);
        NewProfileNameInput.Focus();
    }

    private void UploadProfilePhoto_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Select Profile Photo",
            Filter = "Image Files (*.png;*.jpg;*.jpeg;*.webp;*.bmp)|*.png;*.jpg;*.jpeg;*.webp;*.bmp|All Files (*.*)|*.*"
        };

        if (dlg.ShowDialog() == true)
        {
            _customPhotoPath = dlg.FileName;
            UpdateModalAvatarPreview();
        }
    }

    private void ResetProfilePhoto_Click(object sender, RoutedEventArgs e)
    {
        _customPhotoPath = null;
        UpdateModalAvatarPreview();
    }

    private void SetupProfileEmojiPicker()
    {
        ProfileEmojiPickerPanel.Children.Clear();
        string[] emojis = ["👤", "💼", "🚀", "🎮", "🛡️", "💎", "🎨", "⚡", "🌐", "🦊", "🤖", "👑", "☕", "🌟"];

        foreach (var emoji in emojis)
        {
            var btn = new Button
            {
                Content = emoji,
                FontSize = 18,
                Width = 36,
                Height = 36,
                Margin = new Thickness(0, 0, 6, 6),
                Background = (emoji == _selectedProfileEmoji && string.IsNullOrEmpty(_customPhotoPath)) ? new SolidColorBrush(Color.FromRgb(48, 48, 64)) : new SolidColorBrush(Color.FromRgb(28, 28, 34)),
                BorderBrush = (emoji == _selectedProfileEmoji && string.IsNullOrEmpty(_customPhotoPath)) ? new SolidColorBrush(Color.FromRgb(59, 130, 246)) : new SolidColorBrush(Color.FromRgb(44, 44, 52)),
                BorderThickness = new Thickness(1.5),
                Cursor = Cursors.Hand
            };

            var template = new ControlTemplate(typeof(Button));
            var borderFactory = new FrameworkElementFactory(typeof(Border));
            borderFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            borderFactory.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            borderFactory.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            borderFactory.AppendChild(presenter);
            template.VisualTree = borderFactory;
            btn.Template = template;

            string selected = emoji;
            btn.Click += (_, _) =>
            {
                _selectedProfileEmoji = selected;
                _customPhotoPath = null;
                UpdateModalAvatarPreview();
                SetupProfileEmojiPicker();
            };

            ProfileEmojiPickerPanel.Children.Add(btn);
        }
    }

    private void CreateProfile_Cancel_Click(object sender, RoutedEventArgs e)
    {
        HideModal(CreateProfileModal);
    }

    private void CreateProfile_Save_Click(object sender, RoutedEventArgs e)
    {
        string name = NewProfileNameInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
            name = "Profile";

        if (_editingProfileId != null)
        {
            var prof = ProfileService.GetProfiles().FirstOrDefault(p => p.Id == _editingProfileId) ?? ProfileService.GetActiveProfile();
            prof.Name = name;
            prof.AvatarEmoji = _selectedProfileEmoji;

            if (!string.IsNullOrEmpty(_customPhotoPath) && File.Exists(_customPhotoPath) && _customPhotoPath != prof.AvatarImagePath)
            {
                prof.AvatarImagePath = ProfileService.SaveProfileCustomImage(prof.Id, _customPhotoPath);
            }
            else if (string.IsNullOrEmpty(_customPhotoPath))
            {
                prof.AvatarImagePath = null;
            }

            ProfileService.UpdateProfile(prof);
            HideModal(CreateProfileModal);
            PopulateSettingsProfiles();

            var active = ProfileService.GetActiveProfile();
            UpdateAvatarControl(MenuProfileAvatarImg, MenuProfileAvatarTxt, active);
            MenuProfileName.Text = active.Name;

            ShowToast($"Profile '{prof.Name}' updated!");
        }
        else
        {
            var prof = ProfileService.CreateProfile(name, _selectedProfileEmoji);
            if (!string.IsNullOrEmpty(_customPhotoPath) && File.Exists(_customPhotoPath))
            {
                prof.AvatarImagePath = ProfileService.SaveProfileCustomImage(prof.Id, _customPhotoPath);
                ProfileService.UpdateProfile(prof);
            }

            HideModal(CreateProfileModal);
            SwitchToProfile(prof.Id);
            ShowToast($"Profile '{prof.Name}' created!");
        }
    }

    private void SwitchToProfile(string profileId)
    {
        ProfileService.SetActiveProfile(profileId);
        LocalStorageService.ReloadForActiveProfile();
        _sharedEnvironment = null;

        // Reset all webviews and open a fresh home tab in the new profile
        foreach (var wv in _webViews.Values)
        {
            try { wv.Dispose(); } catch { }
        }
        _webViews.Clear();
        _tabs.Clear();
        _activeTab = null;
        WebViewContainer.Children.Clear();

        AddNewTab("glance://newtab");
        RebuildShortcutsUI();
        PopulateSettingsProfiles();

        var active = ProfileService.GetActiveProfile();
        UpdateAvatarControl(MenuProfileAvatarImg, MenuProfileAvatarTxt, active);
        MenuProfileName.Text = active.Name;
        ShowToast($"Profile: {active.Name}");
    }

    private void PopulateSettingsProfiles()
    {
        SettingsProfilesContainer.Children.Clear();
        var profiles = ProfileService.GetProfiles();

        foreach (var prof in profiles)
        {
            var card = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(24, 24, 30)),
                BorderBrush = prof.IsActive ? new SolidColorBrush(Color.FromRgb(59, 130, 246)) : new SolidColorBrush(Color.FromRgb(38, 38, 46)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 12, 14, 12),
                Margin = new Thickness(0, 0, 0, 8)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var avatarBadge = new Border
            {
                Width = 38,
                Height = 38,
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromRgb(36, 36, 46)),
                Margin = new Thickness(0, 0, 12, 0),
                ClipToBounds = true,
                VerticalAlignment = VerticalAlignment.Center
            };
            var aGrid = new Grid();
            var img = new Image { Stretch = Stretch.UniformToFill, Visibility = Visibility.Collapsed };
            var txt = new TextBlock { Text = prof.AvatarEmoji, FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            aGrid.Children.Add(img);
            aGrid.Children.Add(txt);
            avatarBadge.Child = aGrid;
            UpdateAvatarControl(img, txt, prof);
            Grid.SetColumn(avatarBadge, 0);

            var infoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var nameStack = new StackPanel { Orientation = Orientation.Horizontal };
            var nameBlock = new TextBlock
            {
                Text = prof.Name,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                FontFamily = (FontFamily)FindResource("InterFont"),
                Foreground = Brushes.White,
                Margin = new Thickness(0, 0, 8, 0)
            };
            nameStack.Children.Add(nameBlock);

            if (prof.IsActive)
            {
                var activeBadge = new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(40, 16, 185, 129)),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(6, 1, 6, 1),
                    VerticalAlignment = VerticalAlignment.Center
                };
                activeBadge.Child = new TextBlock
                {
                    Text = "ACTIVE",
                    FontSize = 9.5,
                    FontWeight = FontWeights.Bold,
                    FontFamily = (FontFamily)FindResource("InterFont"),
                    Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153))
                };
                nameStack.Children.Add(activeBadge);
            }

            var subBlock = new TextBlock
            {
                Text = $"Created {prof.CreatedAt.ToLocalTime():d} • 100% Isolated Data & Storage",
                FontSize = 11,
                FontFamily = (FontFamily)FindResource("InterFont"),
                Foreground = new SolidColorBrush(Color.FromRgb(119, 119, 130)),
                Margin = new Thickness(0, 2, 0, 0)
            };
            infoStack.Children.Add(nameStack);
            infoStack.Children.Add(subBlock);
            Grid.SetColumn(infoStack, 1);

            var actionsStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            // Edit button for every profile
            var editBtn = new Button
            {
                Content = "✏️",
                Style = (Style)FindResource("ModalBtn"),
                Padding = new Thickness(8, 6, 8, 6),
                FontSize = 12,
                Margin = new Thickness(0, 0, 8, 0),
                ToolTip = LocalizationService.Get("Edit")
            };
            var currentProf = prof;
            editBtn.Click += (_, _) => ShowEditProfileModal(currentProf);
            actionsStack.Children.Add(editBtn);

            if (!prof.IsActive)
            {
                var switchBtn = new Button
                {
                    Content = LocalizationService.Get("Switch"),
                    Style = (Style)FindResource("ModalBtn"),
                    Padding = new Thickness(12, 6, 12, 6),
                    FontSize = 12,
                    Margin = new Thickness(0, 0, 8, 0)
                };
                string pId = prof.Id;
                switchBtn.Click += (_, _) => SwitchToProfile(pId);
                actionsStack.Children.Add(switchBtn);

                if (profiles.Count > 1)
                {
                    var delBtn = new Button
                    {
                        Content = "🗑",
                        Style = (Style)FindResource("ModalBtn"),
                        Padding = new Thickness(8, 6, 8, 6),
                        FontSize = 12,
                        Foreground = new SolidColorBrush(Color.FromRgb(248, 113, 113)),
                        ToolTip = LocalizationService.Get("Delete")
                    };
                    delBtn.Click += (_, _) =>
                    {
                        if (ProfileService.DeleteProfile(pId))
                        {
                            PopulateSettingsProfiles();
                            ShowToast(LocalizationService.Get("ProfileDeleted"));
                        }
                    };
                    actionsStack.Children.Add(delBtn);
                }
            }

            Grid.SetColumn(actionsStack, 2);

            grid.Children.Add(avatarBadge);
            grid.Children.Add(infoStack);
            grid.Children.Add(actionsStack);
            card.Child = grid;

            SettingsProfilesContainer.Children.Add(card);
        }
    }

    private void ApplyLocalization()
    {
        // Address Bar & Nav Tooltips
        if (string.IsNullOrEmpty(AddressBar.Text) || AddressBar.Text == "glance://newtab")
        {
            AddressBarPlaceholder.Text = LocalizationService.Get("AddressBarPlaceholderEmpty");
        }
        else
        {
            AddressBarPlaceholder.Text = LocalizationService.Get("AddressBarPlaceholderSearch");
        }

        var settings = SettingsService.Load();
        string engineName = SettingsService.GetSearchEngineName(settings.SearchEngine);
        HomeSearchPlaceholder.Text = LocalizationService.Get("HomeSearchPlaceholder", engineName);

        BackBtn.ToolTip = LocalizationService.Get("TooltipBack");
        ForwardBtn.ToolTip = LocalizationService.Get("TooltipForward");
        ReloadBtn.ToolTip = LocalizationService.Get("TooltipReload");
        RecentHistoryBtn.ToolTip = LocalizationService.Get("TooltipRecentHistory");
        ToggleUrlPrivacyBtn.ToolTip = _isUrlHidden ? LocalizationService.Get("TooltipShowUrl") : LocalizationService.Get("TooltipHideUrl");

        // History Card
        TxtRecentHistoryTitle.Text = LocalizationService.Get("History24hTitle");
        TxtRecentHistorySubtitle.Text = LocalizationService.Get("History24hTitle");
        RecentHistoryClearButton.Content = LocalizationService.Get("ClearHistory");
        RecentHistoryEmptyText.Text = LocalizationService.Get("HistoryEmpty");

        // Top Menu Popup
        BtnMenuNewProfile.Content = $"＋  {LocalizationService.Get("NewProfile")}";
        BtnMenuSettings.Content = $"⚙️  {LocalizationService.Get("Settings")}";

        // Modals
        TxtCloseGlanceTitle.Text = LocalizationService.Get("CloseGlanceTitle");
        TxtCloseGlanceDesc.Text = LocalizationService.Get("CloseGlanceText");
        BtnCloseGlanceCancel.Content = LocalizationService.Get("Cancel");
        BtnCloseGlanceExit.Content = LocalizationService.Get("Exit");

        ShortcutModalTitle.Text = LocalizationService.Get("AddShortcutTitle");
        ShortcutModalSubtitle.Text = LocalizationService.Get("ShortcutSubtitle");
        TxtShortcutNameLabel.Text = LocalizationService.Get("ShortcutName");
        TxtShortcutUrlLabel.Text = LocalizationService.Get("ShortcutUrl");
        BtnShortcutCancel.Content = LocalizationService.Get("Cancel");
        ShortcutModalActionBtn.Content = LocalizationService.Get("Add");

        TxtClearStorageConfirmTitle.Text = LocalizationService.Get("ClearSiteStorageModalTitle");
        TxtClearStorageConfirmDesc.Text = LocalizationService.Get("ClearSiteStorageModalText");
        BtnClearStorageCancel.Content = LocalizationService.Get("Cancel");
        BtnClearStorageProceed.Content = LocalizationService.Get("ClearAll");

        ProfileModalTitle.Text = LocalizationService.Get("CreateProfileTitle");
        ProfileModalSubtitle.Text = LocalizationService.Get("CreateProfileSubtitle");
        TxtProfilePicLabel.Text = LocalizationService.Get("ProfilePictureLabel");
        BtnUploadPhoto.Content = $"📁  {LocalizationService.Get("UploadPhoto")}";
        ResetProfilePhotoBtn.Content = LocalizationService.Get("Reset");
        TxtProfileNameLabel.Text = LocalizationService.Get("ProfileNameLabel");
        TxtChooseEmojiLabel.Text = LocalizationService.Get("ChooseEmoji");
        BtnProfileCancel.Content = LocalizationService.Get("Cancel");
        ProfileModalSaveBtn.Content = LocalizationService.Get("Save");

        // Settings View
        TxtSettingsLangTitle.Text = LocalizationService.Get("LanguageSectionTitle");
        TxtSettingsLangSubtitle.Text = LocalizationService.Get("LanguageSectionSubtitle");
        TxtSettingsProfilesTitle.Text = LocalizationService.Get("ProfilesSectionTitle");
        TxtSettingsProfilesSubtitle.Text = LocalizationService.Get("ProfilesSectionSubtitle");
        BtnSettingsCreateProfile.Content = $"＋  {LocalizationService.Get("CreateProfileBtn")}";
        TxtSettingsSearchEngineTitle.Text = LocalizationService.Get("SearchEngineSectionTitle");
        TxtSettingsSearchEngineSubtitle.Text = LocalizationService.Get("SearchEngineSectionSubtitle");
        TxtSettingsSiteDataTitle.Text = LocalizationService.Get("SiteDataSectionTitle");
        TxtSettingsSiteDataSubtitle.Text = LocalizationService.Get("SiteDataSectionSubtitle");
        TxtClearSiteDataCardTitle.Text = LocalizationService.Get("ClearSiteDataCardTitle");
        TxtClearSiteDataCardDesc.Text = LocalizationService.Get("ClearSiteDataCardSubtitle");
        TxtBtnClearStorage.Text = LocalizationService.Get("ClearSiteStorageBtn");
        TxtAntiCensorshipTitle.Text = LocalizationService.Get("AntiCensorshipTitle");
        TxtAntiCensorshipDesc.Text = LocalizationService.Get("AntiCensorshipSubtitle");

        RebuildShortcutsUI();
        PopulateSettingsProfiles();
    }

    // ═══════════════════════════════════════════════════════════
    // Split Screen (Side-by-Side Dual Tabs)
    // ═══════════════════════════════════════════════════════════

    public void JoinTabs(BrowserTab left, BrowserTab right)
    {
        _isSplitActive = true;
        _leftTab = left;
        _rightTab = right;
        _focusedPane = PaneSide.Left;
        _activeTab = left;

        SplitterBar.Visibility = Visibility.Visible;
        RightPaneContainer.Visibility = Visibility.Visible;
        SplitterCol.Width = GridLength.Auto;
        LeftSplitCol.Width = new GridLength(1, GridUnitType.Star);
        RightSplitCol.Width = new GridLength(1, GridUnitType.Star);

        MountSplitPanes();
        UpdatePaneFocusUI();
        AddressBar.Text = left.Url == "glance://newtab" ? "" : left.Url;
        UpdateNavButtons();
        RebuildTabUI();

        // Smooth fade-in animation
        var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.25))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        RightPaneContainer.BeginAnimation(UIElement.OpacityProperty, fadeIn);
    }

    public void SeparateTabs()
    {
        _isSplitActive = false;
        SplitterBar.Visibility = Visibility.Collapsed;
        RightPaneContainer.Visibility = Visibility.Collapsed;
        RightWebViewContainer.Children.Clear();
        LeftSplitCol.Width = new GridLength(1, GridUnitType.Star);
        RightSplitCol.Width = new GridLength(0);

        LeftPaneFocusBorder.Opacity = 0;
        RightPaneFocusBorder.Opacity = 0;

        var target = (_focusedPane == PaneSide.Right && _rightTab != null) ? _rightTab : (_leftTab ?? _activeTab ?? _tabs.First());
        _leftTab = null;
        _rightTab = null;

        SwitchToTab(target);
        RebuildTabUI();
    }

    private void MountSplitPanes()
    {
        if (_leftTab == null || _rightTab == null) return;

        // Left Pane
        bool leftIsNewTab = string.Equals(_leftTab.Url, "glance://newtab", StringComparison.OrdinalIgnoreCase);
        if (leftIsNewTab)
        {
            WebViewContainer.Visibility = Visibility.Collapsed;
            NewTabHomeView.Visibility = Visibility.Visible;
            UpdateHomeSearchPlaceholder();
            RebuildShortcutsUI();
        }
        else
        {
            NewTabHomeView.Visibility = Visibility.Collapsed;
            WebViewContainer.Visibility = Visibility.Visible;
            if (!WebViewContainer.Children.Contains(_webViews[_leftTab.Id]))
            {
                WebViewContainer.Children.Clear();
                if (_webViews.TryGetValue(_leftTab.Id, out var lWv))
                {
                    WebViewContainer.Children.Add(lWv);
                }
            }
        }

        // Right Pane
        bool rightIsNewTab = string.Equals(_rightTab.Url, "glance://newtab", StringComparison.OrdinalIgnoreCase);
        if (rightIsNewTab)
        {
            RightWebViewContainer.Visibility = Visibility.Collapsed;
            RightNewTabHomeView.Visibility = Visibility.Visible;
        }
        else
        {
            RightNewTabHomeView.Visibility = Visibility.Collapsed;
            RightWebViewContainer.Visibility = Visibility.Visible;
            if (!RightWebViewContainer.Children.Contains(_webViews[_rightTab.Id]))
            {
                RightWebViewContainer.Children.Clear();
                if (_webViews.TryGetValue(_rightTab.Id, out var rWv))
                {
                    RightWebViewContainer.Children.Add(rWv);
                }
            }
        }
    }

    private void LeftPane_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!_isSplitActive || _leftTab == null) return;
        _focusedPane = PaneSide.Left;
        _activeTab = _leftTab;
        AddressBar.Text = _leftTab.Url == "glance://newtab" ? "" : _leftTab.Url;
        UpdatePaneFocusUI();
        UpdateNavButtons();
        RebuildTabUI();
    }

    private void RightPane_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!_isSplitActive || _rightTab == null) return;
        _focusedPane = PaneSide.Right;
        _activeTab = _rightTab;
        AddressBar.Text = _rightTab.Url == "glance://newtab" ? "" : _rightTab.Url;
        UpdatePaneFocusUI();
        UpdateNavButtons();
        RebuildTabUI();
    }

    private void UpdatePaneFocusUI()
    {
        if (_isSplitActive)
        {
            LeftPaneFocusBorder.Opacity = _focusedPane == PaneSide.Left ? 0.85 : 0.08;
            RightPaneFocusBorder.Opacity = _focusedPane == PaneSide.Right ? 0.85 : 0.08;
        }
        else
        {
            LeftPaneFocusBorder.Opacity = 0;
            RightPaneFocusBorder.Opacity = 0;
        }
    }

    private void SplitterBar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            _isDraggingSplitter = true;
            SplitterBar.CaptureMouse();
        }
    }

    private void SplitterBar_MouseMove(object sender, MouseEventArgs e)
    {
        if (_isDraggingSplitter)
        {
            var pos = e.GetPosition(SplitViewGrid);
            double totalWidth = SplitViewGrid.ActualWidth;
            if (totalWidth > 300)
            {
                double leftW = Math.Max(120, Math.Min(pos.X, totalWidth - 120));
                double leftRatio = leftW / totalWidth;
                double rightRatio = 1.0 - leftRatio;
                LeftSplitCol.Width = new GridLength(leftRatio, GridUnitType.Star);
                RightSplitCol.Width = new GridLength(rightRatio, GridUnitType.Star);
            }
        }
    }

    private void SplitterBar_MouseUp(object sender, MouseButtonEventArgs e)
    {
        _isDraggingSplitter = false;
        SplitterBar.ReleaseMouseCapture();
    }

    // ═══════════════════════════════════════════════════════════
    // Browser Extensions Management & UI Handlers
    // ═══════════════════════════════════════════════════════════

    private async Task InitializeExtensionsAsync(CoreWebView2Profile profile)
    {
        try
        {
            await _extensionService.InitializeAsync(profile);
            PinnedExtensionsBar.ItemsSource = _extensionService.PinnedExtensions;
            _extensionService.ExtensionsChanged += (_, _) => Dispatcher.Invoke(PopulateExtensionsFlyoutList);
            PopulateExtensionsFlyoutList();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[InitializeExtensionsAsync] Error: {ex.Message}");
        }
    }

    private void CoreWebView2_DownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        string uri = e.DownloadOperation.Uri;
        string resultFilePath = e.ResultFilePath;

        if (uri.EndsWith(".crx", StringComparison.OrdinalIgnoreCase) || 
            resultFilePath.EndsWith(".crx", StringComparison.OrdinalIgnoreCase) ||
            uri.Contains("service/update2/crx") ||
            uri.Contains("clients2.google.com/service/update2/crx"))
        {
            e.DownloadOperation.StateChanged += async (s, _) =>
            {
                if (e.DownloadOperation.State == CoreWebView2DownloadState.Completed)
                {
                    await Dispatcher.InvokeAsync(async () =>
                    {
                        string tempFolder = Path.Combine(Path.GetTempPath(), "Glance_Preview_" + Guid.NewGuid().ToString("N"));
                        try
                        {
                            var preview = await CrxExtractor.ExtractAndParseAsync(e.ResultFilePath, tempFolder);
                            if (preview != null)
                            {
                                _pendingCrxFilePath = e.ResultFilePath;
                                _pendingInstallWebStoreUrl = null;

                                TxtInstallExtTitle.Text = "Add Extension to Glance?";
                                TxtInstallExtSubtitle.Text = $"Version {preview.Version}";
                                TxtInstallExtName.Text = preview.Name;
                                TxtInstallExtDesc.Text = !string.IsNullOrEmpty(preview.Description) 
                                    ? preview.Description 
                                    : "It can read and change data on the websites you visit.";
                                InstallExtProgressBar.Visibility = Visibility.Collapsed;
                                BtnInstallExtProceed.IsEnabled = true;

                                ShowModal(ExtensionInstallModal);
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"[DownloadStarting] Preview error: {ex.Message}");
                        }
                    });
                }
            };
        }
    }

    private void PopulateExtensionsFlyoutList()
    {
        ExtensionsListPanel.Children.Clear();
        var extensions = _extensionService.Extensions;

        NoExtensionsText.Visibility = extensions.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        foreach (var ext in extensions)
        {
            var itemBorder = new Border
            {
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#181820")),
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#262634")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 8)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Icon
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Info
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Pin
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Toggle
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Remove

            // Icon
            var iconContainer = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#22222E")),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };

            if (!string.IsNullOrEmpty(ext.IconPath) && File.Exists(ext.IconPath))
            {
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.UriSource = new Uri(ext.IconPath, UriKind.Absolute);
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.EndInit();
                    iconContainer.Child = new Image { Source = bmp, Stretch = Stretch.Uniform, Margin = new Thickness(2) };
                }
                catch
                {
                    iconContainer.Child = new TextBlock { Text = ext.Name.Length > 0 ? ext.Name[0].ToString() : "E", FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                }
            }
            else
            {
                iconContainer.Child = new TextBlock { Text = ext.Name.Length > 0 ? ext.Name[0].ToString() : "E", FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            }
            Grid.SetColumn(iconContainer, 0);
            grid.Children.Add(iconContainer);

            // Info
            var infoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            infoStack.Children.Add(new TextBlock
            {
                Text = ext.Name,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EEEEF4")),
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 130
            });
            infoStack.Children.Add(new TextBlock
            {
                Text = $"v{ext.Version}",
                FontSize = 10.5,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#777786")),
                Margin = new Thickness(0, 1, 0, 0)
            });
            Grid.SetColumn(infoStack, 1);
            grid.Children.Add(infoStack);

            // Pin Button
            var pinBtn = new Button
            {
                Width = 26,
                Height = 26,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                ToolTip = ext.IsPinned ? "Unpin from toolbar" : "Pin to toolbar",
                Margin = new Thickness(4, 0, 2, 0)
            };
            var pinPath = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M16 12V4H17V2H7V4H8V12L6 14V16H11V22H13V16H18V14L16 12Z"),
                Fill = ext.IsPinned ? Brushes.White : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#555566")),
                Width = 11,
                Height = 11,
                Stretch = Stretch.Uniform
            };
            pinBtn.Content = pinPath;
            pinBtn.Click += (s, e) =>
            {
                _extensionService.TogglePinExtension(ext.Id);
                PopulateExtensionsFlyoutList();
            };
            Grid.SetColumn(pinBtn, 2);
            grid.Children.Add(pinBtn);

            // Apple iOS Style Toggle Switch
            var toggleSwitch = CreateAppleToggleSwitch(ext.IsEnabled, async (isEnabled) =>
            {
                await _extensionService.ToggleExtensionAsync(ext.Id, isEnabled);
                PopulateExtensionsFlyoutList();
            });
            Grid.SetColumn(toggleSwitch, 3);
            grid.Children.Add(toggleSwitch);

            // Remove Button
            var removeBtn = new Button
            {
                Content = new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M6 19c0 1.1.9 2 2 2h8c1.1 0 2-.9 2-2V7H6v12zM19 4h-3.5l-1-1h-5l-1 1H5v2h14V4z"),
                    Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#666677")),
                    Width = 11,
                    Height = 11,
                    Stretch = Stretch.Uniform
                },
                Width = 26,
                Height = 26,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                ToolTip = "Remove extension",
                Margin = new Thickness(2, 0, 0, 0)
            };
            removeBtn.Click += (s, e) =>
            {
                ExtensionsPopup.IsOpen = false;
                ShowDeleteExtensionModal(ext);
            };
            Grid.SetColumn(removeBtn, 4);
            grid.Children.Add(removeBtn);

            itemBorder.Child = grid;
            ExtensionsListPanel.Children.Add(itemBorder);
        }
    }

    private FrameworkElement CreateAppleToggleSwitch(bool isChecked, Func<bool, Task> onToggled)
    {
        var track = new Border
        {
            Width = 36,
            Height = 20,
            CornerRadius = new CornerRadius(10),
            Background = isChecked ? new SolidColorBrush(Color.FromRgb(16, 185, 129)) : new SolidColorBrush(Color.FromRgb(38, 38, 50)),
            Cursor = Cursors.Hand,
            Margin = new Thickness(4, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ClipToBounds = true
        };

        var thumbTransform = new TranslateTransform(isChecked ? 18 : 2, 2);
        var thumb = new Border
        {
            Width = 16,
            Height = 16,
            CornerRadius = new CornerRadius(8),
            Background = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            RenderTransform = thumbTransform
        };

        var thumbShadow = new System.Windows.Media.Effects.DropShadowEffect
        {
            BlurRadius = 3,
            ShadowDepth = 1,
            Opacity = 0.35,
            Color = Colors.Black
        };
        thumb.Effect = thumbShadow;

        track.Child = thumb;

        bool currentChecked = isChecked;
        bool isBusy = false;

        track.MouseLeftButtonDown += async (s, e) =>
        {
            e.Handled = true;
            if (isBusy) return;
            isBusy = true;

            currentChecked = !currentChecked;

            var anim = new DoubleAnimation
            {
                To = currentChecked ? 18 : 2,
                Duration = TimeSpan.FromMilliseconds(160),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            thumbTransform.BeginAnimation(TranslateTransform.XProperty, anim);

            track.Background = new SolidColorBrush(currentChecked ? Color.FromRgb(16, 185, 129) : Color.FromRgb(38, 38, 50));

            try
            {
                await onToggled(currentChecked);
            }
            finally
            {
                isBusy = false;
            }
        };

        return track;
    }

    private string? _pendingDeleteExtensionId;

    private void ShowDeleteExtensionModal(ExtensionModel ext)
    {
        _pendingDeleteExtensionId = ext.Id;
        TxtDeleteExtName.Text = ext.Name;
        TxtDeleteExtSubtitle.Text = $"v{ext.Version} • ID: {ext.Id[..Math.Min(12, ext.Id.Length)]}…";
        ShowModal(DeleteExtensionModal);
    }

    private void DeleteExtCancel_Click(object sender, RoutedEventArgs e)
    {
        _pendingDeleteExtensionId = null;
        HideModal(DeleteExtensionModal);
    }

    private async void DeleteExtProceed_Click(object sender, RoutedEventArgs e)
    {
        string? id = _pendingDeleteExtensionId;
        _pendingDeleteExtensionId = null;
        HideModal(DeleteExtensionModal);

        if (!string.IsNullOrEmpty(id))
        {
            await _extensionService.RemoveExtensionAsync(id);
            PopulateExtensionsFlyoutList();
            ShowToast("Extension removed.");
        }
    }

    private ExtensionModel? _currentActivePopupExt;

    private async void PinnedExtensionBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ExtensionModel ext)
        {
            if (ExtensionActionCard.Visibility == Visibility.Visible && _currentActivePopupExt?.Id == ext.Id)
            {
                CloseExtActionPopup();
                return;
            }

            _currentActivePopupExt = ext;
            ExtPopupHeaderTitle.Text = ext.Name;

            if (!string.IsNullOrEmpty(ext.IconPath) && File.Exists(ext.IconPath))
            {
                try
                {
                    ExtPopupHeaderIcon.Source = new BitmapImage(new Uri(ext.IconPath));
                    ExtPopupHeaderIcon.Visibility = Visibility.Visible;
                }
                catch
                {
                    ExtPopupHeaderIcon.Visibility = Visibility.Collapsed;
                }
            }
            else
            {
                ExtPopupHeaderIcon.Visibility = Visibility.Collapsed;
            }

            if (!string.IsNullOrEmpty(ext.PopupPath))
            {
                await EnsureExtensionPopupWebViewAsync();

                string popupUrl = $"chrome-extension://{ext.Id}/{ext.PopupPath.TrimStart('/')}";
                ExtensionPopupWebView.CoreWebView2?.Navigate(popupUrl);
                OpenExtActionPopup();
            }
            else if (!string.IsNullOrEmpty(ext.OptionsPath))
            {
                AddNewTab($"chrome-extension://{ext.Id}/{ext.OptionsPath.TrimStart('/')}");
            }
            else
            {
                ShowToast($"Extension '{ext.Name}' is active.");
            }
        }
    }

    private void OpenExtActionPopup()
    {
        ExtensionActionCard.Visibility = Visibility.Visible;
        var fadeAnim = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200));
        var slideAnim = new DoubleAnimation(-10, 0, TimeSpan.FromMilliseconds(200))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        ExtensionActionCard.BeginAnimation(OpacityProperty, fadeAnim);
        ExtCardTranslate.BeginAnimation(TranslateTransform.YProperty, slideAnim);
    }

    private void CloseExtActionPopup_Click(object sender, RoutedEventArgs e)
    {
        CloseExtActionPopup();
    }

    private void CloseExtActionPopup()
    {
        _currentActivePopupExt = null;
        var fadeAnim = new DoubleAnimation(ExtensionActionCard.Opacity, 0, TimeSpan.FromMilliseconds(150));
        var slideAnim = new DoubleAnimation(ExtCardTranslate.Y, -10, TimeSpan.FromMilliseconds(150))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
        };
        fadeAnim.Completed += (_, _) =>
        {
            if (_currentActivePopupExt == null)
            {
                ExtensionActionCard.Visibility = Visibility.Collapsed;
            }
        };
        ExtensionActionCard.BeginAnimation(OpacityProperty, fadeAnim);
        ExtCardTranslate.BeginAnimation(TranslateTransform.YProperty, slideAnim);
    }

    private async Task EnsureExtensionPopupWebViewAsync()
    {
        if (ExtensionPopupWebView.CoreWebView2 == null)
        {
            var env = await GetSharedEnvironmentAsync();
            await ExtensionPopupWebView.EnsureCoreWebView2Async(env);
            if (ExtensionPopupWebView.CoreWebView2 != null)
            {
                ExtensionPopupWebView.CoreWebView2.Settings.IsStatusBarEnabled = false;
            }
        }
    }

    private async void InstallExtensionFileBtn_Click(object sender, RoutedEventArgs e)
    {
        ExtensionsPopup.IsOpen = false;

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Select Chrome Extension (.crx, .zip, or manifest.json)",
            Filter = "Chrome Extensions (*.crx;*.zip;manifest.json)|*.crx;*.zip;manifest.json|All files (*.*)|*.*"
        };

        if (dialog.ShowDialog() == true)
        {
            string path = dialog.FileName;
            if (path.EndsWith("manifest.json", StringComparison.OrdinalIgnoreCase))
            {
                string folder = Path.GetDirectoryName(path)!;
                await _extensionService.InstallFromFolderAsync(folder);
            }
            else
            {
                await _extensionService.InstallFromCrxAsync(path);
            }
        }
    }

    private void OpenWebStoreBtn_Click(object sender, RoutedEventArgs e)
    {
        ExtensionsPopup.IsOpen = false;
        AddNewTab("https://chromewebstore.google.com");
    }

    private string? _pendingInstallWebStoreUrl;
    private string? _pendingCrxFilePath;

    private void InstallWebStoreBarBtn_Click(object sender, RoutedEventArgs e)
    {
        string currentUrl = _activeTab?.Url ?? "";
        string? extId = ExtensionService.ExtractWebStoreExtensionId(currentUrl);
        if (string.IsNullOrEmpty(extId)) return;

        _pendingInstallWebStoreUrl = currentUrl;
        _pendingCrxFilePath = null;

        string pageTitle = _activeTab?.Title ?? "Chrome Extension";
        string[] suffixes = [" - Chrome Web Store", " - Интернет-магазин Chrome", " - Chrome Интернет-магазини"];
        foreach (var suf in suffixes)
        {
            if (pageTitle.Contains(suf, StringComparison.OrdinalIgnoreCase))
            {
                pageTitle = pageTitle.Replace(suf, "", StringComparison.OrdinalIgnoreCase).Trim();
            }
        }

        if (string.IsNullOrWhiteSpace(pageTitle) || pageTitle == "New Tab" || pageTitle.StartsWith("http"))
        {
            pageTitle = "Chrome Extension";
        }

        TxtInstallExtTitle.Text = "Add Extension to Glance?";
        TxtInstallExtSubtitle.Text = "from Chrome Web Store";
        TxtInstallExtName.Text = pageTitle;
        TxtInstallExtDesc.Text = "It can read and change your data on the websites you visit.";
        InstallExtProgressBar.Visibility = Visibility.Collapsed;
        BtnInstallExtProceed.IsEnabled = true;

        ShowModal(ExtensionInstallModal);
    }

    private async void InstallExtProceed_Click(object sender, RoutedEventArgs e)
    {
        InstallExtProgressBar.Visibility = Visibility.Visible;
        BtnInstallExtProceed.IsEnabled = false;

        try
        {
            ExtensionModel? installedModel = null;

            if (!string.IsNullOrEmpty(_pendingInstallWebStoreUrl))
            {
                installedModel = await _extensionService.InstallFromWebStoreUrlAsync(_pendingInstallWebStoreUrl);
            }
            else if (!string.IsNullOrEmpty(_pendingCrxFilePath))
            {
                installedModel = await _extensionService.InstallFromCrxAsync(_pendingCrxFilePath);
            }

            HideModal(ExtensionInstallModal);

            if (installedModel != null)
            {
                ShowToast($"Added '{installedModel.Name}' to Glance!");
            }
            else
            {
                ShowToast("Failed to install extension.");
            }
        }
        catch (Exception ex)
        {
            HideModal(ExtensionInstallModal);
            ShowToast($"Installation failed: {ex.Message}");
        }
        finally
        {
            _pendingInstallWebStoreUrl = null;
            _pendingCrxFilePath = null;
            InstallExtProgressBar.Visibility = Visibility.Collapsed;
            BtnInstallExtProceed.IsEnabled = true;
        }
    }

    private void InstallExtCancel_Click(object sender, RoutedEventArgs e)
    {
        _pendingInstallWebStoreUrl = null;
        _pendingCrxFilePath = null;
        HideModal(ExtensionInstallModal);
    }
}