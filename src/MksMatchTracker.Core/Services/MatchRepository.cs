using System.Globalization;
using Microsoft.Data.Sqlite;
using MksMatchTracker.Core.Models;

namespace MksMatchTracker.Core.Services;

public sealed class MatchRepository
{
    private const string SchemaSql = """
        CREATE TABLE IF NOT EXISTS Matches (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            MatchKey TEXT NOT NULL UNIQUE,
            MatchGuid TEXT NULL,
            PlayedAtUtc TEXT NOT NULL,
            Result TEXT NOT NULL CHECK (Result IN ('Win', 'Loss')),
            PlaylistId INTEGER NULL,
            PlaylistName TEXT NOT NULL,
            PlayerName TEXT NULL,
            LocalTeam INTEGER NOT NULL,
            OpponentTeam INTEGER NOT NULL,
            WinnerTeamNum INTEGER NOT NULL,
            TeamScore INTEGER NULL,
            OpponentScore INTEGER NULL,
            IsCounted INTEGER NOT NULL DEFAULT 1,
            CreatedAtUtc TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS IX_Matches_PlayedAtUtc ON Matches (PlayedAtUtc DESC);
        CREATE INDEX IF NOT EXISTS IX_Matches_IsCounted ON Matches (IsCounted);
        PRAGMA user_version = 1;
        """;

    private readonly object _gate = new();
    private readonly string _databasePath;
    private readonly string _connectionString;

