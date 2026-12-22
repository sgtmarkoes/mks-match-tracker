using MksMatchTracker.Core.Models;

namespace MksMatchTracker.Core.Services;

/// <summary>
/// Turns raw Stats API events into at most one durable match record per completed match.
/// Only a valid MatchEnded winner and an identified local player produce a record.
/// </summary>
public sealed class MatchTracker
{
    private readonly MatchRepository _repository;
    private readonly SettingsService _settings;
    private readonly object _gate = new();
    private readonly HashSet<string> _handledKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _sessionId = Guid.NewGuid().ToString("N");

    private ActiveMatch? _active;
    private int _offlineCounter;
    private string _knownLocalPrimaryId;
    private DateTime _offlineCooldownUntilUtc = DateTime.MinValue;
    private TrackerStatus _status = TrackerStatus.Idle;
    private string _lastStatusSignature = TrackerStatus.Idle.ToString();

    public MatchTracker(MatchRepository repository, SettingsService settings)
    {
        _repository = repository;
        _settings = settings;
        _knownLocalPrimaryId = settings.Current.LocalPlayerPrimaryId?.Trim() ?? string.Empty;
    }

    public TrackerStatus Status
    {
        get
        {
            lock (_gate)
            {
                return _status;
            }
        }
    }

    public event Action<MatchRecord>? MatchRecorded;
    public event Action<string>? MatchSkipped;
    public event Action<TrackerStatus>? StatusChanged;

    public void HandleEvent(StatsEvent statsEvent)
    {
        switch (statsEvent.EventName)
        {
            case "UpdateState":
                HandleUpdateState(statsEvent.Deserialize<UpdateStateData>());
                break;
            case "MatchCreated":
                HandleMatchCreated(statsEvent.Deserialize<MatchEventData>());
                break;
            case "MatchInitialized":
            case "RoundStarted":
                HandleMatchLifecycle(statsEvent.Deserialize<MatchEventData>());
                break;
            case "MatchEnded":
                HandleMatchEnded(statsEvent.Deserialize<MatchEndedData>());
                break;
            case "MatchDestroyed":
                HandleMatchDestroyed(statsEvent.Deserialize<MatchEventData>());
                break;
            case "ReplayCreated":
                HandleReplayCreated(statsEvent.Deserialize<ReplayCreatedData>());
                break;
        }
    }

    private void HandleUpdateState(UpdateStateData? data)
    {
        if (data?.Game is null)
        {
            return;
        }

        string guid = NormalizeGuid(data.MatchGuid);
        List<PlayerData> players = data.Players ?? new List<PlayerData>();
        GameData game = data.Game;
        bool statusChanged = false;

        lock (_gate)
        {
            if (guid.Length > 0 && _handledKeys.Contains(KeyForGuid(guid)))
            {
                return;
            }

            if (_active?.IsReplaySession == true)
            {
                if (guid.Length > 0 && !string.Equals(guid, _active.MatchGuid, StringComparison.OrdinalIgnoreCase))
                {
                    _active = null;
                }
                else
                {
                    return;
                }
            }

            if (_active is null)
            {
                if (guid.Length > 0)
                {
                    _active = NewOnlineMatch(guid);
                }
                else if (DateTime.UtcNow < _offlineCooldownUntilUtc)
                {
                    return;
                }
                else if (HasTwoTeams(game) && players.Count > 0)
                {
                    _active = NewOfflineMatch();
                }
                else
                {
                    return;
                }
            }
            else if (guid.Length > 0)
            {
                if (_active.MatchGuid.Length == 0)
                {
                    string key = KeyForGuid(guid);
                    if (_handledKeys.Contains(key))
                    {
                        _active = null;
                        return;
                    }

                    _active.MatchGuid = guid;
                    _active.MatchKey = key;
                }
                else if (!string.Equals(_active.MatchGuid, guid, StringComparison.OrdinalIgnoreCase))
                {
                    _active = NewOnlineMatch(guid);
                }
            }
            else if (_active.MatchGuid.Length > 0)
            {
                // A guid-less update cannot belong to an active online/LAN match.
                return;
            }

            if (_handledKeys.Contains(_active.MatchKey))
            {
                _active = null;
                return;
            }

            if (game.PlaylistId is int playlistId && playlistId > 0)
            {
                _active.PlaylistId = playlistId;
                _active.PlaylistName = PlaylistCatalog.GetName(playlistId);
            }

            UpdateTeamScores(_active, game.Teams);

            bool inReplay = game.bReplay == true;
            if (_active.LocalPlayer is null)
            {
                if (!inReplay)
                {
                    IdentifyLocalPlayer(_active, players, game);
                }
            }
            else
            {
                RefreshLocalPlayer(_active, players);
            }

            _active.LastUpdateUtc = DateTime.UtcNow;
            statusChanged = UpdateStatusLocked();
        }

        if (statusChanged)
        {
            RaiseStatusChanged();
        }
    }

