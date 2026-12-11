using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Twurker;

internal static class Paths
{
    /// <summary>%APPDATA%\Twurker: settings.</summary>
    public static string Roaming { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Twurker");

    /// <summary>%LOCALAPPDATA%\Twurker: the web view's cookies (sign-in) and cache, and the log.</summary>
    public static string Local { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Twurker");

    public static string Settings => Path.Combine(Roaming, "settings.json");
    public static string WebData => Path.Combine(Local, "WebView2");
    public static string LogFile => Path.Combine(Local, "Twurker.log");
}

internal static class Log
{
    private static readonly object Gate = new();

    public static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Paths.Local);
                var info = new FileInfo(Paths.LogFile);
                if (info.Exists && info.Length > 1_000_000) File.Move(Paths.LogFile, Paths.LogFile + ".old", overwrite: true);
                File.AppendAllText(Paths.LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        Debug.WriteLine(message);
    }
}

/// <summary>"Start at login": a value under HKCU\...\Run pointing at this exe.</summary>
internal static class LoginItem
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "Twurker";

    public static void Set(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled && Environment.ProcessPath is string exe) key.SetValue(Name, $"\"{exe}\"");
            else if (!enabled) key.DeleteValue(Name, throwOnMissingValue: false);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            Log.Write($"Couldn't update start at login: {e.Message}");
        }
    }
}

/// <summary>Keeps the PC from idle-sleeping while any stream is open.</summary>
internal static class KeepAwake
{
    [Flags]
    private enum ExecutionState : uint { SystemRequired = 0x1, Continuous = 0x80000000 }

    [DllImport("kernel32.dll")]
    private static extern ExecutionState SetThreadExecutionState(ExecutionState state);

    private static bool _on;

    /// <summary>Call on the UI thread (the request belongs to the calling thread).</summary>
    public static void Set(bool on)
    {
        if (on == _on) return;
        _on = on;
        SetThreadExecutionState(on ? ExecutionState.Continuous | ExecutionState.SystemRequired : ExecutionState.Continuous);
    }
}

internal static class Native
{
    private const int SwShowMinNoActive = 7;
    private const int SwShowNoActivate = 4;
    private static readonly IntPtr HwndTop = IntPtr.Zero;
    private const uint SwpNoSize = 0x1, SwpNoMove = 0x2, SwpNoActivate = 0x10, SwpShowWindow = 0x40;

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    public static void MinimizeWithoutActivating(Form f) => ShowWindow(f.Handle, SwShowMinNoActive);

    /// <summary>Restores a minimized window, or raises it to the top, without taking keyboard focus.</summary>
    public static void ShowWithoutActivating(Form f)
    {
        if (f.WindowState == FormWindowState.Minimized) ShowWindow(f.Handle, SwShowNoActivate);
        SetWindowPos(f.Handle, HwndTop, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpShowWindow);
    }
}

internal static class Shell
{
    public static void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Write($"Couldn't open {target}: {e.Message}");
        }
    }
}

/// <summary>Release notes bundled in the exe (built from windows/docs/changelog.html).</summary>
internal static class ReleaseNotes
{
    public const string OnlineUrl = "https://github.com/maktig/twurker/blob/main/windows/docs/changelog.html";

    /// <summary>Copies the bundled page to a temporary file and opens it in the default browser.</summary>
    public static void Open()
    {
        try
        {
            using var stream = typeof(ReleaseNotes).Assembly.GetManifestResourceStream("changelog.html");
            if (stream is null) { Shell.Open(OnlineUrl); return; }
            var copy = Path.Combine(Path.GetTempPath(), "Twurker Release Notes.html");
            using (var file = File.Create(copy)) stream.CopyTo(file);
            Shell.Open(copy);
        }
        catch (IOException)
        {
            Shell.Open(OnlineUrl);
        }
    }
}
