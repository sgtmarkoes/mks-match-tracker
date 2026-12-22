using System.IO;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace MksMatchTracker;

public sealed class TrayIconService : IDisposable
{
    private readonly WinForms.NotifyIcon _notifyIcon;
    private readonly WinForms.ContextMenuStrip _menu;
    private readonly Drawing.Icon _icon;
    private bool _disposed;

    public event Action? OpenRequested;
    public event Action? ExitRequested;

    public TrayIconService()
    {
        _icon = LoadIcon();
        _menu = new WinForms.ContextMenuStrip
        {
            BackColor = Drawing.Color.FromArgb(26, 29, 34),
            ForeColor = Drawing.Color.FromArgb(242, 244, 247),
            Renderer = new WinForms.ToolStripProfessionalRenderer(new DarkMenuColorTable()) { RoundedEdges = false },
            ShowImageMargin = false
        };

        var openItem = new WinForms.ToolStripMenuItem("Open MKS Match Tracker")
        {
            ForeColor = Drawing.Color.FromArgb(242, 244, 247),
            Font = new Drawing.Font(_menu.Font, Drawing.FontStyle.Bold)
        };
        openItem.Click += (_, _) => OpenRequested?.Invoke();

        var exitItem = new WinForms.ToolStripMenuItem("Exit")
        {
            ForeColor = Drawing.Color.FromArgb(242, 244, 247)
        };
        exitItem.Click += (_, _) => ExitRequested?.Invoke();

        _menu.Items.Add(openItem);
        _menu.Items.Add(new WinForms.ToolStripSeparator());
        _menu.Items.Add(exitItem);

        _notifyIcon = new WinForms.NotifyIcon
        {
            Icon = _icon,
            Text = "MKS Match Tracker",
            ContextMenuStrip = _menu,
            Visible = false
        };
        _notifyIcon.DoubleClick += (_, _) => OpenRequested?.Invoke();
    }

    public void Show()
    {
        if (!_disposed)
        {
            _notifyIcon.Visible = true;
        }
    }

    public void Hide()
    {
        if (!_disposed)
        {
            _notifyIcon.Visible = false;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _icon.Dispose();
    }

    private static Drawing.Icon LoadIcon()
    {
        try
        {
            var resource = System.Windows.Application.GetResourceStream(
                new Uri("pack://application:,,,/Assets/app.ico", UriKind.Absolute));
            if (resource is not null)
            {
                using Stream stream = resource.Stream;
                return new Drawing.Icon(stream);
            }
        }
        catch
        {
            // Fall back to the system icon if the embedded icon cannot be loaded.
        }

        return (Drawing.Icon)Drawing.SystemIcons.Application.Clone();
    }

    private sealed class DarkMenuColorTable : WinForms.ProfessionalColorTable
    {
        private static readonly Drawing.Color Background = Drawing.Color.FromArgb(26, 29, 34);
        private static readonly Drawing.Color Hover = Drawing.Color.FromArgb(46, 53, 64);
        private static readonly Drawing.Color Border = Drawing.Color.FromArgb(48, 54, 63);

        public override Drawing.Color ToolStripDropDownBackground => Background;
        public override Drawing.Color ImageMarginGradientBegin => Background;
        public override Drawing.Color ImageMarginGradientMiddle => Background;
        public override Drawing.Color ImageMarginGradientEnd => Background;
        public override Drawing.Color MenuBorder => Border;
        public override Drawing.Color MenuItemBorder => Hover;
        public override Drawing.Color MenuItemSelected => Hover;
        public override Drawing.Color SeparatorDark => Border;
        public override Drawing.Color SeparatorLight => Border;
    }
}
