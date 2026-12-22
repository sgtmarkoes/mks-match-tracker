using System.Globalization;

namespace MksMatchTracker.Core.Services;

public sealed record StatsApiConfig(
    bool Found,
    bool Enabled,
    int Port,
    float PacketSendRate,
    string ConfigPath,
    string? Error)
{
    public const int DefaultPort = 49123;

    public static StatsApiConfig LoadDefault()
    {
        string configDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "My Games",
            "Rocket League",
            "TAGame",
            "Config");

        string userConfig = Path.Combine(configDirectory, "TAStatsAPI.ini");
        if (File.Exists(userConfig))
        {
            return LoadFromFile(userConfig);
        }

        string defaultConfig = Path.Combine(configDirectory, "DefaultStatsAPI.ini");
        if (File.Exists(defaultConfig))
        {
            return LoadFromFile(defaultConfig);
        }

        return new StatsApiConfig(
            Found: false,
            Enabled: false,
            Port: DefaultPort,
            PacketSendRate: 0,
            ConfigPath: userConfig,
            Error: "TAStatsAPI.ini was not found.");
    }

    public static StatsApiConfig LoadFromFile(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return new StatsApiConfig(false, false, DefaultPort, 0, path, "Stats API config file was not found.");
            }

            bool inSection = false;
            bool sectionFound = false;
            int port = DefaultPort;
            float rate = 0;

            foreach (string rawLine in File.ReadLines(path))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('#'))
                {
                    continue;
                }

                if (line.StartsWith('[') && line.EndsWith(']'))
                {
                    inSection = line.Equals("[TAGame.MatchStatsExporter_TA]", StringComparison.OrdinalIgnoreCase);
                    if (inSection)
                    {
                        sectionFound = true;
                    }

                    continue;
                }

                if (!inSection)
                {
                    continue;
                }

                int equals = line.IndexOf('=');
                if (equals <= 0)
                {
                    continue;
                }

                string key = line[..equals].Trim();
                string value = line[(equals + 1)..].Trim();

                if (key.Equals("Port", StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedPort))
                {
                    port = parsedPort;
                }
                else if (key.Equals("PacketSendRate", StringComparison.OrdinalIgnoreCase) &&
                         float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedRate))
                {
                    rate = parsedRate;
                }
            }

            if (!sectionFound)
            {
                return new StatsApiConfig(
                    Found: true,
                    Enabled: false,
                    Port: port,
                    PacketSendRate: 0,
                    ConfigPath: path,
                    Error: "[TAGame.MatchStatsExporter_TA] section was not found.");
            }

            bool enabled = rate > 0 && port > 0;
            return new StatsApiConfig(true, enabled, port, rate, path, null);
        }
        catch (Exception ex)
        {
            return new StatsApiConfig(true, false, DefaultPort, 0, path, ex.Message);
        }
    }
}
