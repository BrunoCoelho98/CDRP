using CDRP.Core.Models;
using CDRP.Core.Presence;
using CDRP.Core.Tracking;

namespace CDRP.Tests;

public class TrackerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 20, 0, 0, TimeSpan.Zero);
    private static readonly DetectedGame A = new() { Id = "a", Name = "Game A", Source = GameSource.Custom };
    private static readonly DetectedGame B = new() { Id = "b", Name = "Game B", Source = GameSource.Custom };

    private static DateTimeOffset At(int seconds) => T0.AddSeconds(seconds);

    [Fact]
    public void Splits_time_into_played_and_paused()
    {
        var t = new PlaySessionTracker();
        t.Update(A, true, At(0));
        t.Update(A, true, At(10));   // +10 played
        t.Update(A, false, At(20));  // +10 played (state at previous scan), now paused
        t.Update(A, false, At(50));  // +30 paused
        t.Update(A, true, At(60));   // +10 paused, resumed

        var s = t.Current!;
        Assert.Equal(TimeSpan.FromSeconds(20), s.PlayTime);
        Assert.Equal(TimeSpan.FromSeconds(40), s.PausedTime);
        Assert.True(s.IsPlaying);
        Assert.Equal(At(60) - TimeSpan.FromSeconds(20), s.PlayingSince);
    }

    [Fact]
    public void Returning_to_the_same_game_resumes_the_play_timer()
    {
        // Regression: the old tracker never restarted the play stopwatch when focus came back.
        var t = new PlaySessionTracker();
        t.Update(A, true, At(0));
        t.Update(A, false, At(5));
        t.Update(A, true, At(10));
        t.Update(A, true, At(15));
        Assert.Equal(TimeSpan.FromSeconds(10), t.Current!.PlayTime);
    }

    [Fact]
    public void PlayingSince_is_stable_while_playing()
    {
        var t = new PlaySessionTracker();
        t.Update(A, true, At(0));
        var since = t.Current!.PlayingSince;
        t.Update(A, true, At(5));
        t.Update(A, true, At(10));
        Assert.Equal(since, t.Current.PlayingSince);
    }

    [Fact]
    public void Game_change_starts_a_new_session()
    {
        var t = new PlaySessionTracker();
        var ended = new List<PlaySession>();
        t.SessionEnded += ended.Add;
        t.Update(A, true, At(0));
        t.Update(A, true, At(10));
        t.Update(B, true, At(20));

        Assert.Equal("b", t.Current!.Game.Id);
        Assert.Equal(TimeSpan.Zero, t.Current.PlayTime);
        Assert.Equal(TimeSpan.FromSeconds(20), Assert.Single(ended).PlayTime);
    }

    [Fact]
    public void Session_survives_short_disappearance_and_ends_after_grace()
    {
        var t = new PlaySessionTracker { GracePeriod = TimeSpan.FromSeconds(20) };
        var ended = new List<PlaySession>();
        t.SessionEnded += ended.Add;
        t.Update(A, true, At(0));
        t.Update(null, false, At(10)); // gone (loading screen?)
        t.Update(A, true, At(15));     // back: same session
        Assert.Empty(ended);

        t.Update(null, false, At(20));
        t.Update(null, false, At(30));
        Assert.Empty(ended);
        t.Update(null, false, At(40));
        var s = Assert.Single(ended);
        Assert.Null(t.Current);
        Assert.Equal(TimeSpan.FromSeconds(15), s.PlayTime);
        // The 5 s it was missing the first time count as paused; the final 20 s do not.
        Assert.Equal(TimeSpan.FromSeconds(5), s.PausedTime);
    }

    [Fact]
    public void Long_gaps_such_as_sleep_are_not_counted()
    {
        var t = new PlaySessionTracker();
        t.Update(A, true, At(0));
        t.Update(A, true, At(3600));
        Assert.Equal(TimeSpan.Zero, t.Current!.PlayTime);
    }

    [Fact]
    public void Stats_accumulate_across_sessions()
    {
        var t = new PlaySessionTracker();
        var stats = new PlayStats(null);
        t.PlayTimeAdded += (g, d) => stats.AddPlayTime(g, d, At(0));
        t.SessionStarted += s => stats.AddSession(s.Game);
        t.Update(A, true, At(0));
        t.Update(A, true, At(60));
        t.Update(B, true, At(70));
        t.Update(A, true, At(80));
        t.Update(A, true, At(140));

        Assert.Equal(TimeSpan.FromSeconds(130), stats.TotalFor("a"));
        Assert.Equal(2, stats.All().First(g => g.Key == "a").Value.Sessions);
    }

    [Fact]
    public void Stats_round_trip_through_disk()
    {
        using var tmp = new TempDir();
        var path = Path.Combine(tmp.Path, "stats.json");
        var stats = new PlayStats(path);
        stats.AddPlayTime(A, TimeSpan.FromMinutes(90), T0);
        stats.Flush();
        Assert.Equal(TimeSpan.FromMinutes(90), new PlayStats(path).TotalFor("a"));
    }

    [Theory]
    [InlineData(45, "45s")]
    [InlineData(125, "2m")]
    [InlineData(7500, "2h 05m")]
    [InlineData(360000, "100h 00m")]
    public void TimeFormat_short(int seconds, string expected) =>
        Assert.Equal(expected, TimeFormat.Short(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Presence_while_playing_uses_cover_timer_and_button()
    {
        var t = new PlaySessionTracker();
        var game = A with { ImageKey = "https://img/x.jpg", Url = "https://vndb.org/v1", UrlLabel = "View on VNDB" };
        t.Update(game, true, At(0));
        t.Update(game, true, At(30));

        var p = PresenceBuilder.Build(t.Current!, TimeSpan.FromHours(3), showPausedState: true, showButton: true);
        Assert.Equal("Game A", p.Details);
        Assert.Equal("3h 00m played in total", p.State);
        Assert.Equal("https://img/x.jpg", p.LargeImageKey);
        Assert.Equal(PresenceBuilder.LogoKey, p.SmallImageKey);
        Assert.Equal(At(0), p.Start);
        Assert.Equal("View on VNDB", p.ButtonLabel);
    }

    [Fact]
    public void Presence_while_paused_has_no_timer_and_falls_back_to_logo()
    {
        var t = new PlaySessionTracker();
        t.Update(A, true, At(0));
        t.Update(A, false, At(90));

        var p = PresenceBuilder.Build(t.Current!, TimeSpan.Zero, showPausedState: true, showButton: true);
        Assert.Equal("Paused · 1m played", p.State);
        Assert.Null(p.Start);
        Assert.Equal(PresenceBuilder.LogoKey, p.LargeImageKey);
        Assert.Null(p.SmallImageKey);
        Assert.Null(p.ButtonUrl);
    }

    [Fact]
    public void Presence_pads_one_character_names()
    {
        var t = new PlaySessionTracker();
        t.Update(A with { Name = "X" }, true, At(0));
        Assert.Equal(2, PresenceBuilder.Build(t.Current!, TimeSpan.Zero, true, true).Details.Length);
    }
}
