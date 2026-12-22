using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using MksMatchTracker.Core.Models;
using MksMatchTracker.Core.Services;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;

namespace MksMatchTracker;

/// <summary>
/// Small always-on-top statistics window. It is a plain WPF window that floats above other windows;
/// it never touches the Rocket League process.
/// </summary>
public partial class OverlayWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;

    private readonly SettingsService _settings;
    private bool _dragging;
    private Point _dragOffset;

    public OverlayWindow(SettingsService settings)
    {
        _settings = settings;
        InitializeComponent();
        ApplyInitialBounds();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // Keep the overlay out of Alt+Tab and stop clicks on it from taking focus away from the game.
        IntPtr handle = new WindowInteropHelper(this).Handle;
        int exStyle = GetWindowLong(handle, GwlExStyle);
        SetWindowLong(handle, GwlExStyle, exStyle | WsExToolWindow | WsExNoActivate);
    }

    public void UpdateStats(DashboardStats stats)
    {
        WinsValue.Text = stats.Wins.ToString(CultureInfo.InvariantCulture);
        LossesValue.Text = stats.Losses.ToString(CultureInfo.InvariantCulture);
        WinRateValue.Text = stats.WinRate.ToString("0.0", CultureInfo.InvariantCulture) + "%";

        if (stats.CurrentStreakOutcome is MatchOutcome outcome && stats.CurrentStreakLength > 0)
        {
            bool win = outcome == MatchOutcome.Win;
            StreakValue.Text = (win ? "W " : "L ") + stats.CurrentStreakLength.ToString(CultureInfo.InvariantCulture);
            StreakValue.Foreground = GetBrush(win ? "WinBrush" : "LossBrush");
        }
        else
        {
            StreakValue.Text = "—";
            StreakValue.Foreground = GetBrush("TextMutedBrush");
        }
    }

    public void SetOpacity(double opacity)
    {
        double clamped = Math.Clamp(opacity, AppSettings.MinOverlayOpacity, AppSettings.MaxOverlayOpacity);
        Opacity = clamped;
        _settings.Update(settings => settings.OverlayOpacity = clamped);
    }

    public void ResetPosition()
    {
        MoveToDefaultPosition();
        SaveBounds();
    }

    private void ApplyInitialBounds()
    {
        AppSettings settings = _settings.Current;
        Width = Math.Clamp(settings.OverlayWidth, AppSettings.MinOverlayWidth, AppSettings.MaxOverlayWidth);
        Height = Math.Clamp(settings.OverlayHeight, AppSettings.MinOverlayHeight, AppSettings.MaxOverlayHeight);
        Opacity = Math.Clamp(settings.OverlayOpacity, AppSettings.MinOverlayOpacity, AppSettings.MaxOverlayOpacity);

        if (settings.OverlayLeft is double left && settings.OverlayTop is double top)
        {
            Left = left;
            Top = top;
            ClampToScreen();
        }
        else
        {
            MoveToDefaultPosition();
        }
    }

    private void MoveToDefaultPosition()
    {
        Rect workArea = SystemParameters.WorkArea;
        Left = workArea.Right - Width - 24;
        Top = workArea.Top + 24;
    }

    private void ClampToScreen()
    {
        double virtualLeft = SystemParameters.VirtualScreenLeft;
        double virtualTop = SystemParameters.VirtualScreenTop;
        double virtualRight = virtualLeft + SystemParameters.VirtualScreenWidth;
        double virtualBottom = virtualTop + SystemParameters.VirtualScreenHeight;

        Left = Math.Clamp(Left, virtualLeft, Math.Max(virtualLeft, virtualRight - Width));
        Top = Math.Clamp(Top, virtualTop, Math.Max(virtualTop, virtualBottom - Height));
    }

    private void SaveBounds()
    {
        double left = Left;
        double top = Top;
        double width = Width;
        double height = Height;
        _settings.Update(settings =>
        {
            settings.OverlayLeft = left;
            settings.OverlayTop = top;
            settings.OverlayWidth = width;
            settings.OverlayHeight = height;
        });
    }

    private void Root_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (ResizeGrip.IsMouseOver || e.ButtonState != MouseButtonState.Pressed)
        {
            return;
        }

        Point screen = GetScreenDip(e.GetPosition(this));
        _dragOffset = new Point(screen.X - Left, screen.Y - Top);
        _dragging = true;
        CaptureMouse();
        e.Handled = true;
    }

    private void Root_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        Point screen = GetScreenDip(e.GetPosition(this));
        Left = screen.X - _dragOffset.X;
        Top = screen.Y - _dragOffset.Y;
    }

    private void Root_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        ReleaseMouseCapture();
        ClampToScreen();
        SaveBounds();
    }

    private void Root_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        ClampToScreen();
        SaveBounds();
    }

    private void ResizeGrip_DragDelta(object sender, DragDeltaEventArgs e)
    {
        Width = Math.Clamp(Width + e.HorizontalChange, AppSettings.MinOverlayWidth, AppSettings.MaxOverlayWidth);
        Height = Math.Clamp(Height + e.VerticalChange, AppSettings.MinOverlayHeight, AppSettings.MaxOverlayHeight);
    }

    private void ResizeGrip_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        ClampToScreen();
        SaveBounds();
    }

    private Point GetScreenDip(Point localPoint)
    {
        Point screen = PointToScreen(localPoint);
        PresentationSource? source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget is not null)
        {
            screen = source.CompositionTarget.TransformFromDevice.Transform(screen);
        }

        return screen;
    }

    private Brush GetBrush(string key)
    {
        return TryFindResource(key) as Brush ?? Brushes.Transparent;
    }

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
}
