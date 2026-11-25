using System.IO;

namespace Yijing.Services;

public static class AppPaths
{
    private static string? _overrideDirectory;

    public static string DataDirectory =>
        _overrideDirectory
        ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Yijing");

    public static string SettingsPath => Path.Combine(DataDirectory, "settings.json");
    public static string HistoryPath => Path.Combine(DataDirectory, "history.json");
    public static string LogPath => Path.Combine(DataDirectory, "app.log");
    public static string EverythingDirectory => Path.Combine(DataDirectory, "Everything");
    public static string EverythingConfigPath => Path.Combine(EverythingDirectory, "Everything.ini");
    public static string EverythingDatabasePath => Path.Combine(EverythingDirectory, "Everything.db");

    public static void Ensure()
    {
        Directory.CreateDirectory(DataDirectory);
    }

    public static void SetDataDirectoryForTests(string? directory)
    {
        _overrideDirectory = directory;
    }
}