    private void HandleMatchCreated(MatchEventData? data)
    {
        string guid = NormalizeGuid(data?.MatchGuid);
        bool statusChanged;

        lock (_gate)
        {
            if (guid.Length > 0)
            {
                string key = KeyForGuid(guid);
                if (_handledKeys.Contains(key))
                {
                    return;
                }

                if (_active is null ||
                    _active.IsReplaySession ||
                    !string.Equals(_active.MatchGuid, guid, StringComparison.OrdinalIgnoreCase))
                {
                    _active = NewOnlineMatch(guid);
                }
            }
            else
            {
                if (_active is null || _active.IsReplaySession || _active.MatchGuid.Length > 0)
                {
                    _active = NewOfflineMatch();
                }
                else
                {
                    _offlineCooldownUntilUtc = DateTime.MinValue;
                }
            }

            _active.IsReplaySession = false;
            _active.LastUpdateUtc = DateTime.UtcNow;
            statusChanged = UpdateStatusLocked();
        }

        if (statusChanged)
        {
            RaiseStatusChanged();
        }
    }

    private void HandleMatchLifecycle(MatchEventData? data)
    {
        string guid = NormalizeGuid(data?.MatchGuid);
        bool statusChanged;

        lock (_gate)
        {
            if (guid.Length > 0)
            {
                string key = KeyForGuid(guid);
                if (_handledKeys.Contains(key))
                {
                    return;
                }

                if (_active is null || _active.IsReplaySession)
                {
                    _active = NewOnlineMatch(guid);
                }
                else if (_active.MatchGuid.Length == 0)
                {
                    _active.MatchGuid = guid;
                    _active.MatchKey = key;
                }
                else if (!string.Equals(_active.MatchGuid, guid, StringComparison.OrdinalIgnoreCase))
                {
                    _active = NewOnlineMatch(guid);
                }
            }
            else
            {
                if (_active is null || _active.IsReplaySession)
                {
                    _active = NewOfflineMatch();
                }
                else
                {
                    _offlineCooldownUntilUtc = DateTime.MinValue;
                }
            }

            _active.IsReplaySession = false;
            _active.LastUpdateUtc = DateTime.UtcNow;
            statusChanged = UpdateStatusLocked();
        }

        if (statusChanged)
        {
            RaiseStatusChanged();
        }
    }

    private void HandleMatchEnded(MatchEndedData? data)
    {
        MatchRecord? recorded;
        string? skipped;
        bool statusChanged;

        lock (_gate)
        {
            (recorded, skipped, statusChanged) = ProcessMatchEndedLocked(data);
        }

        if (recorded is not null)
        {
            RaiseMatchRecorded(recorded);
        }

        if (skipped is not null)
        {
            RaiseMatchSkipped(skipped);
        }

        if (statusChanged)
        {
            RaiseStatusChanged();
        }
    }

