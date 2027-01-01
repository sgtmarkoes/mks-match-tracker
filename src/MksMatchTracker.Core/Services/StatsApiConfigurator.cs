using System.Text;

namespace MksMatchTracker.Core.Services;

/// <summary>
/// Makes the minimal edit needed to enable the Rocket League Stats API in TAStatsAPI.ini.
/// Only PacketSendRate is changed (and the section/keys are added when missing); all other content is preserved.
/// </summary>
public static class StatsApiConfigurator
{
    public const string SectionName = "[TAGame.MatchStatsExporter_TA]";

    public static StatsApiConfig Enable(string configPath)
    {
        string? directory = Path.GetDirectoryName(configPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string newline = "\r\n";
        var lines = new List<string>();

        if (File.Exists(configPath))
        {
            string text = File.ReadAllText(configPath);
            if (text.Contains("\r\n", StringComparison.Ordinal))
            {
                newline = "\r\n";
            }
            else if (text.Contains('\n'))
            {
                newline = "\n";
            }

            using var reader = new StringReader(text);
            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                lines.Add(line);
            }
        }

        int sectionStart = -1;
        for (int i = 0; i < lines.Count; i++)
        {
            string trimmed = lines[i].Trim();
            if (trimmed.StartsWith('[') && trimmed.EndsWith(']') &&
                trimmed.Equals(SectionName, StringComparison.OrdinalIgnoreCase))
            {
                sectionStart = i;
                break;
            }
        }

        if (sectionStart < 0)
        {
            if (lines.Count > 0 && lines[^1].Trim().Length > 0)
            {
                lines.Add(string.Empty);
            }

            lines.Add(SectionName);
            lines.Add("Port=" + StatsApiConfig.DefaultPort);
            lines.Add("WebPort=49124");
            lines.Add("PacketSendRate=1");
        }
        else
        {
            int sectionEnd = lines.Count;
            for (int i = sectionStart + 1; i < lines.Count; i++)
            {
                string trimmed = lines[i].Trim();
                if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
                {
                    sectionEnd = i;
                    break;
                }
            }

            int rateIndex = -1;
            bool hasPort = false;
            for (int i = sectionStart + 1; i < sectionEnd; i++)
            {
                string trimmed = lines[i].Trim();
                int equals = trimmed.IndexOf('=');
                if (equals <= 0)
                {
                    continue;
                }

                string key = trimmed[..equals].Trim();
                if (key.Equals("PacketSendRate", StringComparison.OrdinalIgnoreCase))
                {
                    rateIndex = i;
                }
                else if (key.Equals("Port", StringComparison.OrdinalIgnoreCase))
                {
                    hasPort = true;
                }
            }

            if (rateIndex >= 0)
            {
                lines[rateIndex] = "PacketSendRate=1";
            }
            else
            {
                int insertAt = sectionStart + 1;
                if (!hasPort)
                {
                    lines.Insert(insertAt, "Port=" + StatsApiConfig.DefaultPort);
                }

                lines.Insert(insertAt, "PacketSendRate=1");
            }
        }

        string temp = configPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, string.Join(newline, lines) + newline, new UTF8Encoding(false));
            var check = StatsApiConfig.LoadFromFile(temp);
            if (!check.Enabled) throw new InvalidDataException(check.Error ?? "Invalid Stats API configuration.");
            if (File.Exists(configPath)) File.Replace(temp, configPath, configPath + ".mks.bak");
            else File.Move(temp, configPath);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
        return StatsApiConfig.LoadFromFile(configPath);
    }
}
