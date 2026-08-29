using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Glance.Models;

/// <summary>
/// Represents an installed Chromium browser extension in Glance Browser.
/// </summary>
public class ExtensionModel : INotifyPropertyChanged
{
    private string _id = string.Empty;
    private string _name = string.Empty;
    private string _version = string.Empty;
    private string _description = string.Empty;
    private string _iconPath = string.Empty;
    private string _popupPath = string.Empty;
    private string _optionsPath = string.Empty;
    private string _installDirectory = string.Empty;
    private bool _isEnabled = true;
    private bool _isPinned = false;

    public string Id
    {
        get => _id;
        set => SetField(ref _id, value);
    }

    public string Name
    {
        get => _name;
        set => SetField(ref _name, value);
    }

    public string Version
    {
        get => _version;
        set => SetField(ref _version, value);
    }

    public string Description
    {
        get => _description;
        set => SetField(ref _description, value);
    }

    public string IconPath
    {
        get => _iconPath;
        set => SetField(ref _iconPath, value);
    }

    public string PopupPath
    {
        get => _popupPath;
        set => SetField(ref _popupPath, value);
    }

    public string OptionsPath
    {
        get => _optionsPath;
        set => SetField(ref _optionsPath, value);
    }

    public string InstallDirectory
    {
        get => _installDirectory;
        set => SetField(ref _installDirectory, value);
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        set => SetField(ref _isEnabled, value);
    }

    public bool IsPinned
    {
        get => _isPinned;
        set => SetField(ref _isPinned, value);
    }

    public bool HasPopup => !string.IsNullOrWhiteSpace(PopupPath);

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    protected bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }
}
