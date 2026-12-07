namespace Ums.App.Data;

/// <summary>
/// Writes errors to a log file so problems (like the app closing by itself) can be found.
/// Desktop: "logs" folder next to Ums.App.exe.
/// </summary>
public static class Log
{
    private static readonly object Gate = new();

    public static string FilePath { get; } = ChoosePath();

    private static string ChoosePath()
    {
        var candidates = new List<string>();
        if (DeviceInfo.Platform == DevicePlatform.WinUI) candidates.Add(Path.Combine(AppContext.BaseDirectory, "logs"));
        candidates.Add(Path.Combine(FileSystem.AppDataDirectory, "logs"));
        foreach (var dir in candidates)
        {
            try
            {
                Directory.CreateDirectory(dir);
                var probe = Path.Combine(dir, ".write-test");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return Path.Combine(dir, "app.log");
            }
            catch
            {
                // try the next folder
            }
        }
        return Path.Combine(Path.GetTempPath(), "ums-app.log");
    }

    public static void Info(string message) => Write("INFO", message);

    public static void Error(string where, Exception? ex) => Write("ERROR", $"{where}: {ex}");

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                var info = new FileInfo(FilePath);
                if (info.Exists && info.Length > 2_000_000) File.Move(FilePath, FilePath + ".old", overwrite: true);
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // logging must never crash the app
        }
    }
}
