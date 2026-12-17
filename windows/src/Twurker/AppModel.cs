using System.Globalization;
using Twurker.Core;

namespace Twurker;

/// <summary>Settings + polling loop. Everything runs on the UI thread; only the HTTP checks
/// themselves run concurrently.</summary>
internal sealed class AppModel
{
    private readonly AppSettings _s;
    private readonly ILiveChecker _checker = new PageLiveChecker();
    private readonly Random _rng = new();
    private readonly System.Windows.Forms.Timer _watchClock = new() { Interval = 60_000 };
    private DateTime _lastWatchTick = DateTime.UtcNow;
    private CancellationTokenSource? _poll;
    private LiveNotifier? _notifier;

    /// <summary>Anything shown in the tray menu or Settings changed.</summary>
    public event Action? Changed;

    public StreamWindowManager Windows { get; }
    public bool IsActive { get; private set; }
    public bool Checking { get; private set; }
    public DateTime? NextCheck { get; private set; }
    public Dictionary<string, ChannelState> States { get; } = [];
    /// <summary>No settings were saved yet: Twurker has never run here.</summary>
    public bool FirstLaunch { get; }

    public AppModel()
    {
        FirstLaunch = !File.Exists(Paths.Settings);
        _s = AppSettings.Load(Paths.Settings);
        Windows = new StreamWindowManager(() => _s.StreamWindow, b => { _s.StreamWindow = b; Save(); });
        Windows.UserClosed += _ => RaiseChanged();
        Windows.Changed += RaiseChanged;
        _watchClock.Tick += (_, _) => WatchClockTick();
    }

    // MARK: settings

    public IReadOnlyList<string> Channels => _s.Channels;

    public PollFrequency Frequency
    {
        get => _s.Frequency;
        set { if (Set(_s.Frequency, value, v => _s.Frequency = v) && IsActive) RestartPolling(); }
    }

    public bool StartAtLogin
    {
        get => _s.StartAtLogin;
        set { if (Set(_s.StartAtLogin, value, v => _s.StartAtLogin = v)) LoginItem.Set(value); }
    }

    public bool ActivateOnLaunch { get => _s.ActivateOnLaunch; set => Set(_s.ActivateOnLaunch, value, v => _s.ActivateOnLaunch = v); }
    public bool StartMinimized { get => _s.StartMinimized; set => Set(_s.StartMinimized, value, v => _s.StartMinimized = v); }
    public bool MuteNewStreams { get => _s.MuteNewStreams; set => Set(_s.MuteNewStreams, value, v => _s.MuteNewStreams = v); }
    public StreamQuality Quality { get => _s.Quality; set => Set(_s.Quality, value, v => _s.Quality = v); }
    /// <summary>Tabs start at Quality, then switch to Auto once you look at them.</summary>
    public bool AutoWhenViewed { get => _s.AutoQualityWhenViewed; set => Set(_s.AutoQualityWhenViewed, value, v => _s.AutoQualityWhenViewed = v); }
    public bool NotifyLive { get => _s.NotifyLive; set => Set(_s.NotifyLive, value, v => _s.NotifyLive = v); }

    private bool Set<T>(T old, T value, Action<T> assign)
    {
        if (EqualityComparer<T>.Default.Equals(old, value)) return false;
        assign(value);
        Save();
        RaiseChanged();
        return true;
    }

    private void Save()
    {
        try { _s.Save(Paths.Settings); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write($"Couldn't save settings: {e.Message}"); }
    }

    private void RaiseChanged() => Changed?.Invoke();

    // MARK: lifecycle

    public void Launch(LiveNotifier notifier)
    {
        _notifier = notifier;
        _notifier.Watch += c => OpenStream(c, activate: true);
        _notifier.SetUp();
        // Keep the Run entry pointing at this exe (it may have moved).
        if (_s.StartAtLogin) LoginItem.Set(true);
        _s.WatchLog.Prune(DateTime.Now);
        _lastWatchTick = DateTime.UtcNow;
        _watchClock.Start();
        if (FirstLaunch) Save();
        if (_s.ActivateOnLaunch) SetActive(true);
    }

    public void Shutdown()
    {
        _poll?.Cancel();
        _watchClock.Stop();
        Save();
        Windows.CloseAll();
    }

    // MARK: user actions

    public void SetActive(bool on)
    {
        if (on == IsActive) return;
        IsActive = on;
        if (on)
        {
            RestartPolling();
        }
        else
        {
            _poll?.Cancel();
            _poll = null;
            NextCheck = null;
            Checking = false;
            Windows.CloseAll();
            States.Clear();
        }
        RaiseChanged();
    }

    public void CheckNow()
    {
        if (IsActive) RestartPolling(); else SetActive(true);
    }

    /// <summary>Returns an error message, or null on success.</summary>
    public string? AddChannel(string raw)
    {
        if (ChannelName.Normalize(raw) is not string name) return $"“{raw.Trim()}” doesn't look like a Twitch channel name.";
        if (_s.Channels.Contains(name)) return $"{name} is already in the list.";
        _s.Channels = ChannelName.Sorted(_s.Channels.Append(name));
        Save();
        RaiseChanged();
        if (IsActive) RestartPolling();
        return null;
    }

