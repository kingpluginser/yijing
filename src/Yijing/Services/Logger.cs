using System.IO;
using System.Text;

namespace Yijing.Services;

public static class Logger
{
    private static readonly object Gate = new();

    public static void Error(string context, Exception exception)
        => Write(context, $"{exception.GetType().Name}: {exception.Message}");

    public static void Timing(string context, TimeSpan elapsed, string details = "")
        => Write(context, $"elapsed_ms={elapsed.TotalMilliseconds:0} {details}".TrimEnd());

    private static void Write(string context, string message)
    {
        try
        {
            AppPaths.Ensure();
            lock (Gate)
            {
                var info = new FileInfo(AppPaths.LogPath);
                if (info.Exists && info.Length > 1_000_000)
                {
                    var previous = AppPaths.LogPath + ".old";
                    File.Copy(AppPaths.LogPath, previous, true);
                    File.WriteAllText(AppPaths.LogPath, string.Empty, Encoding.UTF8);
                }

                var line = $"{DateTimeOffset.Now:O} [{context}] {message}{Environment.NewLine}";
                File.AppendAllText(AppPaths.LogPath, line, Encoding.UTF8);
            }
        }
        catch
        {
            // Logging must never break the application.
        }
    }
}
