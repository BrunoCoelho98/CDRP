using CDRP.Core.Presence;
using DiscordRPC;
using DiscordRPC.Message;

namespace CDRP.Services;

/// <summary>Connection to the local Discord client. Reconnects by itself when Discord restarts.</summary>
internal sealed class DiscordPresenceService : IDisposable
{
    private DiscordRpcClient? _client;
    private PresenceModel? _last;

    /// <summary>Raised (on a background thread) when the connection status text changes.</summary>
    public event Action<string>? StatusChanged;

    public string Status { get; private set; } = "Not connected";
    public string? ClientId { get; private set; }

    public void Start(string clientId)
    {
        if (_client is not null && ClientId == clientId)
            return;
        Stop();
        ClientId = clientId;
        var client = new DiscordRpcClient(clientId) { SkipIdenticalPresence = true };
        client.OnReady += (_, e) => SetStatus($"Connected to Discord as {e.User.Username}");
        client.OnConnectionFailed += (_, _) => SetStatus("Discord is not running (retrying…)");
        client.OnClose += (_, e) => SetStatus($"Disconnected from Discord ({e.Reason})");
        client.OnError += (_, e) => Log.Error($"Discord error {e.Code}: {e.Message}");
        client.Initialize();
        _client = client;
        SetStatus("Connecting to Discord…");
        if (_last is not null)
            Set(_last);
    }

    /// <summary>Shows <paramref name="presence"/>, or clears the activity when null.</summary>
    public void Set(PresenceModel? presence)
    {
        _last = presence;
        if (_client is null || _client.IsDisposed)
            return;
        try
        {
            if (presence is null)
                _client.ClearPresence();
            else
                _client.SetPresence(ToRichPresence(presence));
        }
        catch (Exception ex)
        {
            Log.Error("Could not set Discord presence", ex);
        }
    }

    private static RichPresence ToRichPresence(PresenceModel p) => new()
    {
        Type = ActivityType.Playing,
        // Show the game's name in the member list ("Playing Summer Pockets") instead of "CDRP".
        StatusDisplay = StatusDisplayType.Details,
        Details = p.Details,
        State = p.State,
        Assets = new Assets
        {
            LargeImageKey = p.LargeImageKey,
            LargeImageText = p.LargeImageText,
            SmallImageKey = p.SmallImageKey,
            SmallImageText = p.SmallImageText,
        },
        Timestamps = p.Start is { } start ? new Timestamps(start.UtcDateTime) : null,
        Buttons = p.ButtonUrl is not null && p.ButtonLabel is not null
            ? new[] { new Button { Label = p.ButtonLabel, Url = p.ButtonUrl } }
            : null,
    };

    private void SetStatus(string status)
    {
        Status = status;
        StatusChanged?.Invoke(status);
    }

    private void Stop()
    {
        if (_client is null)
            return;
        try
        {
            _client.ClearPresence();
        }
        catch (Exception)
        {
            // Already disconnected.
        }
        _client.Dispose();
        _client = null;
    }

    public void Dispose() => Stop();
}
