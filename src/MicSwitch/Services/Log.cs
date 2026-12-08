using System.IO;

namespace MicSwitch.Services;

/// <summary>
/// Where MicSwitch keeps its files.
/// Normal mode: %AppData%\MicSwitch.
/// Portable mode: put an empty file called "portable.txt" next to MicSwitch.exe,
/// and settings + log are kept next to the exe instead.
/// </summary>
public static class AppPaths
{
    public static string DataFolder { get; set; } = GetDefaultFolder();

    public static string SettingsFile => Path.Combine(DataFolder, "settings.json");
    public static string LogFile => Path.Combine(DataFolder, "log.txt");

    public static bool IsPortable =>
        File.Exists(Path.Combine(AppContext.BaseDirectory, "portable.txt"));

    static string GetDefaultFolder()
    {
        if (IsPortable)
            return AppContext.BaseDirectory;
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MicSwitch");
    }
}

/// <summary>
/// A very small log file. Friends can send it to you when something goes wrong.
/// It never grows above about 1 MB (the old part is moved to log.old.txt).
/// </summary>
public static class Log
{
    const long MaxSize = 1_000_000;
    static readonly object Lock = new();

    public static void Info(string message) => Write("INFO ", message);
    public static void Warn(string message) => Write("WARN ", message);

    public static void Error(string message, Exception? ex = null)
    {
        Write("ERROR", ex == null ? message : $"{message}: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
    }

    static void Write(string level, string message)
    {
        try
        {
            lock (Lock)
            {
                Directory.CreateDirectory(AppPaths.DataFolder);
                var file = AppPaths.LogFile;
                if (File.Exists(file) && new FileInfo(file).Length > MaxSize)
                {
                    var old = Path.Combine(AppPaths.DataFolder, "log.old.txt");
                    File.Copy(file, old, overwrite: true);
                    File.Delete(file);
                }
                File.AppendAllText(file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {level} {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // Logging must never crash the app.
        }
    }
}
