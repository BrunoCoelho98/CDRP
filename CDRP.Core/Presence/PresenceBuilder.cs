using CDRP.Core.Detection;
using CDRP.Core.Tracking;

namespace CDRP.Core.Presence;

/// <summary>Builds the Discord activity for a play session.</summary>
public static class PresenceBuilder
{
    /// <summary>Asset key of the CDRP logo uploaded to the Discord application.</summary>
    public const string LogoKey = "cdrp_icon";

    // Discord limits text fields to 128 bytes and requires at least 2 characters.
    private const int MaxText = 128;

    public static PresenceModel Build(PlaySession session, TimeSpan lifetimeTotal, bool showPausedState, bool showButton)
    {
        var game = session.Game;
        var paused = showPausedState && !session.IsPlaying;

        string state;
        if (paused)
            state = $"Paused · {TimeFormat.Short(session.PlayTime)} played";
        else if (lifetimeTotal >= TimeSpan.FromMinutes(1))
            state = $"{TimeFormat.Short(lifetimeTotal)} played in total";
        else
            state = "Playing";

        var smallText = $"Session: {TimeFormat.Short(session.PlayTime)} played, {TimeFormat.Short(session.PausedTime)} paused";
        var hasCover = !string.IsNullOrWhiteSpace(game.ImageKey);
        var buttonOk = showButton && !string.IsNullOrEmpty(game.Url) && game.Url.Length <= 512
                       && game.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

        return new PresenceModel
        {
            Details = Text(game.Name),
            State = Text(state),
            LargeImageKey = hasCover ? game.ImageKey! : LogoKey,
            LargeImageText = Text(game.Name),
            SmallImageKey = hasCover ? LogoKey : null,
            SmallImageText = hasCover ? Text(smallText) : null,
            // While paused there is no timer: the play time is in the state text instead.
            Start = paused ? null : session.PlayingSince ?? session.StartedAt,
            ButtonLabel = buttonOk ? Text(game.UrlLabel ?? "Game page", 32) : null,
            ButtonUrl = buttonOk ? game.Url : null,
        };
    }

    private static string Text(string s, int maxBytes = MaxText)
    {
        s = s.Trim();
        if (s.Length < 2)
            s = s.PadRight(2, '\u2800'); // braille blank: Discord rejects 1-character fields
        return TextUtil.TruncateUtf8(s, maxBytes);
    }
}
