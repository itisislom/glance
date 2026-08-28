using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace Glance.Models;

/// <summary>
/// Represents a single browser tab with title, URL, favicon, and active state.
/// </summary>
public class BrowserTab : INotifyPropertyChanged
{
    private string _title = "New Tab";
    private string _url = "https://www.google.com";
    private ImageSource? _favicon;
    private bool _isActive;
    private bool _isLoading;

    public string Title
    {
        get => _title;
        set { _title = value; OnPropertyChanged(); }
    }

    public string Url
    {
        get => _url;
        set { _url = value; OnPropertyChanged(); }
    }

    public ImageSource? Favicon
    {
        get => _favicon;
        set { _favicon = value; OnPropertyChanged(); }
    }

    public bool IsActive
    {
        get => _isActive;
        set { _isActive = value; OnPropertyChanged(); }
    }

    public bool IsLoading
    {
        get => _isLoading;
        set { _isLoading = value; OnPropertyChanged(); }
    }

    /// <summary>
    /// Unique identifier for this tab.
    /// </summary>
    public Guid Id { get; } = Guid.NewGuid();

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? name = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
