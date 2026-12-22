# MKS Match Tracker — Implementation Report

Date: 2026-12-22
Scope: Stage 1 (technical prototype) and Stage 2 (initial application) as requested.

## 1. Summary

MKS Match Tracker is a C# / .NET 9 WPF desktop app that connects to the local Rocket League Stats API over TCP, follows match events, and records one SQLite row per completed match. It shows wins, losses, win rate, current streak and best winning streak, plus a match history view and a settings view. It runs in the background with an optional tray icon and optional start with Windows.

Status of verification:

- **Verified in this environment:** the Stats API config on this PC, the TCP connection/framing/parsing logic (against a local mock server), the tracking rules, SQLite persistence, statistics, settings, the build, the test suite (95/95 passing), that the published executable starts and logs correctly, and the mini overlay on a real desktop (shown above a full-screen window and above a live Rocket League window, dragged, resized, hidden when another app is focused, and restored after a restart).
- **Not verified:** a live Rocket League session with real in-game event payloads observed while building (the tracker was later confirmed working by the user's own recorded matches), and the overlay hiding when the game closes. Details in section 7.

## 2. Stage 1 — Stats API findings

Sources: the official Rocket League Stats API documentation (https://www.rocketleague.com/developer/stats-api), the local Rocket League config files, and community references for playlist ids.

### Verified

| Item | Finding |
| --- | --- |
| Connection method | Local TCP stream on `127.0.0.1:49123` (config key `Port`). A WebSocket endpoint on `49124` (`WebPort`) also exists; the app uses TCP only. |
| Config file | `%USERPROFILE%\Documents\My Games\Rocket League\TAGame\Config\TAStatsAPI.ini`, section `[TAGame.MatchStatsExporter_TA]`, keys `Port`, `WebPort`, `PacketSendRate`. `PacketSendRate > 0` enables the API (max 120). Game restart needed after editing. |
| Config on this PC | `TAStatsAPI.ini` exists with `Port=49123`, `WebPort=49124`, `PacketSendRate=1`. `DefaultStatsAPI.ini` in the game install has the same defaults. |
| Message format | JSON envelopes `{"Event":"...","Data":{...}}`. `Data` can be a JSON object or a JSON-encoded string. Messages are concatenated on the TCP stream, so the app frames them by brace depth (respecting strings/escapes) before parsing. |
| Events | `UpdateState`, `MatchCreated`, `MatchInitialized`, `RoundStarted`, `MatchEnded`, `MatchDestroyed`, `ReplayCreated`. |
| State contents | `UpdateState` carries `Players` (with `PrimaryId`, `Name`, `Shortcut`, `TeamNum`), `Game.Teams` (with `TeamNum`, `Score`), `Game.PlaylistId`, `Game.Target`, `Game.bHasTarget`, `Game.bReplay`, and `MatchGuid`. |
| Match result | `MatchEnded.WinnerTeamNum` gives the winning team (0 = blue, 1 = orange). Since v2.76 a value of `-1` means no contest. |
| Match id | `MatchGuid` is only populated for online/LAN matches; offline/local matches have an empty or all-zero guid. |
| Playlist | `Game.PlaylistId` is available in `UpdateState`; names are mapped from a static table. |

### Not verified (documented limitations, no workaround invented)

1. **Live event payloads.** No Rocket League session was run, so the exact field names, nesting and timing of real events were not observed. The parser is written defensively (case-insensitive property lookup, numeric values accepted as strings, unknown fields ignored, malformed messages skipped without stopping the client), but the first real session is the true test.
2. **Local player identification.** The documentation describes `Game.Target` as the current view target, which is normally the local player, and there is no documented explicit "this is me" flag. The app:
   - prefers an undocumented `bLocalPlayer` / `IsLocalPlayer` player flag if the game sends one (only when exactly one player has it, or it agrees with the target),
   - otherwise uses the remembered `PrimaryId` from earlier matches (stored in `settings.json`),
   - otherwise uses `Game.Target` matched to a player by `Shortcut`, `Name` and `TeamNum`.
   Once a match's local player is locked, later target changes (for example spectating) do not switch it. If no local player can be identified, the match is skipped rather than guessed.
3. **Playlist names.** Ids 1–4, 6, 10, 11, 13, 15–23, 25–30 and 34 come from community-maintained tables (BakkesMod / rlapi enums). Ids 12 ("Ranked Solo Standard"), 24 ("LAN Match") and 26 ("FaceIt") are included for completeness but were not confirmed against an authoritative source, and some names for ids 15–30 differ between community sources. Unknown ids are shown as `Playlist <id>`.
4. **Offline / private matches.** Because `MatchGuid` is empty for offline matches, the app keys them per session (`offline:<session>:<n>`). Duplicate protection for offline matches therefore relies on the in-memory handled-key set and a 10-second cooldown after a recorded offline match, not on a game-provided id. If `MatchEnded` is not sent for offline matches, they will not be recorded.
5. **Rocket League executable name.** The process watcher matches processes named `RocketLeague` (case-insensitive). The game install on this PC is at `C:\Program Files (x86)\Steam\steamapps\common\rocketleague`, but the executable file itself was not located/run, so the process name was not confirmed against a running game.
6. **Spectating / replay behaviour.** `ReplayCreated` and `Game.bReplay` are treated as replay playback and never recorded. Whether the game also emits `MatchEnded` during replay playback or when spectating another player's match could not be verified; the tracker ignores `MatchEnded` while in a replay session and skips matches where the local player is not identified.

## 3. Architecture and dependency decisions

| Decision | Reason |
| --- | --- |
| C# / .NET 9, WPF for the UI | Native Windows, no runtime to bundle for a framework-dependent build, full control over the frameless window and styling. |
| `Microsoft.Data.Sqlite` 9.0.0 (Core only) | The single third-party runtime dependency. Official Microsoft ADO.NET provider for SQLite; brings SQLitePCLRaw + `e_sqlite3.dll`. No ORM, no EF Core. |
| WinForms `NotifyIcon` for the tray | Reuses the WinForms assembly already part of the Windows Desktop runtime; avoids a third-party tray library. Only `TrayIconService` uses it. |
| xUnit for tests | Test-only dependency, not shipped. |
| TCP only (no WebSocket) | The TCP stream carries the same events and needs no extra client library. |
| Core library separate from the WPF app | All tracking, parsing, storage and settings logic is testable without a UI. |
| No BakkesMod, no cloud, no accounts | As required. |
| Settings in `settings.json`, data in SQLite | Settings are tiny and human-readable; matches live in SQLite with a UNIQUE key. |

## 4. Tracking rules (how uncertain matches are handled)

A record is written only when **all** of these hold:

- A match is active (opened by `UpdateState`, `MatchCreated`, `MatchInitialized` or `RoundStarted`).
- `MatchEnded` arrives for that match, with `WinnerTeamNum` equal to 0 or 1.
- The local player was identified with a valid team (0 or 1).
- The match key has not been recorded before.

Skipped and never counted as a loss:

- `WinnerTeamNum` missing, `-1` (no contest) or any value other than 0/1.
- `MatchEnded` with no active match, or for a different `MatchGuid` than the active match.
- Replay playback (`ReplayCreated`, `Game.bReplay`).
- Matches where the local player could not be identified.
- Duplicate `MatchEnded` for the same match (in-memory set + SQLite UNIQUE constraint on `MatchKey`).
- Matches abandoned without `MatchEnded` (for example quitting to the menu) — `MatchDestroyed` simply clears the active match.

Win/loss is `WinnerTeamNum == localPlayer.TeamNum`. Scores are stored from the local player's perspective when team scores were seen.

## 5. SQLite schema

```sql
CREATE TABLE IF NOT EXISTS Matches (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    MatchKey TEXT NOT NULL UNIQUE,
    MatchGuid TEXT NULL,
    PlayedAtUtc TEXT NOT NULL,
    Outcome TEXT NOT NULL CHECK (Outcome IN ('Win','Loss')),
    PlaylistId INTEGER NULL,
    PlaylistName TEXT NULL,
    PlayerName TEXT NULL,
    LocalTeam INTEGER NULL,
    OpponentTeam INTEGER NULL,
    WinnerTeamNum INTEGER NULL,
    TeamScore INTEGER NULL,
    OpponentScore INTEGER NULL,
    IsCounted INTEGER NOT NULL DEFAULT 1,
    CreatedAtUtc TEXT NOT NULL
);
```

- `MatchKey` UNIQUE prevents duplicate records at the database level.
- `IsCounted` lets "Reset all statistics" zero the stats while keeping history visible: existing rows are set to `IsCounted = 0`, new matches count again.
- "Clear match history" deletes all rows, which also resets all statistics.
- Database file: `%LocalAppData%\MKSMatchTracker\matches.db` (WAL journal mode).

## 6. Application

- **Window:** frameless WPF window with a custom title bar (app icon, title, settings shortcut, minimize, maximize/restore, close), drag to move, double-click title bar to maximize, Escape returns to the dashboard. No OS borders, dark charcoal background, thin separators, green for wins, red for losses, no gradients or animations.
- **Sizes:** Compact 400×580, Default 500×680, Large 620×800 (clamped to the work area). Text sizes Small / Normal / Large scale the font resources.
- **Dashboard:** a win-rate hero card (large percentage, flat green/red proportion bar, colour-coded "N wins · M losses" line), then two colour-coded tiles side by side: **WINS** (green tint/border, green number) and **LOSSES** (red tint/border, red number), then two streak tiles: **CURRENT WIN/LOSS STREAK** (tile tinted green or red to match the streak, label switches between win and loss, "N wins/losses in a row" detail; neutral with "No matches yet" when empty) and **BEST WIN STREAK** (green tint, "N wins in a row"). Below them a "Last match" row with a tinted WIN/LOSS badge. The header has a small **Reset stats** button (same confirmation and behaviour as Reset all statistics in Settings) and the Match history button. The status strip shows "Rocket League running · Establishing connection..." on the left and "Connecting..." on the right while Rocket League is running but the API is not connected yet; the right side reads "Connected", "Disconnected" or "Disabled" otherwise, and the left switches to "Rocket League running · Waiting for a match" once connected.
- **History:** secondary view listing recorded matches newest first (result, playlist, score, date/time), with a back button. It does not dominate the main interface.
- **Settings:** text size, window size, start with Windows (HKCU `Run` key), minimize to system tray, clear match history (confirmation dialog), reset all statistics (confirmation dialog), and a connection section showing the Stats API port, config path, whether the API is enabled, and the database path. When the Stats API is not enabled, an **Enable Stats API** button (also offered as an "Enable" hint on the dashboard) asks for confirmation and then sets `PacketSendRate=1` in `TAStatsAPI.ini` (creating the file/section with defaults if missing, keeping all other lines); Rocket League must then be restarted. The user can still edit the file manually instead.
- **Updates:** on startup the app asks GitHub Releases for the latest release (skipped until `UpdateConfig.GitHubOwner`/`GitHubRepo` are filled in). If the release tag is newer than the app version, the dashboard shows an "Update available: vX.Y.Z" banner with a Download button that opens the release asset (zip) or release page in the browser; Settings → About shows the current version, a "Check for updates" button and the result. The check never downloads or replaces files itself, and failures are silent unless triggered manually. URLs are only opened when they are HTTPS GitHub hosts.
- **Tray:** when "Minimize to system tray" is on, minimizing hides the window to a tray icon with Open / Exit. Closing the window with the X always exits the app.
- **Mini overlay (optional, off by default):** Settings → OVERLAY has an ON/OFF toggle, an opacity slider (30%–100%), **Size** presets (Small 220×56, Medium 300×76, Large 460×120) and a **Reset position** button. When enabled, a small transparent always-on-top window (`OverlayWindow`) shows WINS, LOSSES, WIN RATE and the current STREAK in the same dark charcoal style, with green wins and red losses. It is dragged with the left mouse button, resized with a corner grip (200–800 × 56–400 DIP), and its position, size and opacity are stored in `settings.json` and restored on the next start. The layout is responsive: a single row of four stats when the window is wide (aspect ratio ≥ 3.0), a 2×2 grid when it is taller than wide, with fonts, padding and separators scaled from the window size instead of a stretched Viewbox. It is a plain WPF window with `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE` so it stays out of Alt+Tab and does not steal focus from the game; it never touches the Rocket League process (no injection, no memory reading, no hooks). A 400 ms timer (`MainWindow.SyncOverlayToGame`) shows the overlay only while Rocket League is running and its window is in the foreground (or the MKS window is, so settings can be previewed), clamps it inside the Rocket League window bounds, re-asserts topmost (`SetWindowPos(HWND_TOPMOST)`), and hides it when another app is in front or the game is closed. Window bounds and foreground state come from read-only Win32 queries (`RocketLeagueWindow`: `GetWindowRect`, `GetForegroundWindow`, `GetAncestor`, `IsIconic`, `GetDpiForWindow`). **Exclusive fullscreen:** Rocket League's "Fullscreen" mode is exclusive fullscreen (Windows reports `QUNS_RUNNING_D3D_FULL_SCREEN` via `SHQueryUserNotificationState`), which bypasses the desktop compositor, so no normal window can be drawn over it. `RocketLeagueWindow.IsExclusiveFullscreen()` detects this; the overlay is hidden and a one-time notice (dashboard + Settings + log) tells the user to switch Rocket League to Borderless mode. Statistics are pushed to it from the same `RefreshAll` path as the dashboard, so it updates as soon as a match is recorded.
- **Background behaviour:** the app starts tracking as soon as the window loads; it polls for the Rocket League process every 2 seconds and retries the Stats API connection every 2 seconds while no connection is open.

Previews: `docs/preview-dashboard.png`, `docs/preview-history.png`, `docs/preview-settings.png`, `docs/preview-overlay.png` (rendered from the real WPF views with sample data by `tests/MksMatchTracker.UiSnapshot`).

## 7. Verification performed

| Check | Result |
| --- | --- |
| `dotnet build MksMatchTracker.sln -c Release` | Succeeded, 0 warnings, 0 errors. |
| `dotnet test tests/MksMatchTracker.Tests` | 95 passed, 0 failed. |
| Test coverage | JSON framing (split, concatenated, braces in strings, noise), event parsing (object and string `Data`, malformed input), Stats API client against a loopback TCP server (fragmented and concatenated messages, reconnect, malformed message recovery), config loading (enabled, disabled, missing file/section), playlist mapping, SQLite repository (insert, duplicate key, ordering, persistence across reopen, clear history, reset statistics), stats calculator (win rate, current win/loss streak, best streak, empty), match tracker (win/loss for both teams, playlist and score, target-based local player, remembered PrimaryId, target change mid-match, missing local player, missing winner, no contest, incomplete match, replay, duplicate `MatchEnded`, offline match, post-match updates), settings persistence and corrupt-file fallback, overlay settings defaults, clamping and clone. |
| UI previews | Rendered and inspected: dashboard, history and settings views show the expected stats, colors, selected options and full settings panel; the overlay preview shows the four statistics in the MKS style. |
| Mini overlay on a real desktop | Launched the Release build with the overlay enabled: the window appeared topmost above a full-screen video at the default top-right position with the real database stats (5 wins, 9 losses, 35.7%, L 3) at 90% opacity. Simulated mouse drag moved it to a new position and `settings.json` recorded `OverlayLeft`/`OverlayTop`; dragging the corner grip resized it and clamped at the minimum, saved as `OverlayWidth`/`OverlayHeight`. After killing and relaunching the app the overlay came back at the saved position and size. Screenshots inspected at default and minimum size. |
| Mini overlay over Rocket League | Verified with a live Rocket League window (1920×1080, borderless): the overlay appeared topmost over the game with the real database stats (5 wins, 9 losses, 35.7%, L 3) and stayed inside the game window. Focusing another app hid the overlay; focusing Rocket League again brought it back. Screenshot inspected. |
| Exclusive fullscreen detection | With Rocket League switched to its "Fullscreen" mode, `SHQueryUserNotificationState` returned `QUNS_RUNNING_D3D_FULL_SCREEN` (3) while the game was focused (it returns 2/5 in borderless), the overlay was hidden, and the log recorded the notice telling the user to use Borderless. The overlay cannot be drawn over exclusive fullscreen by any normal window; Borderless is the supported mode. |
| Overlay layouts | Rendered and inspected: wide default (300×76), large (460×120) and compact 2×2 (260×150) previews in `docs/preview-overlay*.png`; the settings preview with the overlay enabled shows the toggle, opacity slider and Size presets. |
| Overlay when Rocket League closes | Not separately observed (the game was left running); the same hide path is used when the foreground check fails. |
| Published build | `dotnet publish -c Release -r win-x64 --self-contained false -o dist` produced `dist\MksMatchTracker.exe`. Launched it: process started, created `%LocalAppData%\MKSMatchTracker\matches.db` and `app.log`; the log recorded `Starting. Stats API port 49123, config found=True, enabled=True.` and a connection attempt that was refused because Rocket League was not running (expected). Process was then terminated. |
| Live Rocket League session | **Not performed** — Rocket League was not running. |

## 8. What remains unverified / next step for the user

1. Start Rocket League with `PacketSendRate=1` and play one online match; confirm the dashboard shows the match and the History view lists it with the right playlist and score.
2. Confirm the local player is identified correctly in your usual playlists (the app remembers your `PrimaryId` after the first match).
3. Confirm offline/private matches behave as expected (see limitation 4).
4. Check the playlist names shown for the modes you play (see limitation 3).
5. The mini overlay was confirmed visible above a live Rocket League window in borderless mode. Exclusive full-screen mode can hide any normal window; use borderless/windowed mode if the overlay is not visible.

If a live match is not recorded, `%LocalAppData%\MKSMatchTracker\app.log` records connection state and skipped-match reasons (for example "local player was not identified" or "no contest or uncertain winner").
