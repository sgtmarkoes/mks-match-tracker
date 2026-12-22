namespace MksMatchTracker.Core.Models;

public enum TextSizeOption
{
    Small,
    Normal,
    Large
}

public enum WindowSizeOption
{
    Compact,
    Default,
    Large
}

public sealed class AppSettings
{
    public const double DefaultOverlayWidth = 300;
    public const double DefaultOverlayHeight = 76;
    public const double MinOverlayWidth = 200;
    public const double MaxOverlayWidth = 800;
    public const double MinOverlayHeight = 56;
    public const double MaxOverlayHeight = 400;
    public const double DefaultOverlayOpacity = 0.9;
    public const double MinOverlayOpacity = 0.3;
    public const double MaxOverlayOpacity = 1.0;

    public const double OverlaySmallWidth = 220;
    public const double OverlaySmallHeight = 56;
    public const double OverlayMediumWidth = 300;
    public const double OverlayMediumHeight = 76;
    public const double OverlayLargeWidth = 460;
    public const double OverlayLargeHeight = 120;

    public TextSizeOption TextSize { get; set; } = TextSizeOption.Normal;
    public WindowSizeOption WindowSize { get; set; } = WindowSizeOption.Default;
    public bool StartWithWindows { get; set; }
    public bool MinimizeToTray { get; set; }
    public string LocalPlayerPrimaryId { get; set; } = string.Empty;

    public bool OverlayEnabled { get; set; }
    public double? OverlayLeft { get; set; }
    public double? OverlayTop { get; set; }
    public double OverlayWidth { get; set; } = DefaultOverlayWidth;
    public double OverlayHeight { get; set; } = DefaultOverlayHeight;
    public double OverlayOpacity { get; set; } = DefaultOverlayOpacity;

    public AppSettings Clone() => new()
    {
        TextSize = TextSize,
        WindowSize = WindowSize,
        StartWithWindows = StartWithWindows,
        MinimizeToTray = MinimizeToTray,
        LocalPlayerPrimaryId = LocalPlayerPrimaryId,
        OverlayEnabled = OverlayEnabled,
        OverlayLeft = OverlayLeft,
        OverlayTop = OverlayTop,
        OverlayWidth = OverlayWidth,
        OverlayHeight = OverlayHeight,
        OverlayOpacity = OverlayOpacity
    };
}
