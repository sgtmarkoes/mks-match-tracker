using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MksMatchTracker.Core.Models;
using Brush = System.Windows.Media.Brush;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace MksMatchTracker;

// One renderer for the settings preview and the in-game overlay.
public sealed class OverlayStrip : Border
{
    private readonly Grid _grid = new();
    private bool? _wasCompact;
    public OverlayStrip()
    {
        Child = _grid;
        CornerRadius = new CornerRadius(5);
        SetResourceReference(BackgroundProperty, "WindowBackgroundBrush");
        SetResourceReference(BorderBrushProperty, "WinBrush");
    }

    public void RenderStats(DashboardStats stats, AppSettings options, double width, double height)
    {
        bool minimal = options.OverlayLayout == OverlayLayout.Minimal;
        var cells = new List<(string Value, string Color, double Weight)>();
        void Add(OverlayMetrics metric, string value, string brush, double weight)
        {
            if ((options.Metrics & metric) != 0) cells.Add((value, brush, weight));
        }
        Add(OverlayMetrics.Wins, stats.Wins + "W", "WinBrush", 1);
        Add(OverlayMetrics.Losses, stats.Losses + "L", "LossBrush", 1);
        Add(OverlayMetrics.WinRate, stats.TotalMatches == 0 ? "—" :
            stats.WinRate.ToString("0.#", CultureInfo.InvariantCulture) + "%", "TextPrimaryBrush", 1.4);
        bool win = stats.CurrentStreakOutcome == MatchOutcome.Win;
        string run = stats.CurrentStreakLength == 0 ? "—" : (win ? "↑" : "↓") + stats.CurrentStreakLength;
        Add(OverlayMetrics.Streak, (minimal ? "" : "Streak ") + run,
            stats.CurrentStreakLength == 0 ? "TextMutedBrush" : win ? "WinBrush" : "LossBrush", minimal ? 1 : 2);
        bool compact = cells.Count > 1 && (options.OverlayLayout == OverlayLayout.Compact ||
            options.OverlayLayout == OverlayLayout.Auto && width / height < 0.75 * cells.Count);
        BorderThickness = new Thickness(minimal ? 0 : 3, 0, 0, 0);
        Padding = minimal ? new Thickness(3, 1, 7, 1) : new Thickness(6, 3, 10, 3);
        _grid.Children.Clear();
        _grid.RowDefinitions.Clear();
        _grid.ColumnDefinitions.Clear();
        int columns = compact ? (cells.Count + 1) / 2 : cells.Count;
        for (int i = 0; i < columns; i++)
            _grid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(compact ? 1 : cells[i].Weight, GridUnitType.Star)
            });
        if (compact)
        {
            _grid.RowDefinitions.Add(new RowDefinition());
            _grid.RowDefinitions.Add(new RowDefinition());
        }
        double font = Math.Clamp(Math.Min(width / (columns * (compact ? 6.5 : 4.8)),
            height / (compact ? 3.4 : 1.9)), 10, 48);
        for (int i = 0; i < cells.Count; i++)
        {
            var cell = cells[i];
            int row = i / columns, column = i % columns;
            var text = new TextBlock { Text = cell.Value, FontSize = font, FontWeight = FontWeights.SemiBold };
            text.SetResourceReference(TextBlock.ForegroundProperty, cell.Color);
            var border = new Border
            {
                Padding = new Thickness(3, 1, 3, 1),
                BorderThickness = minimal ? new Thickness(0) : new Thickness(column == 0 ? 0 : 1, row, 0, 0),
                Child = new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = text }
            };
            border.SetResourceReference(BorderBrushProperty, "BorderBrush");
            Grid.SetRow(border, row);
            Grid.SetColumn(border, column);
            if (compact && cells.Count == 3 && i == 2) Grid.SetColumnSpan(border, 2);
            _grid.Children.Add(border);
        }
        if (_wasCompact.HasValue && _wasCompact != compact && options.Animations && SystemParameters.ClientAreaAnimation)
            Highlight();
        _wasCompact = compact;
    }

    public void Highlight() => _grid.BeginAnimation(OpacityProperty,
        new DoubleAnimation(0.65, 1, TimeSpan.FromMilliseconds(220)) { FillBehavior = FillBehavior.Stop });
}
