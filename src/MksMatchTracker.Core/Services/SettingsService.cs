using System.Text.Json;
using System.Text.Json.Serialization;
using MksMatchTracker.Core.Models;

namespace MksMatchTracker.Core.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly object _gate = new();
    private readonly string _path;
    private AppSettings _current;

    public SettingsService(string path)
    {
        _path = path;
        _current = LoadFromDisk();
    }

    public AppSettings Current
    {
        get
        {
            lock (_gate)
            {
                return _current.Clone();
            }
        }
    }

    public bool Update(Action<AppSettings> change)
    {
        lock (_gate)
        {
            change(_current);
            return SaveLocked();
        }
    }

    public bool Save()
    {
        lock (_gate)
        {
            return SaveLocked();
        }
    }

    private AppSettings LoadFromDisk()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return new AppSettings();
            }

            string json = File.ReadAllText(_path);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, SerializerOptions);
            if (loaded is null)
            {
                return new AppSettings();
            }

            loaded.LocalPlayerPrimaryId ??= string.Empty;
            if (!Enum.IsDefined(loaded.Theme)) loaded.Theme = AppTheme.Midnight;
            loaded.Metrics &= OverlayMetrics.All;
            if (loaded.Metrics == 0) loaded.Metrics = OverlayMetrics.All;
            if (!Enum.IsDefined(loaded.OverlayLayout)) loaded.OverlayLayout = OverlayLayout.Auto;
            if (!Enum.IsDefined(loaded.TextSize))
            {
                loaded.TextSize = TextSizeOption.Normal;
            }

            if (!Enum.IsDefined(loaded.WindowSize))
            {
                loaded.WindowSize = WindowSizeOption.Default;
            }

            if (!double.IsFinite(loaded.OverlayWidth))
            {
                loaded.OverlayWidth = AppSettings.DefaultOverlayWidth;
            }

            if (!double.IsFinite(loaded.OverlayHeight))
            {
                loaded.OverlayHeight = AppSettings.DefaultOverlayHeight;
            }

            if (!double.IsFinite(loaded.OverlayOpacity))
            {
                loaded.OverlayOpacity = AppSettings.DefaultOverlayOpacity;
            }

            loaded.OverlayWidth = Math.Clamp(loaded.OverlayWidth, AppSettings.MinOverlayWidth, AppSettings.MaxOverlayWidth);
            loaded.OverlayHeight = Math.Clamp(loaded.OverlayHeight, AppSettings.MinOverlayHeight, AppSettings.MaxOverlayHeight);
            loaded.OverlayOpacity = Math.Clamp(loaded.OverlayOpacity, AppSettings.MinOverlayOpacity, AppSettings.MaxOverlayOpacity);

            if (loaded.OverlayLeft is { } left && !double.IsFinite(left))
            {
                loaded.OverlayLeft = null;
            }

            if (loaded.OverlayTop is { } top && !double.IsFinite(top))
            {
                loaded.OverlayTop = null;
            }

            return loaded;
        }
        catch
        {
            return new AppSettings();
        }
    }

    private bool SaveLocked()
    {
        try
        {
            string? directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string json = JsonSerializer.Serialize(_current, SerializerOptions);
            string tempPath = _path + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _path, true);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
