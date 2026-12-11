namespace Twurker;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // One copy only: a second launch quits right away.
        using var mutex = new Mutex(true, @"Local\com.maktig.Twurker", out var first);
        if (!first) return;

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Log.Write($"Unhandled: {e.Exception}");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write($"Fatal: {e.ExceptionObject}");

        ApplicationConfiguration.Initialize();
        using var app = new TrayApp();
        Application.Run(app);
    }
}

/// <summary>Owns the app's lifetime: there's no main window, only the tray icon.</summary>
internal sealed class TrayApp : ApplicationContext
{
    private readonly AppModel _model;
    private readonly TrayIcon _tray;
    private SettingsForm? _settings;

    public TrayApp()
    {
        _model = new AppModel();
        _tray = new TrayIcon(_model, ShowSettings, ExitApp);
        _model.Launch(_tray.Notifier);
        if (_model.FirstLaunch)
        {
            // Windows tucks new tray icons away, so say where Twurker went and start with Settings.
            _tray.ShowHint("Twurker is running in the system tray", "Click its icon to turn polling on or off. Right-click it for the menu.");
            ShowSettings();
        }
    }

    private void ShowSettings()
    {
        if (_settings is null || _settings.IsDisposed)
        {
            _settings = new SettingsForm(_model, TwitchAccount.Shared);
            _settings.FormClosed += (_, _) => TwitchAccount.Shared.ReleaseProbe();
        }
        _settings.Show();
        if (_settings.WindowState == FormWindowState.Minimized) _settings.WindowState = FormWindowState.Normal;
        _settings.Activate();
        _ = TwitchAccount.Shared.RefreshAsync();
    }

    private void ExitApp()
    {
        _model.Shutdown();
        _tray.Dispose();
        ExitThread();
    }
}
