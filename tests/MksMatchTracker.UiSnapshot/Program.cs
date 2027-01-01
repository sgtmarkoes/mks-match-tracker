using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MksMatchTracker.Core.Models;
using MksMatchTracker.Core.Services;
using Application = System.Windows.Application;

namespace MksMatchTracker.UiSnapshot;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        string outputDirectory = Path.GetFullPath(args.Length > 0 ? args[0] : "docs");
        Directory.CreateDirectory(outputDirectory);

        string tempData = Path.Combine(Path.GetTempPath(), "MksMatchTrackerUiSnapshot", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempData);

        try
        {
            var services = new AppServices(new AppPaths(tempData), autoStart: false);
            SeedSampleMatches(services.Repository);

            var app = new Application
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown
            };
            app.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/MksMatchTracker;component/Themes/Theme.xaml", UriKind.Absolute)
            });

            var window = new MainWindow(services)
            {
                WindowStartupLocation = WindowStartupLocation.Manual,
                ShowInTaskbar = false,
                ShowActivated = false,
                Left = 0,
                Top = 0
            };

            window.Show();
            Flush(window);

            Render(window, Path.Combine(outputDirectory, "preview-dashboard.png"));

            window.ShowView(AppView.History);
            Flush(window);
            Render(window, Path.Combine(outputDirectory, "preview-history.png"));

            window.ShowView(AppView.Settings);
            window.Height = 730;
            Flush(window);
            Render(window, Path.Combine(outputDirectory, "preview-settings.png"));

            void Select(string name) =>
                ((System.Windows.Controls.RadioButton)window.FindName(name)).IsChecked = true;
            Select("OverlayTab");
            Flush(window);
            Render(window, Path.Combine(outputDirectory, "preview-overlay-settings.png"));
            foreach (string theme in new[] { "Graphite", "Ocean", "Midnight" })
            {
                Select("GeneralTab");
                Select(theme + "Theme");
                window.ShowView(AppView.Dashboard);
                Flush(window);
                if (theme != "Midnight") Render(window, Path.Combine(outputDirectory, $"preview-{theme}.png"));
                window.ShowView(AppView.Settings);
            }

            var overlay = new OverlayWindow(services.Settings)
            {
                Left = 0,
                Top = 0,
                ShowActivated = false,
                ShowInTaskbar = false
            };
            List<MatchOutcome> outcomes = services.Repository.GetMatches()
                .Where(match => match.IsCounted)
                .Reverse()
                .Select(match => match.Outcome)
                .ToList();
            overlay.UpdateStats(StatsCalculator.Compute(outcomes));
            overlay.Show();
            Flush(overlay);
            Render(overlay, Path.Combine(outputDirectory, "preview-overlay.png"));

            overlay.SetSize(AppSettings.OverlayLargeWidth, AppSettings.OverlayLargeHeight);
            Flush(overlay);
            Render(overlay, Path.Combine(outputDirectory, "preview-overlay-large.png"));

            overlay.SetSize(260, 150);
            Flush(overlay);
            Render(overlay, Path.Combine(outputDirectory, "preview-overlay-compact.png"));
            services.Settings.Update(s => s.OverlayLayout = OverlayLayout.Minimal);
            overlay.SetSize(220, 34);
            overlay.ApplyLayout();
            Flush(overlay);
            Render(overlay, Path.Combine(outputDirectory, "preview-overlay-minimal.png"));
            overlay.Close();

            // Exercise both confirmation paths against the temporary sample database.
            window.ShowView(AppView.Dashboard);
            var reset = (System.Windows.Controls.Button)window.FindName("QuickReset");
            foreach (bool confirm in new[] { false, true })
            {
                window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    var dialog = app.Windows.OfType<ConfirmDialog>().Single();
                    var button = (System.Windows.Controls.Button)dialog.FindName(confirm ? "ConfirmButton" : "CancelButton");
                    button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                }));
                reset.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Flush(window);
                if (services.Repository.GetMatches().Count != outcomes.Count ||
                    services.Repository.GetCountedOutcomes().Count != (confirm ? 0 : outcomes.Count))
                    throw new InvalidOperationException("Quick reset did not preserve the expected records.");
            }

            window.Close();
            app.Shutdown();
            Console.WriteLine($"Rendered previews to {outputDirectory}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
        finally
        {
            try
            {
                Directory.Delete(tempData, recursive: true);
            }
            catch
            {
                // Best-effort cleanup of preview data.
            }
        }
    }

    private static void SeedSampleMatches(MatchRepository repository)
    {
        DateTime now = DateTime.UtcNow;
        var samples = new (string Key, MatchOutcome Outcome, int PlaylistId, string Playlist, int TeamScore, int OpponentScore, int MinutesAgo)[]
        {
            ("guid:SAMPLE01", MatchOutcome.Win, 11, "Ranked Doubles (2v2)", 3, 1, 25),
            ("guid:SAMPLE02", MatchOutcome.Win, 11, "Ranked Doubles (2v2)", 4, 2, 70),
            ("guid:SAMPLE03", MatchOutcome.Loss, 13, "Ranked Standard (3v3)", 1, 3, 180),
            ("guid:SAMPLE04", MatchOutcome.Win, 11, "Ranked Doubles (2v2)", 2, 1, 1440),
            ("guid:SAMPLE05", MatchOutcome.Win, 10, "Ranked Duel (1v1)", 5, 3, 1500),
            ("guid:SAMPLE06", MatchOutcome.Win, 11, "Ranked Doubles (2v2)", 3, 0, 2900),
            ("guid:SAMPLE07", MatchOutcome.Loss, 13, "Ranked Standard (3v3)", 2, 4, 4300),
            ("guid:SAMPLE08", MatchOutcome.Win, 28, "Ranked Rumble", 4, 3, 5800)
        };

        foreach (var sample in samples)
        {
            DateTime playedAt = now.AddMinutes(-sample.MinutesAgo);
            repository.TryInsert(new MatchRecord(
                Id: 0,
                MatchKey: sample.Key,
                MatchGuid: sample.Key[5..],
                PlayedAtUtc: playedAt,
                Outcome: sample.Outcome,
                PlaylistId: sample.PlaylistId,
                PlaylistName: sample.Playlist,
                PlayerName: "SgtMarkoes",
                LocalTeam: 0,
                OpponentTeam: 1,
                WinnerTeamNum: sample.Outcome == MatchOutcome.Win ? 0 : 1,
                TeamScore: sample.TeamScore,
                OpponentScore: sample.OpponentScore,
                IsCounted: true,
                CreatedAtUtc: playedAt));
        }
    }

    private static void Flush(Window window)
    {
        window.UpdateLayout();
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        window.UpdateLayout();
    }

    private static void Render(Window window, string path)
    {
        DpiScale dpi = VisualTreeHelper.GetDpi(window);
        int width = Math.Max(1, (int)Math.Ceiling(window.ActualWidth * dpi.DpiScaleX));
        int height = Math.Max(1, (int)Math.Ceiling(window.ActualHeight * dpi.DpiScaleY));

        var bitmap = new RenderTargetBitmap(
            width,
            height,
            dpi.PixelsPerInchX,
            dpi.PixelsPerInchY,
            PixelFormats.Pbgra32);
        bitmap.Render(window);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using FileStream stream = File.Create(path);
        encoder.Save(stream);
        Console.WriteLine($"Wrote {path} ({width}x{height})");
    }
}
