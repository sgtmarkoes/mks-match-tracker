using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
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

    private static readonly IntPtr HwndTopmost = new(-1);
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;

    private readonly SettingsService _settings;
    private bool _dragging;
    private Point _dragOffset;
    private Rect _gameBounds = Rect.Empty;

    // The position the user chose. It is kept even while the game window is temporarily smaller
    // (Rocket League starts as a small window before switching to borderless fullscreen), so the
    // overlay returns to it as soon as the game window grows.
    private double _desiredLeft;
    private double _desiredTop;

    public OverlayWindow(SettingsService settings)
    {
        _settings = settings;
        InitializeComponent();
        ApplyInitialBounds();
        SizeChanged += (_, _) => ApplyLayout();
        ApplyLayout();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // Keep the overlay out of Alt+Tab and stop clicks on it from taking focus away from the game.
        IntPtr handle = new WindowInteropHelper(this).Handle;
        int exStyle = GetWindowLong(handle, GwlExStyle);
        SetWindowLong(handle, GwlExStyle, exStyle | WsExToolWindow | WsExNoActivate);
        ApplyLock();
    }

    public void ApplyLock()
    {
        const int wsExTransparent = 0x20;
        bool locked = _settings.Current.OverlayLocked;
        ResizeGrip.Visibility = locked ? Visibility.Hidden : Visibility.Visible;
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;
        int style = GetWindowLong(handle, GwlExStyle);
        SetWindowLong(handle, GwlExStyle, locked ? style | wsExTransparent : style & ~wsExTransparent);
    }

    private DashboardStats _stats = DashboardStats.Empty;
    public event Action? BoundsSaved;

    public void UpdateStats(DashboardStats stats, bool highlight = false)
    {
        _stats = stats;
        ApplyLayout();
        if (highlight && IsVisible && _settings.Current.Animations && SystemParameters.ClientAreaAnimation)
            Strip.Highlight();
    }

    public void SetOpacity(double opacity)
    {
        double clamped = Math.Clamp(opacity, AppSettings.MinOverlayOpacity, AppSettings.MaxOverlayOpacity);
        Opacity = clamped;

    }

    public void SetSize(double width, double height)
    {
        Width = Math.Clamp(width, AppSettings.MinOverlayWidth, AppSettings.MaxOverlayWidth);
        Height = Math.Clamp(height, AppSettings.MinOverlayHeight, AppSettings.MaxOverlayHeight);
        ApplyDisplayPosition();
        SaveBounds();
    }

    /// <summary>
    /// Shows the overlay inside the given Rocket League window bounds (in DIPs) and keeps it there.
    /// The user's chosen position is preserved, so a temporary small game window (Rocket League's
    /// startup window) does not move the overlay permanently.
    /// </summary>
    public void ShowWithin(Rect gameBounds)
    {
        _gameBounds = gameBounds;
        if (!_dragging)
        {
            ApplyDisplayPosition();
        }

        if (!IsVisible)
        {
            Show();
        }

        EnsureTopmost();
    }

    /// <summary>
    /// Re-asserts the topmost z-order. In flip-model fullscreen (Windows fullscreen optimizations) the
    /// game window is placed in a high z-band, so the overlay has to be pushed back to the top.
    /// </summary>
    public void EnsureTopmost()
    {
        IntPtr handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero)
        {
            SetWindowPos(handle, HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
        }
    }

    public void ResetPosition()
    {
        Rect area = _gameBounds.IsEmpty ? SystemParameters.WorkArea : _gameBounds;
        _desiredLeft = area.Right - Width - 24;
        _desiredTop = area.Top + 24;
        ApplyDisplayPosition();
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
            _desiredLeft = left;
            _desiredTop = top;
        }
        else
        {
            Rect workArea = SystemParameters.WorkArea;
            _desiredLeft = workArea.Right - Width - 24;
            _desiredTop = workArea.Top + 24;
        }

        ApplyDisplayPosition();
    }

    /// <summary>
    /// Places the window at the user's chosen position, clamped into the current game window (or the
    /// work area when the game window is not known). The chosen position itself is not changed.
    /// </summary>
    private void ApplyDisplayPosition()
    {
        Rect bounds = _gameBounds.IsEmpty ? SystemParameters.WorkArea : _gameBounds;
        if (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0)
        {
            Left = _desiredLeft;
            Top = _desiredTop;
            return;
        }

        double maxLeft = Math.Max(bounds.Left, bounds.Right - Width);
        double maxTop = Math.Max(bounds.Top, bounds.Bottom - Height);
        Left = Math.Clamp(_desiredLeft, bounds.Left, maxLeft);
        Top = Math.Clamp(_desiredTop, bounds.Top, maxTop);
    }

    private void ClampTo(Rect bounds)
    {
        if (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        double maxLeft = Math.Max(bounds.Left, bounds.Right - Width);
        double maxTop = Math.Max(bounds.Top, bounds.Bottom - Height);
        Left = Math.Clamp(Left, bounds.Left, maxLeft);
        Top = Math.Clamp(Top, bounds.Top, maxTop);
    }

    private void SaveBounds()
    {
        double left = _desiredLeft;
        double top = _desiredTop;
        double width = Width;
        double height = Height;
        _settings.Update(settings =>
        {
            settings.OverlayLeft = left;
            settings.OverlayTop = top;
            settings.OverlayWidth = width;
            settings.OverlayHeight = height;
        });
        BoundsSaved?.Invoke();
    }

    public void ApplyLayout() => Strip.RenderStats(_stats, _settings.Current, Width, Height);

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
        ClampTo(_gameBounds);
    }

    private void Root_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        ReleaseMouseCapture();
        ClampTo(_gameBounds);
        CommitDragPosition();
    }

    private void Root_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        ClampTo(_gameBounds);
        CommitDragPosition();
    }

    private void CommitDragPosition()
    {
        _desiredLeft = Left;
        _desiredTop = Top;
        SaveBounds();
    }

    private void ResizeGrip_DragDelta(object sender, DragDeltaEventArgs e)
    {
        double maxWidth = AppSettings.MaxOverlayWidth;
        double maxHeight = AppSettings.MaxOverlayHeight;
        if (!_gameBounds.IsEmpty)
        {
            maxWidth = Math.Min(maxWidth, Math.Max(AppSettings.MinOverlayWidth, _gameBounds.Width));
            maxHeight = Math.Min(maxHeight, Math.Max(AppSettings.MinOverlayHeight, _gameBounds.Height));
        }

        Width = Math.Clamp(Width + e.HorizontalChange, AppSettings.MinOverlayWidth, maxWidth);
        Height = Math.Clamp(Height + e.VerticalChange, AppSettings.MinOverlayHeight, maxHeight);
        ClampTo(_gameBounds);
    }

    private void ResizeGrip_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        ApplyDisplayPosition();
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

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
}
