using System.Threading;
using System.Windows;
using MksMatchTracker.Core.Services;
using Application = System.Windows.Application;
using MessageBox = System.Windows.MessageBox;

namespace MksMatchTracker;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private bool _ownsMutex;
    private AppServices? _services;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, @"Local\MKSMatchTracker.SingleInstance", out bool createdNew);
        _ownsMutex = createdNew;
        if (!createdNew)
        {
            MessageBox.Show(
                "MKS Match Tracker is already running.",
                "MKS Match Tracker",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            AppLog.Write($"Unhandled UI exception: {args.Exception}");
            args.Handled = true;
            MessageBox.Show(
                "MKS Match Tracker encountered an unexpected error and will close.\n\n" + args.Exception.Message,
                "MKS Match Tracker",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        };

        _services = new AppServices(AppPaths.Default);
        var window = new MainWindow(_services);
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _services?.Dispose();
        if (_ownsMutex)
        {
            try
            {
                _singleInstanceMutex?.ReleaseMutex();
            }
            catch
            {
                // Ignore mutex cleanup failures during shutdown.
            }
        }

        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