    private (MatchRecord? Recorded, string? Skipped, bool StatusChanged) ProcessMatchEndedLocked(MatchEndedData? data)
    {
        string guid = NormalizeGuid(data?.MatchGuid);

        if (_active?.IsReplaySession == true)
        {
            return (null, "MatchEnded ignored during replay playback.", false);
        }

        if (_active is null)
        {
            if (guid.Length > 0)
            {
                _handledKeys.Add(KeyForGuid(guid));
            }

            return (null, "MatchEnded ignored: no active tracked match.", false);
        }

        if (guid.Length > 0 &&
            _active.MatchGuid.Length > 0 &&
            !string.Equals(guid, _active.MatchGuid, StringComparison.OrdinalIgnoreCase))
        {
            return (null, "MatchEnded ignored: match id does not match the active match.", false);
        }

        if (guid.Length > 0 && _active.MatchGuid.Length == 0)
        {
            string key = KeyForGuid(guid);
            if (_handledKeys.Contains(key))
            {
                _active = null;
                return (null, "Duplicate MatchEnded ignored.", UpdateStatusLocked());
            }

            _active.MatchGuid = guid;
            _active.MatchKey = key;
        }

        string matchKey = _active.MatchKey;
        if (_handledKeys.Contains(matchKey))
        {
            _active = null;
            return (null, "Duplicate MatchEnded ignored.", UpdateStatusLocked());
        }

        _handledKeys.Add(matchKey);
        ActiveMatch active = _active;
        _active = null;

        if (active.MatchGuid.Length == 0 || matchKey.StartsWith("offline:", StringComparison.OrdinalIgnoreCase))
        {
            _offlineCooldownUntilUtc = DateTime.UtcNow.AddSeconds(10);
        }

        int? winnerTeamNum = data?.WinnerTeamNum;
        if (winnerTeamNum is not (0 or 1))
        {
            return (null, "Match skipped: no contest or uncertain winner.", UpdateStatusLocked());
        }

        LocalPlayerIdentity? local = active.LocalPlayer;
        if (local is null)
        {
            return (null, "Match skipped: local player was not identified.", UpdateStatusLocked());
        }

        MatchOutcome outcome = winnerTeamNum.Value == local.TeamNum ? MatchOutcome.Win : MatchOutcome.Loss;
        int? teamScore;
        int? opponentScore;
        if (local.TeamNum == 0)
        {
            teamScore = active.BlueScore;
            opponentScore = active.OrangeScore;
        }
        else
        {
            teamScore = active.OrangeScore;
            opponentScore = active.BlueScore;
        }

        DateTime now = DateTime.UtcNow;
        var record = new MatchRecord(
            Id: 0,
            MatchKey: matchKey,
            MatchGuid: active.MatchGuid.Length > 0 ? active.MatchGuid : null,
            PlayedAtUtc: now,
            Outcome: outcome,
            PlaylistId: active.PlaylistId,
            PlaylistName: active.PlaylistName,
            PlayerName: local.Name.Length > 0 ? local.Name : null,
            LocalTeam: local.TeamNum,
            OpponentTeam: 1 - local.TeamNum,
            WinnerTeamNum: winnerTeamNum.Value,
            TeamScore: teamScore,
            OpponentScore: opponentScore,
            IsCounted: true,
            CreatedAtUtc: now);

        try
        {
            if (_repository.TryInsert(record))
            {
                return (record, null, UpdateStatusLocked());
            }

            return (null, "Duplicate match ignored (already recorded).", UpdateStatusLocked());
        }
        catch (Exception ex)
        {
            return (null, $"Match could not be saved: {ex.Message}", UpdateStatusLocked());
        }
    }

