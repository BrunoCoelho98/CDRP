# CDRP (Custom Discord Rich Presence)

CDRP shows the game you are playing on Discord, with its proper name, cover art and play time,
for the games Discord does not recognise by itself. It was made with visual novels in mind
(they often run on generic engines such as KiriKiri, Siglus or ONScripter, so Discord shows
nothing or the engine's name), but it works for any game.

![CDRP icon](CDRP_icon.jpeg)

## Features

- **Automatic recognition** from four sources, tried in this order for each window:
  1. **Your list** (`games.json`): match by process name, window title, or both.
  2. **Your Steam library**: any game installed through Steam, read from the local
     `appmanifest` files, with its Steam cover art.
  3. **Discord's game database**: the public list of thousands of games Discord can
     detect, downloaded once a week and kept offline.
  4. **[VNDB](https://vndb.org)** (the Visual Novel Database): when a process runs a visual
     novel engine, its window title is looked up on VNDB to get the title and cover.
- **Cover art on Discord** straight from Steam, VNDB or Discord, or any image URL you give
  it. No need to upload images to a Discord application (you still can).
- **Play time that means something**: time with the game focused counts as played; time with
  the game open in the background counts as paused. Discord shows the play time and a
  "Paused" state. Play time is also totalled per game across sessions (Library tab).
- **"Playing <game name>"** in the member list instead of the application's name.
- An optional **button** on your profile linking to the game's Steam or VNDB page.
- **Add game** tab: pick the game's window from a list instead of writing JSON by hand.
- Runs in the **system tray**, optional **start with Windows**, and a **Hide from Discord**
  switch that keeps tracking time without showing anything.
- `games.json` is reloaded automatically when you edit it.

## Download

Get `CDRP.exe` from the [Releases](https://github.com/BrunoCoelho98/CDRP/releases) page (or from
the latest *Build* run under *Actions*) and run it. It is a single self-contained file: no
.NET installation needed. Discord (desktop app) must be running.

## Adding games

Most games installed through Steam, listed by Discord, or available on VNDB are recognised
without doing anything. For the others, open the **Add game** tab, pick the game's window,
check the name and click **Add game**. Or edit `games.json` directly
(**Add game → Edit games.json**; it lives in `%AppData%\CDRP`):

```json
[
  {
    "name": "Summer Pockets",
    "processName": "SiglusEngine_SteamEN",
    "windowTitle": "Summer Pockets",
    "icon": "summer_pockets_logo"
  },
  {
    "name": "Some Visual Novel",
    "processName": "krkr",
    "windowTitle": "^Some Visual Novel( - .*)?$",
    "titleMatch": "regex",
    "vndbId": "v12345"
  }
]
```

| Field | Meaning |
| --- | --- |
| `name` | Name shown on Discord. Required. |
| `processName` | Process name, with or without `.exe`. |
| `windowTitle` | Text matched against the window title. |
| `titleMatch` | How `windowTitle` is matched: `contains` (default), `exact`, `startsWith` or `regex`. All ignore case. |
| `icon` | Image: an `https://` URL, or the name of an image uploaded to the Discord application. Leave it out to use the Steam/VNDB cover. |
| `vndbId` | VNDB id (`v12345`): uses its cover and links its VNDB page. |
| `steamAppId` | Steam app id: uses its cover and links its store page. |
| `url` | Any `https://` link, shown as a button on Discord. |

At least one of `processName` and `windowTitle` is needed; when both are given, both must match.
Many visual novels share an engine executable (e.g. `SiglusEngine.exe`), so match those by
window title too.

## Settings

The **Settings** tab turns each source on or off and controls what Discord shows. Everything is
stored in `%AppData%\CDRP`:

| File | Contents |
| --- | --- |
| `settings.json` | Settings. Also holds `ignoredProcesses` (never treated as games), `extraSteamLibraries`, `pollIntervalSeconds` and `sessionGraceSeconds`. |
| `games.json` | Your games. |
| `stats.json` | Total play time per game. |
| `cache\` | Discord's game database, VNDB answers and cover URLs. Safe to delete. |
| `cdrp.log` | Log, useful when something is not detected. |

### Using your own Discord application

CDRP uses its own Discord application by default. To upload your own images, create an
application at <https://discord.com/developers/applications>, upload images under
*Rich Presence → Art Assets*, and put its Application ID in **Settings → Discord application id**
(or in the `DISCORD_CLIENT_ID` environment variable). Also upload an image named `cdrp_icon`:
it is shown as the small image.

## Privacy

CDRP reads window titles and process names on your computer. It sends:

- nothing about your windows to Discord except the game shown in your activity;
- a request for Discord's public game list (weekly) and the asset list of the Discord application;
- Steam app ids to Steam's store/CDN to find covers;
- the window title of processes that run a **visual novel engine** to VNDB. Other programs'
  titles are never sent anywhere.

## Building from source

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```
git clone https://github.com/BrunoCoelho98/CDRP.git
cd CDRP
dotnet test CDRP.Tests
dotnet run --project CDRP
```

To produce the single-file exe:

```
dotnet publish CDRP/CDRP.csproj -c Release -r win-x64 --self-contained true -o publish
```

Or open `CDRP.sln` in Visual Studio 2022.

### Releasing

Raise `<Version>` in `CDRP/CDRP.csproj` and merge to `master`: the *Build* workflow creates the
`v<version>` tag and a GitHub release with `CDRP.exe` attached, once per version.

### Project layout

| Project | Contents |
| --- | --- |
| `CDRP.Core` | Everything that is not Windows-specific: game sources (games.json, Steam, Discord database, VNDB), the detector, play-time tracking, statistics and what to show on Discord. |
| `CDRP` | The Windows app (WPF): window scanning, Discord connection, tray icon and UI. |
| `CDRP.Tests` | xUnit tests for `CDRP.Core`. |

## License

See [LICENSE.txt](LICENSE.txt).