    public MatchRepository(string databasePath)
    {
        _databasePath = databasePath;
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Private
        }.ToString();
    }

    public string DatabasePath => _databasePath;

    public void Initialize()
    {
        lock (_gate)
        {
            string? directory = Path.GetDirectoryName(_databasePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            using SqliteConnection connection = OpenConnection();
            using (SqliteCommand pragma = connection.CreateCommand())
            {
                pragma.CommandText = "PRAGMA journal_mode=WAL;";
                pragma.ExecuteScalar();
            }

            using SqliteCommand schema = connection.CreateCommand();
            schema.CommandText = SchemaSql;
            schema.ExecuteNonQuery();
        }
    }

    public bool TryInsert(MatchRecord record)
    {
        lock (_gate)
        {
            using SqliteConnection connection = OpenConnection();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = """
                INSERT OR IGNORE INTO Matches (
                    MatchKey, MatchGuid, PlayedAtUtc, Result, PlaylistId, PlaylistName,
                    PlayerName, LocalTeam, OpponentTeam, WinnerTeamNum, TeamScore,
                    OpponentScore, IsCounted, CreatedAtUtc)
                VALUES (
                    $matchKey, $matchGuid, $playedAtUtc, $result, $playlistId, $playlistName,
                    $playerName, $localTeam, $opponentTeam, $winnerTeamNum, $teamScore,
                    $opponentScore, $isCounted, $createdAtUtc);
                """;

            command.Parameters.AddWithValue("$matchKey", record.MatchKey);
            command.Parameters.AddWithValue("$matchGuid", (object?)record.MatchGuid ?? DBNull.Value);
            command.Parameters.AddWithValue("$playedAtUtc", ToIso(record.PlayedAtUtc));
            command.Parameters.AddWithValue("$result", record.Outcome == MatchOutcome.Win ? "Win" : "Loss");
            command.Parameters.AddWithValue("$playlistId", (object?)record.PlaylistId ?? DBNull.Value);
            command.Parameters.AddWithValue("$playlistName", record.PlaylistName);
            command.Parameters.AddWithValue("$playerName", (object?)record.PlayerName ?? DBNull.Value);
            command.Parameters.AddWithValue("$localTeam", record.LocalTeam);
            command.Parameters.AddWithValue("$opponentTeam", record.OpponentTeam);
            command.Parameters.AddWithValue("$winnerTeamNum", record.WinnerTeamNum);
            command.Parameters.AddWithValue("$teamScore", (object?)record.TeamScore ?? DBNull.Value);
            command.Parameters.AddWithValue("$opponentScore", (object?)record.OpponentScore ?? DBNull.Value);
            command.Parameters.AddWithValue("$isCounted", record.IsCounted ? 1 : 0);
            command.Parameters.AddWithValue("$createdAtUtc", ToIso(record.CreatedAtUtc));

            return command.ExecuteNonQuery() > 0;
        }
    }

    public IReadOnlyList<MatchRecord> GetMatches()
    {
        lock (_gate)
        {
            using SqliteConnection connection = OpenConnection();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = """
                SELECT Id, MatchKey, MatchGuid, PlayedAtUtc, Result, PlaylistId, PlaylistName,
                       PlayerName, LocalTeam, OpponentTeam, WinnerTeamNum, TeamScore,
                       OpponentScore, IsCounted, CreatedAtUtc
                FROM Matches
                ORDER BY PlayedAtUtc DESC, Id DESC;
                """;

            var matches = new List<MatchRecord>();
            using SqliteDataReader reader = command.ExecuteReader();
            while (reader.Read())
            {
                matches.Add(new MatchRecord(
                    Id: reader.GetInt64(0),
                    MatchKey: reader.GetString(1),
                    MatchGuid: reader.IsDBNull(2) ? null : reader.GetString(2),
                    PlayedAtUtc: ParseUtc(reader.GetString(3)),
                    Outcome: reader.GetString(4).Equals("Win", StringComparison.OrdinalIgnoreCase)
                        ? MatchOutcome.Win
                        : MatchOutcome.Loss,
                    PlaylistId: reader.IsDBNull(5) ? null : reader.GetInt32(5),
                    PlaylistName: reader.GetString(6),
                    PlayerName: reader.IsDBNull(7) ? null : reader.GetString(7),
                    LocalTeam: reader.GetInt32(8),
                    OpponentTeam: reader.GetInt32(9),
                    WinnerTeamNum: reader.GetInt32(10),
                    TeamScore: reader.IsDBNull(11) ? null : reader.GetInt32(11),
                    OpponentScore: reader.IsDBNull(12) ? null : reader.GetInt32(12),
                    IsCounted: reader.GetInt32(13) != 0,
                    CreatedAtUtc: ParseUtc(reader.GetString(14))));
            }

            return matches;
        }
    }

    public IReadOnlyList<MatchOutcome> GetCountedOutcomes()
    {
        lock (_gate)
        {
            using SqliteConnection connection = OpenConnection();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = """
                SELECT Result
                FROM Matches
                WHERE IsCounted = 1
                ORDER BY PlayedAtUtc ASC, Id ASC;
                """;

            var outcomes = new List<MatchOutcome>();
            using SqliteDataReader reader = command.ExecuteReader();
            while (reader.Read())
            {
                outcomes.Add(reader.GetString(0).Equals("Win", StringComparison.OrdinalIgnoreCase)
                    ? MatchOutcome.Win
                    : MatchOutcome.Loss);
            }

            return outcomes;
        }
    }

    public int ClearHistory()
    {
        lock (_gate)
        {
            using SqliteConnection connection = OpenConnection();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "DELETE FROM Matches;";
            return command.ExecuteNonQuery();
        }
    }

    public int ResetStatistics()
    {
        lock (_gate)
        {
            using SqliteConnection connection = OpenConnection();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "UPDATE Matches SET IsCounted = 0 WHERE IsCounted = 1;";
            return command.ExecuteNonQuery();
        }
    }

    private SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using SqliteCommand pragma = connection.CreateCommand();
        pragma.CommandText = "PRAGMA busy_timeout=5000;";
        pragma.ExecuteNonQuery();
        return connection;
    }

    private static string ToIso(DateTime value)
    {
        DateTime utc = value.Kind == DateTimeKind.Utc ? value : value.ToUniversalTime();
        return utc.ToString("O", CultureInfo.InvariantCulture);
    }

    private static DateTime ParseUtc(string value)
    {
        DateTime parsed = DateTime.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        return parsed.Kind == DateTimeKind.Utc ? parsed : parsed.ToUniversalTime();
    }
}
