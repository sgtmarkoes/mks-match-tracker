# MKS Match Tracker

A lightweight Windows desktop utility that records your Rocket League match results automatically, using the official Rocket League Stats API. No BakkesMod, no cloud service, no account. Everything is stored locally in SQLite.

[Download for Windows](https://github.com/sgtmarkoes/mks-match-tracker/releases/latest/download/MksMatchTracker.exe) · [Explore the themes and overlay](https://sgtmarkoes.github.io/mks-match-tracker/)

![Dashboard](docs/preview-dashboard.png)

## Dashboard and tracking in v0.5.0

The **Reset** button beside the Overview filters asks for confirmation. It excludes all existing matches from statistics across all periods and playlists. Match history stays intact. The reset cannot be undone.

Under **Settings → General**, choose Midnight, Graphite or Ocean. Turn off subtle animations here for a stationary dashboard and overlay.

**Since reset** shows all counted matches. **Current session** starts when the tracker detects Rocket League, including when you start the tracker mid-game. **Today** uses local time. Each period respects statistics resets. The playlist and period filters also control the overlay. History always includes all saved matches.

Recent form shows up to ten results, newest on the right. ↑ means consecutive wins and ↓ means consecutive losses. If you switch accounts, use **Settings → Connection → Forget tracked player** before playing on the new account. First-time identification can depend on the camera target, so avoid spectating during setup.

A failed database save is retried every five seconds while the tracker is open. Pending results are held in memory. Keep the tracker open until the warning clears.

## Requirements

- Windows 10 or 11 (x64)
- To build: .NET 9 SDK
- To run the published build: .NET 9 Desktop Runtime (or build self-contained, see below)
- Rocket League with the Stats API enabled (see below)

## Enable the Rocket League Stats API

MKS Match Tracker reads the same local Stats API that Rocket League exposes on `127.0.0.1`.

1. Open `%USERPROFILE%\Documents\My Games\Rocket League\TAGame\Config\TAStatsAPI.ini`
   (if it does not exist, copy `DefaultStatsAPI.ini` from the same folder to `TAStatsAPI.ini`).
2. Make sure the file contains:

   ```ini
   [TAGame.MatchStatsExporter_TA]
   Port=49123
   WebPort=49124
   PacketSendRate=1
   ```

   `PacketSendRate` must be greater than 0 for the API to be enabled (maximum 120).
3. Restart Rocket League after changing the file.

The Settings view in the app shows whether the config was found, which port is used and whether the API is enabled.

## Mini overlay (optional)

**Settings → Overlay** lets you preview the tracker even with Rocket League closed. Choose any combination of wins, losses, win rate and streak. At least one must remain selected. Minimal uses a single row with arrows and no streak label or dividers. The preview uses labeled sample data if the active filters have no matches.

![Mini overlay](docs/preview-overlay.png)

- It appears only while Rocket League is open and in the foreground, and stays inside the Rocket League window. It hides when you switch to another app or close the game. While the MKS window is in the foreground it stays visible so you can preview changes.
- Drag the overlay to move it and use its bottom-right corner to resize. Auto layout switches between one row and two rows. Choose Horizontal or Compact to fix the layout. Lock the overlay to let mouse clicks through, then unlock it in Settings to reposition it.
- The **Size** buttons in Settings (Small / Medium / Large) set a preset size; the opacity slider (30%–100%) controls transparency.
- Position, size and opacity are saved in `settings.json` and restored on the next start; **Reset position** puts it back in the top-right corner of the game window.
- It updates automatically whenever a match is recorded, from the same local data as the dashboard.

The overlay is an ordinary WPF window that floats above other windows. It does not inject into Rocket League, read the game's memory, modify game files or hook anything — it only reads the local Stats API the app already uses and asks Windows where the Rocket League window is.

**Fullscreen:** Rocket League's "Fullscreen" mode is exclusive fullscreen, which bypasses the Windows desktop compositor, so no normal window (including this overlay) can be drawn over it. Use **Borderless** in Rocket League's Video settings: it fills the screen the same way and the overlay works. When the app detects exclusive fullscreen it hides the overlay and shows a notice explaining this.

## Build and run

```bash
# Build everything
dotnet build MksMatchTracker.sln -c Release

# Run from source
dotnet run --project src/MksMatchTracker/MksMatchTracker.csproj -c Release

# Run the automated tests
dotnet test tests/MksMatchTracker.Tests/MksMatchTracker.Tests.csproj

# Publish a framework-dependent build to dist/
dotnet publish src/MksMatchTracker/MksMatchTracker.csproj -c Release -r win-x64 --self-contained false -o dist

# Optional: self-contained single-folder build (no .NET runtime needed on the target PC)
dotnet publish src/MksMatchTracker/MksMatchTracker.csproj -c Release -r win-x64 --self-contained true -o dist-selfcontained
```

The published executable is `dist\MksMatchTracker.exe`.

To regenerate the UI preview images in `docs/`:

```bash
dotnet run --project tests/MksMatchTracker.UiSnapshot/MksMatchTracker.UiSnapshot.csproj -c Debug -- docs
```

## Download

Showcase page (GitHub Pages): https://sgtmarkoes.github.io/mks-match-tracker/

Direct download of the latest release: https://github.com/sgtmarkoes/mks-match-tracker/releases/latest/download/MksMatchTracker.exe

## Updates and releases (GitHub)

The app checks GitHub Releases on startup (`sgtmarkoes/mks-match-tracker`) and shows an "Update available" banner with a Download button when a newer version exists. Settings → Connection → About has a manual "Check for updates" button.

To publish a release:

1. Bump `<Version>` in `src/MksMatchTracker/MksMatchTracker.csproj` (for example `0.4.0` -> `0.5.0`).
2. Publish a single-file self-contained build:
   `dotnet publish src/MksMatchTracker/MksMatchTracker.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o dist-single`
3. On GitHub, create a release with tag `v0.5.0` (matching the version) and attach `dist-single/MksMatchTracker.exe` (keep the file name, the showcase download link and the update check rely on it).
4. Existing installs see the update on their next start and open the exe download link.

The app reads the latest release from `https://api.github.com/repos/sgtmarkoes/mks-match-tracker/releases/latest`, compares `tag_name` with its own version, and prefers an `.exe` asset, then a `.zip` asset, as the download link (falling back to the release page).

The showcase page is `docs/index.html`, served by GitHub Pages from the `docs/` folder on `main`.

## Where data is stored

| File | Location |
| --- | --- |
| Match database | `%LocalAppData%\MKSMatchTracker\matches.db` |
| Settings | `%LocalAppData%\MKSMatchTracker\settings.json` |
| Log | `%LocalAppData%\MKSMatchTracker\app.log` |

Deleting the folder resets the app completely.

## Project structure

```
MksMatchTracker.sln
src/
  MksMatchTracker.Core/            Platform-independent logic (net9.0)
    Models/                        MatchRecord, DashboardStats, AppSettings, Stats API event DTOs
    Services/
      StatsApiConfig.cs            Reads TAStatsAPI.ini / DefaultStatsAPI.ini
      JsonObjectFramer.cs          Splits concatenated JSON objects from the TCP stream
      StatsEventParser.cs          Parses {"Event","Data"} envelopes
      StatsApiClient.cs            TCP client for 127.0.0.1:49123 with reconnect
      RocketLeagueProcessWatcher.cs  Detects whether Rocket League is running
      MatchTracker.cs              Event -> at most one match record per completed match
      MatchRepository.cs           SQLite storage (Microsoft.Data.Sqlite)
      StatsCalculator.cs           Wins, losses, win rate, current streak, best win streak
      SettingsService.cs           settings.json load/save
      StartupService.cs            HKCU Run key for "Start with Windows"
      PlaylistCatalog.cs           Playlist id -> name
      AppPaths.cs, AppLog.cs       Data paths and simple file log
  MksMatchTracker/                 WPF app (net9.0-windows)
    MainWindow.xaml(.cs)           Frameless window, dashboard / history / settings views
    OverlayWindow.xaml(.cs)        Optional always-on-top mini overlay window
    Themes/Theme.xaml              Colors, brushes, control styles
    TrayIconService.cs             System tray icon and menu (WinForms NotifyIcon)
    ConfirmDialog.xaml(.cs)        In-app confirmation dialog
    App.xaml(.cs), AppServices.cs  Startup wiring
    Assets/app.ico                 Application icon
tests/
  MksMatchTracker.Tests/           xUnit tests (95 tests)
  MksMatchTracker.UiSnapshot/      Renders the three views to PNG for visual checks
docs/
  IMPLEMENTATION_REPORT.md         Findings, decisions, verified vs unverified list
  preview-*.png                    UI previews
```

## How tracking works (short version)

1. The app watches for the Rocket League process and connects to the Stats API on `127.0.0.1:49123` (port from config), reconnecting automatically.
2. `UpdateState` / `MatchCreated` / `MatchInitialized` / `RoundStarted` events open an active match and track teams, scores, playlist and the local player.
3. The local player is identified from the game's view target (`Game.Target`), an optional local-player flag if the game provides one, or the previously remembered player id.
4. Only `MatchEnded` with a valid winner team (0 or 1) and an identified local player creates a record. No-contest (`WinnerTeamNum = -1`), replay playback, abandoned matches and matches without a known local player are skipped, never counted as losses.
5. Each record has a unique key (`guid:<MatchGuid>` for online/LAN matches, a per-session key for offline matches), so duplicates are rejected both in memory and by a UNIQUE constraint in SQLite.

See `docs/IMPLEMENTATION_REPORT.md` for the full list of what was verified against the API documentation and what remains unverified.
