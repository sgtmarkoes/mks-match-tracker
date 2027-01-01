using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MksMatchTracker.Core.Models;
using Application = System.Windows.Application;
using RadioButton = System.Windows.Controls.RadioButton;
using Color = System.Windows.Media.Color;

namespace MksMatchTracker;

public partial class MainWindow
{
    private bool Motion => _settings.Animations && SystemParameters.ClientAreaAnimation && _services.AutoStart;
    private static readonly DependencyProperty GaugeValueProperty = DependencyProperty.Register(
        "GaugeValue", typeof(double), typeof(MainWindow), new PropertyMetadata(0d, (obj, args) =>
        {
            var window = (MainWindow)obj;
            window.Progress.Data = Gauge((double)args.NewValue);
        }));

    private void PaintGauge(double target)
    {
        double old = (double)GetValue(GaugeValueProperty);
        BeginAnimation(GaugeValueProperty, null);
        SetValue(GaugeValueProperty, target);
        if (Motion && DashboardView.IsVisible && old != target)
            BeginAnimation(GaugeValueProperty, new DoubleAnimation(old, target, TimeSpan.FromMilliseconds(320))
            {
                FillBehavior = FillBehavior.Stop,
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            });
    }

    private void Fade(UIElement element)
    {
        if (Motion)
            element.BeginAnimation(OpacityProperty, new DoubleAnimation(0.65, 1, TimeSpan.FromMilliseconds(170))
            { FillBehavior = FillBehavior.Stop });
    }

    private static readonly DependencyProperty CountProperty = DependencyProperty.RegisterAttached(
        "Count", typeof(double), typeof(MainWindow), new PropertyMetadata(0d, (obj, args) =>
            ((TextBlock)obj).Text = Math.Round((double)args.NewValue).ToString("0")));

    private void PaintCount(TextBlock label, int target)
    {
        double old = (double)label.GetValue(CountProperty);
        label.BeginAnimation(CountProperty, null);
        label.SetValue(CountProperty, (double)target);
        label.Text = target.ToString();
        if (Motion && DashboardView.IsVisible && old != target)
            label.BeginAnimation(CountProperty, new DoubleAnimation(old, target, TimeSpan.FromMilliseconds(240))
            { FillBehavior = FillBehavior.Stop });
    }

    private void SlideLatestResult()
    {
        if (!Motion || !DashboardView.IsVisible || FormStrip.Children.Count == 0) return;
        var transform = new TranslateTransform();
        FormStrip.Children[FormStrip.Children.Count - 1].RenderTransform = transform;
        transform.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(180)) { FillBehavior = FillBehavior.Stop });
    }

    private void Motion_Click(object sender, RoutedEventArgs e)
    {
        _settings.Animations = MotionToggle.IsChecked == true;
        _services.Settings.Update(x => x.Animations = _settings.Animations);
        Fade(GeneralPage);
    }

    private void SettingsPage_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string selected }) return;
        StackPanel[] pages = { GeneralPage, OverlayPage, DataPage, ConnectionPage };
        for (int i = 0; i < pages.Length; i++)
            pages[i].Visibility = i.ToString() == selected ? Visibility.Visible : Visibility.Collapsed;
        SettingsNoticeText.Visibility = Visibility.Collapsed;
        SettingsView.ScrollToTop();
        if (selected == "1") UpdatePreview();
        if (!_initializing) Fade(pages[int.Parse(selected)]);
    }

    private void Theme_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string name }) return;
        var theme = Enum.Parse<AppTheme>(name);
        _settings.Theme = theme;
        var colors = theme switch
        {
            AppTheme.Graphite => ("#15171C", "#101216", "#22262D", "#30363F", "#63E5A1", "#FF818D", "#163D30", "#42262F"),
            AppTheme.Ocean => ("#061C28", "#05141F", "#103043", "#20455B", "#62E4F6", "#FFB36B", "#12414A", "#473023"),
            _ => ("#081020", "#070E1C", "#101C30", "#1E3048", "#CBF76B", "#FF8975", "#233326", "#402931")
        };
        void Paint(string key, string hex)
        {
            var brush = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            Application.Current.Resources[key + "Brush"] = brush;
        }
        Paint("WindowBackground", colors.Item1);
        Paint("TitleBar", colors.Item2);
        Paint("Surface", colors.Item3);
        Paint("SurfaceAlt", colors.Item3);
        Paint("SurfaceHover", colors.Item4);
        Paint("Win", colors.Item5);
        Paint("Accent", colors.Item5);
        Paint("Loss", colors.Item6);
        Paint("WinTint", colors.Item7);
        Paint("LossTint", colors.Item8);
        if (_initializing) return;
        _services.Settings.Update(x => x.Theme = theme);
        UpdateDashboard();
        UpdateStatus();
        ShowView(_currentView);
    }

    private void InitializePersonalization()
    {
        GeneralTab.IsChecked = true;
        MotionToggle.IsChecked = _settings.Animations;
        var selected = _settings.Theme switch
        {
            AppTheme.Graphite => GraphiteTheme,
            AppTheme.Ocean => OceanTheme,
            _ => MidnightTheme
        };
        selected.IsChecked = true;
        MetricWins.IsChecked = _settings.Metrics.HasFlag(OverlayMetrics.Wins);
        MetricLosses.IsChecked = _settings.Metrics.HasFlag(OverlayMetrics.Losses);
        MetricWinRate.IsChecked = _settings.Metrics.HasFlag(OverlayMetrics.WinRate);
        MetricStreak.IsChecked = _settings.Metrics.HasFlag(OverlayMetrics.Streak);
    }

    private void Metrics_Click(object sender, RoutedEventArgs e)
    {
        OverlayMetrics metrics = 0;
        if (MetricWins.IsChecked == true) metrics |= OverlayMetrics.Wins;
        if (MetricLosses.IsChecked == true) metrics |= OverlayMetrics.Losses;
        if (MetricWinRate.IsChecked == true) metrics |= OverlayMetrics.WinRate;
        if (MetricStreak.IsChecked == true) metrics |= OverlayMetrics.Streak;
        if (metrics == 0)
        {
            ((System.Windows.Controls.CheckBox)sender).IsChecked = true;
            ShowSettingsNotice("Choose at least one statistic.");
            return;
        }
        _settings.Metrics = metrics;
        _services.Settings.Update(x => x.Metrics = metrics);
        _overlay?.ApplyLayout();
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        var settings = _services.Settings.Current;
        bool sample = _displayStats.TotalMatches == 0;
        PreviewCaption.Text = (sample ? "Sample preview" : "Live preview") +
            $"   ·   {settings.OverlayWidth:0} × {settings.OverlayHeight:0}";
        PreviewStrip.Width = settings.OverlayWidth;
        PreviewStrip.Height = settings.OverlayHeight;
        PreviewStrip.Opacity = _settings.OverlayOpacity;
        PreviewStrip.RenderStats(sample ? new DashboardStats(7, 3, 70, MatchOutcome.Win, 3, 3) : _displayStats,
            settings, settings.OverlayWidth, settings.OverlayHeight);
    }
}