    public void RemoveChannel(string name)
    {
        if (!_s.Channels.Remove(name)) return;
        Windows.Close(name);
        States.Remove(name);
        _s.ChannelPrefs.Remove(name);
        Save();
        RaiseChanged();
    }

    /// <summary>Opens a streamer's tab using their settings (sound, quality).</summary>
    public void OpenStream(string channel, bool minimized = false, bool activate = false)
    {
        var p = Prefs(channel);
        Windows.Open(channel, new TabOptions(
            Minimized: minimized,
            Muted: p.StartsMuted(_s.MuteNewStreams),
            Quality: p.QualityOrDefault(_s.Quality),
            AutoWhenViewed: _s.AutoQualityWhenViewed,
            Activate: activate));
    }

    // MARK: per-streamer settings

    public ChannelPrefs Prefs(string channel) => _s.ChannelPrefs.GetValueOrDefault(channel) ?? new ChannelPrefs();

    public void SetPrefs(string channel, ChannelPrefs updated)
    {
        var old = Prefs(channel);
        if (updated.IsDefault) _s.ChannelPrefs.Remove(channel); else _s.ChannelPrefs[channel] = updated;
        Save();
        // Apply sound and quality changes to a tab that's already open.
        if (updated.Mute != old.Mute && updated.Mute != ChannelMute.UseDefault)
            Windows.SetMuted(channel, updated.Mute == ChannelMute.Muted);
        if (updated.Quality != old.Quality) Windows.SetQuality(channel, updated.QualityOrDefault(_s.Quality));
        RaiseChanged();
    }

    // MARK: watch time

    /// <summary>Seconds each streamer's tab has been open this week (weeks start on your PC's first day of the week).</summary>
    public double WatchTimeThisWeek(string channel) =>
        _s.WatchLog.WeekTotal(channel, DateTime.Now, CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek);

    /// <summary>Adds up open-tab time once a minute. Gaps longer than two minutes (the PC slept) aren't counted.</summary>
    private void WatchClockTick()
    {
        var now = DateTime.UtcNow;
        var elapsed = (now - _lastWatchTick).TotalSeconds;
        _lastWatchTick = now;
        if (elapsed > 120 || !Windows.HasTabs) return;
        foreach (var c in Windows.OpenChannels) _s.WatchLog.Add(elapsed, c, DateTime.Now);
        Save();
    }

    public string Status(string channel) => ChannelStatus.Describe(
        IsActive, Checking, States.GetValueOrDefault(channel), Windows.IsOpen(channel), Windows.IsMuted(channel), Prefs(channel).AutoOpen);

    // MARK: polling

    private async void RestartPolling()
    {
        _poll?.Cancel();
        var cts = _poll = new CancellationTokenSource();
        try
        {
            await LoopAsync(cts.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            Log.Write($"Polling stopped: {e}");
        }
        finally
        {
            cts.Dispose();
        }
    }

    private async Task LoopAsync(CancellationToken cancel)
    {
        while (!cancel.IsCancellationRequested)
        {
            var delay = await TickAsync(cancel);
            var deadline = DateTime.UtcNow.AddSeconds(delay);
            NextCheck = deadline.ToLocalTime();
            RaiseChanged();
            // Sleep in short chunks against the wall clock, so a PC that slept through the
            // deadline checks right after waking instead of oversleeping.
            while (true)
            {
                var remaining = deadline - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero) break;
                await Task.Delay(remaining < TimeSpan.FromSeconds(15) ? remaining : TimeSpan.FromSeconds(15), cancel);
            }
        }
    }

    private async Task<double> TickAsync(CancellationToken cancel)
    {
        var current = _s.Channels.ToList();
        Checking = true;
        RaiseChanged();
        var results = await Task.WhenAll(current.Select(async c => (channel: c, live: await _checker.IsLiveAsync(c, cancel))));
        Checking = false;
        cancel.ThrowIfCancellationRequested();

        var anyUnknown = false;
        foreach (var (c, result) in results)
        {
            if (!_s.Channels.Contains(c)) continue;
            if (result is null) anyUnknown = true;
            if (!States.TryGetValue(c, out var st)) States[c] = st = new ChannelState();
            var action = st.Update(result, Windows.IsOpen(c));
            switch (action)
            {
                case StreamAction.Open:
                    var autoOpen = Prefs(c).AutoOpen;
                    if (autoOpen) OpenStream(c, minimized: _s.StartMinimized);
                    if (_s.NotifyLive) _notifier?.PostLive(c, autoOpen);
                    break;
                case StreamAction.Close:
                    Windows.Close(c);
                    break;
            }
            Log.Write($"{c} -> {(result is bool b ? b ? "live" : "offline" : "unknown")} ({action})");
        }
        return Schedule.NextDelay(_s.Frequency, current.Select(c => States.GetValueOrDefault(c)).OfType<ChannelState>(), anyUnknown, _rng);
    }
}
