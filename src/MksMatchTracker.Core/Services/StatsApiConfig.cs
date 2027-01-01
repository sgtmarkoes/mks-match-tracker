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
            int webPort = 49124;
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

                if (key.Equals("Port", StringComparison.OrdinalIgnoreCase))
                    int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out port);
                else if (key.Equals("WebPort", StringComparison.OrdinalIgnoreCase))
                {
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out webPort)) webPort = -1;
                }
                else if (key.Equals("PacketSendRate", StringComparison.OrdinalIgnoreCase))
                    float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out rate);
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

            if (port is < 1 or > 65535 || webPort is < 0 or > 65535 || port == webPort)
                return new StatsApiConfig(true, false, port, rate, path, "Check Port (1–65535) and WebPort (0–65535). They must differ.");
            bool enabled = float.IsFinite(rate) && rate > 0;
            return new StatsApiConfig(true, enabled, port, rate, path, null);
        }
        catch (Exception ex)
        {
            return new StatsApiConfig(true, false, DefaultPort, 0, path, ex.Message);
        }
    }
}
