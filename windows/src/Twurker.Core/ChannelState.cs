namespace Twurker.Core;

public enum StreamAction { None, Open, Close }

/// <summary>Per-streamer state machine. Pure logic; the app feeds it check results.</summary>
public sealed record ChannelState
{
    /// <summary>A live stream is in progress and we opened a tab for it.</summary>
    public bool Watching { get; private set; }
    /// <summary>The user closed our tab during this stream; don't reopen until it ends.</summary>
    public bool UserClosed { get; private set; }
    public int OfflineStrikes { get; private set; }
    public bool? LastResult { get; private set; }

    /// <param name="live">Result of the latest check (null = unknown, never changes state).</param>
    /// <param name="tabOpen">Whether our tab for this channel is currently open.</param>
    /// <param name="confirmations">Offline checks in a row needed before closing.</param>
    public StreamAction Update(bool? live, bool tabOpen, int confirmations = 2)
    {
        if (live is not bool isLive) return StreamAction.None;
        LastResult = isLive;
        if (isLive)
        {
            OfflineStrikes = 0;
            if (!Watching)
            {
                Watching = true;
                UserClosed = false;
                return StreamAction.Open;
            }
            if (!UserClosed && !tabOpen) UserClosed = true;
            return StreamAction.None;
        }
        if (!Watching) return StreamAction.None;
        OfflineStrikes++;
        if (OfflineStrikes < confirmations) return StreamAction.None;
        Watching = false;
        UserClosed = false;
        OfflineStrikes = 0;
        return StreamAction.Close;
    }

    /// <summary>True while we're waiting to confirm that a stream really ended.</summary>
    public bool ConfirmingOffline => Watching && OfflineStrikes > 0;
}