    private void HandleMatchDestroyed(MatchEventData? data)
    {
        string guid = NormalizeGuid(data?.MatchGuid);
        bool statusChanged = false;

        lock (_gate)
        {
            _offlineCooldownUntilUtc = DateTime.MinValue;

            if (_active is null)
            {
                return;
            }

            if (guid.Length > 0 &&
                _active.MatchGuid.Length > 0 &&
                !string.Equals(guid, _active.MatchGuid, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _active = null;
            statusChanged = UpdateStatusLocked();
        }

        if (statusChanged)
        {
            RaiseStatusChanged();
        }
    }

    private void HandleReplayCreated(ReplayCreatedData? data)
    {
        string guid = NormalizeGuid(data?.MatchGuid);
        bool statusChanged;

        lock (_gate)
        {
            _offlineCooldownUntilUtc = DateTime.MinValue;
            _active = new ActiveMatch
            {
                MatchGuid = guid,
                MatchKey = guid.Length > 0 ? KeyForGuid(guid) : $"replay:{_sessionId}:{++_offlineCounter}",
                IsReplaySession = true,
                StartedAtUtc = DateTime.UtcNow,
                LastUpdateUtc = DateTime.UtcNow,
                PlaylistName = "Replay"
            };
            statusChanged = UpdateStatusLocked();
        }

        if (statusChanged)
        {
            RaiseStatusChanged();
        }
    }

    private void IdentifyLocalPlayer(ActiveMatch active, List<PlayerData> players, GameData game)
    {
        PlayerData? candidate = null;

        List<PlayerData> explicitCandidates = players
            .Where(p => IsValidTeam(p.TeamNum) && (p.bLocalPlayer == true || p.IsLocalPlayer == true))
            .ToList();

        if (explicitCandidates.Count == 1)
        {
            candidate = explicitCandidates[0];
        }
        else if (explicitCandidates.Count > 1)
        {
            PlayerData? target = ResolveTarget(players, game);
            candidate = target is not null && explicitCandidates.Contains(target)
                ? target
                : explicitCandidates[0];
        }

        if (candidate is null && _knownLocalPrimaryId.Length > 0)
        {
            candidate = players.FirstOrDefault(p =>
                IsValidTeam(p.TeamNum) &&
                string.Equals(p.PrimaryId?.Trim(), _knownLocalPrimaryId, StringComparison.OrdinalIgnoreCase));
        }

        candidate ??= ResolveTarget(players, game);
        if (candidate is null)
        {
            return;
        }

        active.LocalPlayer = new LocalPlayerIdentity
        {
            PrimaryId = candidate.PrimaryId?.Trim() ?? string.Empty,
            Name = candidate.Name?.Trim() ?? string.Empty,
            Shortcut = candidate.Shortcut ?? 0,
            TeamNum = candidate.TeamNum!.Value
        };

        if (active.LocalPlayer.PrimaryId.Length > 0)
        {
            RememberLocalPlayer(active.LocalPlayer.PrimaryId);
        }
    }

    private void RefreshLocalPlayer(ActiveMatch active, List<PlayerData> players)
    {
        LocalPlayerIdentity locked = active.LocalPlayer!;
        PlayerData? match = null;

        if (locked.PrimaryId.Length > 0)
        {
            match = players.FirstOrDefault(p =>
                IsValidTeam(p.TeamNum) &&
                string.Equals(p.PrimaryId?.Trim(), locked.PrimaryId, StringComparison.OrdinalIgnoreCase));
        }

        if (match is null && locked.Shortcut > 0)
        {
            match = players.FirstOrDefault(p =>
                IsValidTeam(p.TeamNum) &&
                p.Shortcut == locked.Shortcut &&
                string.Equals(p.Name?.Trim(), locked.Name, StringComparison.Ordinal));
        }

        if (match is null)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(match.Name))
        {
            locked.Name = match.Name.Trim();
        }

        if (match.Shortcut is int shortcut)
        {
            locked.Shortcut = shortcut;
        }

        if (locked.PrimaryId.Length == 0 && !string.IsNullOrWhiteSpace(match.PrimaryId))
        {
            locked.PrimaryId = match.PrimaryId.Trim();
            RememberLocalPlayer(locked.PrimaryId);
        }
    }

    private static PlayerData? ResolveTarget(List<PlayerData> players, GameData game)
    {
        if (game.bHasTarget != true || game.Target is null)
        {
            return null;
        }

        TargetData target = game.Target;
        int? shortcut = target.Shortcut;
        string name = target.Name?.Trim() ?? string.Empty;
        int? teamNum = target.TeamNum;

        if (shortcut is > 0)
        {
            PlayerData? byShortcut = players.FirstOrDefault(p =>
                IsValidTeam(p.TeamNum) &&
                p.Shortcut == shortcut &&
                (teamNum is not (0 or 1) || p.TeamNum == teamNum) &&
                (name.Length == 0 || string.Equals(p.Name?.Trim(), name, StringComparison.Ordinal)));
            if (byShortcut is not null)
            {
                return byShortcut;
            }

            byShortcut = players.FirstOrDefault(p => IsValidTeam(p.TeamNum) && p.Shortcut == shortcut);
            if (byShortcut is not null)
            {
                return byShortcut;
            }
        }

        if (name.Length > 0)
        {
            PlayerData? byName = players.FirstOrDefault(p =>
                IsValidTeam(p.TeamNum) &&
                string.Equals(p.Name?.Trim(), name, StringComparison.Ordinal) &&
                (teamNum is not (0 or 1) || p.TeamNum == teamNum));
            if (byName is not null)
            {
                return byName;
            }

            byName = players.FirstOrDefault(p =>
                IsValidTeam(p.TeamNum) &&
                string.Equals(p.Name?.Trim(), name, StringComparison.Ordinal));
            if (byName is not null)
            {
                return byName;
            }
        }

        return null;
    }

    private void RememberLocalPlayer(string primaryId)
    {
        if (string.Equals(_knownLocalPrimaryId, primaryId, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _knownLocalPrimaryId = primaryId;
        _settings.Update(settings => settings.LocalPlayerPrimaryId = primaryId);
    }

    private static void UpdateTeamScores(ActiveMatch active, List<TeamData>? teams)
    {
        if (teams is null)
        {
            return;
        }

        for (int i = 0; i < teams.Count; i++)
        {
            TeamData team = teams[i];
            int teamNum = team.TeamNum ?? i;
            if (team.Score is not int score)
            {
                continue;
            }

            if (teamNum == 0)
            {
                active.BlueScore = score;
            }
            else if (teamNum == 1)
            {
                active.OrangeScore = score;
            }
        }
    }

    private static bool HasTwoTeams(GameData game)
    {
        if (game.Teams is null)
        {
            return false;
        }

        bool blue = false;
        bool orange = false;
        for (int i = 0; i < game.Teams.Count; i++)
        {
            int teamNum = game.Teams[i].TeamNum ?? i;
            if (teamNum == 0)
            {
                blue = true;
            }
            else if (teamNum == 1)
            {
                orange = true;
            }
        }

        return blue && orange;
    }

    private static bool IsValidTeam(int? teamNum) => teamNum is 0 or 1;

    private ActiveMatch NewOnlineMatch(string guid) => new()
    {
        MatchGuid = guid,
        MatchKey = KeyForGuid(guid),
        StartedAtUtc = DateTime.UtcNow,
        LastUpdateUtc = DateTime.UtcNow,
        PlaylistName = "Unknown"
    };

    private ActiveMatch NewOfflineMatch()
    {
        _offlineCooldownUntilUtc = DateTime.MinValue;
        return new ActiveMatch
        {
            MatchGuid = string.Empty,
            MatchKey = $"offline:{_sessionId}:{++_offlineCounter}",
            StartedAtUtc = DateTime.UtcNow,
            LastUpdateUtc = DateTime.UtcNow,
            PlaylistName = "Unknown"
        };
    }

    private bool UpdateStatusLocked()
    {
        TrackerStatus next;

        if (_active is null)
        {
            next = TrackerStatus.Idle;
        }
        else if (_active.IsReplaySession)
        {
            next = new TrackerStatus(
                IsMatchActive: false,
                IsReplaySession: true,
                PlaylistName: "Replay",
                LocalScore: null,
                OpponentScore: null,
                LocalPlayerName: null,
                MatchGuid: _active.MatchGuid.Length > 0 ? _active.MatchGuid : null);
        }
        else
        {
            int? localScore = null;
            int? opponentScore = null;
            if (_active.LocalPlayer is not null)
            {
                if (_active.LocalPlayer.TeamNum == 0)
                {
                    localScore = _active.BlueScore;
                    opponentScore = _active.OrangeScore;
                }
                else
                {
                    localScore = _active.OrangeScore;
                    opponentScore = _active.BlueScore;
                }
            }

            next = new TrackerStatus(
                IsMatchActive: true,
                IsReplaySession: false,
                PlaylistName: _active.PlaylistName,
                LocalScore: localScore,
                OpponentScore: opponentScore,
                LocalPlayerName: _active.LocalPlayer?.Name,
                MatchGuid: _active.MatchGuid.Length > 0 ? _active.MatchGuid : null);
        }

        string signature = next.ToString();
        if (signature == _lastStatusSignature)
        {
            return false;
        }

        _lastStatusSignature = signature;
        _status = next;
        return true;
    }

    private static string NormalizeGuid(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        string trimmed = raw.Trim();
        bool allZero = true;
        foreach (char c in trimmed)
        {
            if (c != '0')
            {
                allZero = false;
                break;
            }
        }

        return allZero ? string.Empty : trimmed.ToUpperInvariant();
    }

    private static string KeyForGuid(string guid) => "guid:" + guid.ToUpperInvariant();

    private void RaiseStatusChanged()
    {
        try
        {
            StatusChanged?.Invoke(Status);
        }
        catch
        {
            // Listener failures must not interrupt tracking.
        }
    }

    private void RaiseMatchRecorded(MatchRecord record)
    {
        try
        {
            MatchRecorded?.Invoke(record);
        }
        catch
        {
            // Listener failures must not interrupt tracking.
        }
    }

    private void RaiseMatchSkipped(string reason)
    {
        try
        {
            MatchSkipped?.Invoke(reason);
        }
        catch
        {
            // Listener failures must not interrupt tracking.
        }
    }

    private sealed class ActiveMatch
    {
        public string MatchGuid = string.Empty;
        public string MatchKey = string.Empty;
        public DateTime StartedAtUtc;
        public DateTime LastUpdateUtc;
        public int? PlaylistId;
        public string PlaylistName = "Unknown";
        public int? BlueScore;
        public int? OrangeScore;
        public LocalPlayerIdentity? LocalPlayer;
        public bool IsReplaySession;
    }

    private sealed class LocalPlayerIdentity
    {
        public string PrimaryId = string.Empty;
        public string Name = string.Empty;
        public int Shortcut;
        public int TeamNum;
    }
}
