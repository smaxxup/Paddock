using System.Globalization;

namespace Paddock.App.Infrastructure;

/// <summary>Tiny file logger (%APPDATA%\Paddock\paddock.log), rotated at 1 MB. Local only, nothing is sent anywhere.</summary>
internal static class Log
{
    private static readonly object Gate = new();
    private static string? _path;

    public static void Init(string directory) => _path = Path.Combine(directory, "paddock.log");

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message, Exception? ex = null) => Write("ERROR", ex is null ? message : $"{message}: {ex}");

    private static void Write(string level, string message)
    {
        if (_path is null) return;
        lock (Gate)
        {
            try
            {
                var info = new FileInfo(_path);
                if (info.Exists && info.Length > 1024 * 1024) File.Move(_path, _path + ".1", overwrite: true);
                File.AppendAllText(_path,
                    $"{DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)} [{level}] {message}{Environment.NewLine}");
            }
            catch (IOException) { /* logging must never crash the app */ }
            catch (UnauthorizedAccessException) { }
        }
    }
}
