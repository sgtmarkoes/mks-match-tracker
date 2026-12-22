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
    public TextSizeOption TextSize { get; set; } = TextSizeOption.Normal;
    public WindowSizeOption WindowSize { get; set; } = WindowSizeOption.Default;
    public bool StartWithWindows { get; set; }
    public bool MinimizeToTray { get; set; }
    public string LocalPlayerPrimaryId { get; set; } = string.Empty;

    public AppSettings Clone() => new()
    {
        TextSize = TextSize,
        WindowSize = WindowSize,
        StartWithWindows = StartWithWindows,
        MinimizeToTray = MinimizeToTray,
        LocalPlayerPrimaryId = LocalPlayerPrimaryId
    };
}
