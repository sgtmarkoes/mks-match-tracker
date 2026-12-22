namespace MksMatchTracker.Core.Services;

public static class AppLog
{
    private static readonly object Gate = new();
    private static string? _path;

    public static void Configure(string path)
    {
        lock (Gate)
        {
            _path = path;
        }
    }

    public static void Write(string message)
    {
        lock (Gate)
        {
            if (string.IsNullOrWhiteSpace(_path))
            {
                return;
            }

            try
            {
                string? directory = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var info = new FileInfo(_path);
                if (info.Exists && info.Length > 1_000_000)
                {
                    File.Delete(_path);
                }

                File.AppendAllText(
                    _path,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}");
            }
            catch
            {
                // Logging must never interrupt tracking.
            }
        }
    }
}
