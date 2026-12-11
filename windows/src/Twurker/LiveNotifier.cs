using Microsoft.Toolkit.Uwp.Notifications;

namespace Twurker;

/// <summary>"&lt;streamer&gt; is live" notifications, with a Watch button that opens the stream's tab.</summary>
internal sealed class LiveNotifier
{
    private readonly SynchronizationContext _ui;
    private readonly NotifyIcon _fallback;

    /// <summary>Called with the streamer's name when you click Watch (or the notification itself).</summary>
    public event Action<string>? Watch;

    public LiveNotifier(NotifyIcon fallback)
    {
        _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        _fallback = fallback;
    }

    public void SetUp()
    {
        try
        {
            ToastNotificationManagerCompat.OnActivated += e =>
            {
                var args = ToastArguments.Parse(e.Argument);
                if (args.TryGetValue("channel", out var channel)) _ui.Post(_ => Watch?.Invoke(channel), null);
            };
        }
        catch (Exception e)
        {
            Log.Write($"Notifications unavailable: {e.Message}");
        }
    }

    public void PostLive(string channel, bool opened)
    {
        var body = opened ? "The stream is open in Twurker." : "Click Watch to open the stream.";
        try
        {
            new ToastContentBuilder()
                .AddArgument("channel", channel)
                .AddText($"{channel} is live")
                .AddText(body)
                .AddButton(new ToastButton().SetContent("Watch").AddArgument("channel", channel))
                .Show(toast => toast.Tag = $"live-{channel}");
        }
        catch (Exception e)
        {
            // Older or locked-down Windows: fall back to a tray balloon (click it to watch).
            Log.Write($"Couldn't post a toast: {e.Message}");
            _balloonChannel = channel;
            _fallback.ShowBalloonTip(5000, $"{channel} is live", body, ToolTipIcon.None);
        }
    }

    private string? _balloonChannel;

    /// <summary>Hook for the tray icon's BalloonTipClicked.</summary>
    public void BalloonClicked()
    {
        if (_balloonChannel is { } c) Watch?.Invoke(c);
        _balloonChannel = null;
    }
}
