using System.IO;
using System.Text.Json;
using Yijing.Models;

namespace Yijing.Services;

public sealed class SettingsService
{
    private readonly JsonSerializerOptions _json = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public AppSettings Settings { get; private set; } = new();
    public event EventHandler? Changed;

    public SettingsService()
    {
        Load();
    }

    public void Load()
    {
        try
        {
            AppPaths.Ensure();
            if (!File.Exists(AppPaths.SettingsPath))
            {
                Settings = new AppSettings();
                return;
            }

            var json = File.ReadAllText(AppPaths.SettingsPath);
            Settings = JsonSerializer.Deserialize<AppSettings>(json, _json) ?? new AppSettings();
            Normalize();
        }
        catch (Exception ex)
        {
            Logger.Error("Settings.Load", ex);
            Settings = new AppSettings();
        }
    }

    public void Save()
    {
        Normalize();
        AppPaths.Ensure();
        var json = JsonSerializer.Serialize(Settings, _json);
        WriteAtomic(AppPaths.SettingsPath, json);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Normalize()
    {
        Settings.BaseUrl = string.IsNullOrWhiteSpace(Settings.BaseUrl) ? "https://api.openai.com/v1" : Settings.BaseUrl.Trim();
        Settings.TextModel = Settings.TextModel?.Trim() ?? string.Empty;
        Settings.VisionModel = Settings.VisionModel?.Trim() ?? string.Empty;
        Settings.HistoryLimit = Math.Clamp(Settings.HistoryLimit, 1, 50);
        Settings.MaxTextLength = Math.Clamp(Settings.MaxTextLength, 1, 10000);
        Settings.ScreenshotHotkey ??= HotkeyGesture.Parse("Ctrl+Alt+S");
        Settings.SearchHotkey ??= HotkeyGesture.Parse("Ctrl+Alt+Space");
        Settings.SearchDirectories = (Settings.SearchDirectories ?? new List<string>())
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => path.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static void WriteAtomic(string path, string content)
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, content);
        if (File.Exists(path))
            File.Replace(temp, path, null);
        else
            File.Move(temp, path);
    }
}
