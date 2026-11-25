namespace Yijing.Models;

public sealed class AppSettings
{
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";
    public string TextModel { get; set; } = "gpt-4.1-mini";
    public string VisionModel { get; set; } = string.Empty;
    public bool VisionFallbackEnabled { get; set; }
    public bool HistoryEnabled { get; set; } = true;
    public bool Autostart { get; set; }
    public List<string> SearchDirectories { get; set; } = new();
    public bool FirstRunCompleted { get; set; }
    public HotkeyGesture ScreenshotHotkey { get; set; } = HotkeyGesture.Parse("Ctrl+Alt+S");
    public HotkeyGesture SearchHotkey { get; set; } = HotkeyGesture.Parse("Ctrl+Alt+Space");
    public int HistoryLimit { get; set; } = 50;
    public int MaxTextLength { get; set; } = 10000;
}
