using CDRP.Core.Models;

namespace CDRP.Core.Tracking;

/// <summary>One continuous run of a game, from when it was detected until it closed.</summary>
public sealed class PlaySession
{
    internal PlaySession(DetectedGame game, DateTimeOffset startedAt)
    {
        Game = game;
        StartedAt = startedAt;
    }

    public DetectedGame Game { get; internal set; }
    public DateTimeOffset StartedAt { get; }

    /// <summary>Time with the game window focused.</summary>
    public TimeSpan PlayTime { get; internal set; }

    /// <summary>Time with the game open but another window focused.</summary>
    public TimeSpan PausedTime { get; internal set; }

    public TimeSpan TotalTime => PlayTime + PausedTime;

    /// <summary>Whether the game window is focused right now.</summary>
    public bool IsPlaying { get; private set; }

    /// <summary>
    /// While playing: the moment play would have started had it never been paused
    /// (now − <see cref="PlayTime"/>). It stays constant while playing, so Discord's
    /// elapsed timer shows the real play time without being re-sent every scan.
    /// </summary>
    public DateTimeOffset? PlayingSince { get; private set; }

    internal void SetPlaying(bool playing, DateTimeOffset now)
    {
        if (playing && !IsPlaying)
            PlayingSince = now - PlayTime;
        else if (!playing)
            PlayingSince = null;
        IsPlaying = playing;
    }
}
