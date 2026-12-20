using CDRP.Core.Models;

namespace CDRP.Core.Tracking;

/// <summary>
/// Turns periodic scans ("game X is open, focused or not") into play sessions with
/// play time and paused time. Time between two scans is credited to the state seen at
/// the first one. A game that disappears is kept for a grace period (loading screens,
/// restarts) before its session ends.
/// </summary>
public sealed class PlaySessionTracker
{
    private DateTimeOffset? _lastUpdate;
    private DateTimeOffset? _missingSince;

    /// <summary>How long a game may be missing before its session ends.</summary>
    public TimeSpan GracePeriod { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Gaps longer than this between scans (sleep, hibernation) are not counted at all.
    /// </summary>
    public TimeSpan MaxGap { get; set; } = TimeSpan.FromMinutes(2);

    public PlaySession? Current { get; private set; }

    /// <summary>Raised when play time is credited to a game, with the amount added.</summary>
    public event Action<DetectedGame, TimeSpan>? PlayTimeAdded;

    /// <summary>Raised when a new session starts.</summary>
    public event Action<PlaySession>? SessionStarted;

    /// <summary>Raised when a session ends.</summary>
    public event Action<PlaySession>? SessionEnded;

    /// <param name="game">The detected game, or null when none is open.</param>
    /// <param name="focused">Whether the game's window has focus.</param>
    /// <param name="now">Time of the scan.</param>
    public void Update(DetectedGame? game, bool focused, DateTimeOffset now)
    {
        Accumulate(now);

        if (game is null)
        {
            if (Current is null)
                return;
            _missingSince ??= now;
            Current.SetPlaying(false, now);
            if (now - _missingSince.Value >= GracePeriod)
                End(now);
            return;
        }

        if (Current is not null && Current.Game.Id != game.Id)
            End(now);

        if (Current is null)
        {
            Current = new PlaySession(game, now);
            SessionStarted?.Invoke(Current);
        }
        else
            Current.Game = game; // keep the latest name/cover

        _missingSince = null;
        Current.SetPlaying(focused, now);
    }

    /// <summary>Ends the current session, e.g. when the application exits.</summary>
    public void Stop(DateTimeOffset now)
    {
        Accumulate(now);
        End(now);
    }

    private void Accumulate(DateTimeOffset now)
    {
        var last = _lastUpdate;
        _lastUpdate = now;
        if (Current is null || last is null)
            return;
        var delta = now - last.Value;
        if (delta <= TimeSpan.Zero || delta > MaxGap)
            return;
        if (Current.IsPlaying)
        {
            Current.PlayTime += delta;
            PlayTimeAdded?.Invoke(Current.Game, delta);
        }
        else
        {
            Current.PausedTime += delta;
        }
    }

    private void End(DateTimeOffset now)
    {
        if (Current is null)
            return;
        // Time spent waiting for a vanished game to return is not paused time.
        if (_missingSince is not null)
        {
            var missing = now - _missingSince.Value;
            Current.PausedTime = missing >= Current.PausedTime ? TimeSpan.Zero : Current.PausedTime - missing;
        }
        var ended = Current;
        Current = null;
        _missingSince = null;
        ended.SetPlaying(false, now);
        SessionEnded?.Invoke(ended);
    }
}
