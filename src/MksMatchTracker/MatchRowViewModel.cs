using System.Globalization;
using System.Windows;
using System.Windows.Media;
using MksMatchTracker.Core.Models;
using Application = System.Windows.Application;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;

namespace MksMatchTracker;

public sealed class MatchRowViewModel
{
    public string ResultText { get; }
    public Brush BadgeBackground { get; }
    public Brush BadgeForeground { get; }
    public string PlaylistName { get; }
    public string ScoreText { get; }
    public string PlayedText { get; }
    public string ExcludedText { get; }
    public Visibility ExcludedVisibility { get; }

    public MatchRowViewModel(MatchRecord record)
    {
        bool win = record.Outcome == MatchOutcome.Win;
        ResultText = win ? "WIN" : "LOSS";
        BadgeBackground = GetBrush(
            win ? "WinTintBrush" : "LossTintBrush",
            win ? Color.FromRgb(29, 58, 44) : Color.FromRgb(59, 34, 37));
        BadgeForeground = GetBrush(
            win ? "WinBrush" : "LossBrush",
            win ? Color.FromRgb(61, 220, 132) : Color.FromRgb(255, 92, 92));
        PlaylistName = record.PlaylistName;
        ScoreText = FormatScore(record);
        PlayedText = FormatPlayedTime(record.PlayedAtUtc.ToLocalTime());
        ExcludedText = record.IsCounted ? string.Empty : "Excluded from statistics";
        ExcludedVisibility = record.IsCounted ? Visibility.Collapsed : Visibility.Visible;
    }

    public static string FormatScore(MatchRecord record)
    {
        if (record.TeamScore is int team && record.OpponentScore is int opponent)
        {
            return $"{team}–{opponent}";
        }

        return "—";
    }

    public static string FormatPlayedTime(DateTime localTime)
    {
        DateTime today = DateTime.Today;
        if (localTime.Date == today)
        {
            return "Today " + localTime.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        if (localTime.Date == today.AddDays(-1))
        {
            return "Yesterday " + localTime.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        if (localTime.Year == today.Year)
        {
            return localTime.ToString("d MMM HH:mm", CultureInfo.InvariantCulture);
        }

        return localTime.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
    }

    private static Brush GetBrush(string key, Color fallback)
    {
        if (Application.Current?.TryFindResource(key) is Brush brush)
        {
            return brush;
        }

        var solid = new SolidColorBrush(fallback);
        solid.Freeze();
        return solid;
    }
}
