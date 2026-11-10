using System.Diagnostics;
using System.Windows;
using Yijing.Models;
using Yijing.Services;

namespace Yijing.Windows;

public partial class SettingsWindow : Window
{
    private readonly SettingsService _settings;
    private readonly CredentialService _credentials;
    private readonly ITranslationService _translation;
    private readonly IOcrService _ocr;
    private readonly IFileSearchService _search;
    private readonly AutostartService _autostart;
    private readonly HistoryService _history;
    private readonly Func<AppSettings, string?> _registerHotkeys;

    public SettingsWindow(
        SettingsService settings,
        CredentialService credentials,
        ITranslationService translation,
        IOcrService ocr,
        IFileSearchService search,
        AutostartService autostart,
        HistoryService history,
        Func<AppSettings, string?> registerHotkeys)
    {
        InitializeComponent();
        _settings = settings;
        _credentials = credentials;
        _translation = translation;
        _ocr = ocr;
        _search = search;
        _autostart = autostart;
        _history = history;
        _registerHotkeys = registerHotkeys;
        LoadValues();
    }

    public void ShowHotkeyError(string? error)
    {
        HotkeyStatusTextBlock.Text = error ?? string.Empty;
        HotkeyStatusTextBlock.Visibility = string.IsNullOrWhiteSpace(error)
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private void LoadValues()
    {
        BaseUrlTextBox.Text = _settings.Settings.BaseUrl;
        TextModelTextBox.Text = _settings.Settings.TextModel;
        VisionModelTextBox.Text = _settings.Settings.VisionModel;
        VisionFallbackCheckBox.IsChecked = _settings.Settings.VisionFallbackEnabled;
        HistoryEnabledCheckBox.IsChecked = _settings.Settings.HistoryEnabled;
        AutostartCheckBox.IsChecked = _autostart.IsEnabled();
        ScreenshotHotkeyTextBox.Text = _settings.Settings.ScreenshotHotkey.ToString();
        SearchHotkeyTextBox.Text = _settings.Settings.SearchHotkey.ToString();

        try
        {
            ApiKeyPasswordBox.Password = _credentials.GetApiKey() ?? string.Empty;
        }
        catch (Exception ex)
        {
            Logger.Error("Settings.ReadKey", ex);
            StatusTextBlock.Text = "读取 API Key 失败，请重新输入。";
        }

        var languages = _ocr.AvailableLanguages;
        var hasChinese = languages.Any(tag => tag.Contains("zh", StringComparison.OrdinalIgnoreCase));
        var hasEnglish = languages.Any(tag => tag.Contains("en", StringComparison.OrdinalIgnoreCase));
        OcrStatusTextBlock.Text = $"OCR 语言包：中文 {(hasChinese ? "可用" : "缺失")}，英文 {(hasEnglish ? "可用" : "缺失")}";
        EverythingStatusTextBlock.Text = _search.IsAvailable
            ? "Everything：运行中，可进行文件名和路径搜索。"
            : "Everything：未运行或未安装；翻译功能不受影响。";
    }

    private bool SaveSettings(bool closeAfterSave)
    {
        if (!HotkeyGesture.TryParse(ScreenshotHotkeyTextBox.Text, out var screenshotHotkey, out var screenshotError))
        {
            StatusTextBlock.Text = $"截图快捷键：{screenshotError}";
            return false;
        }

        if (!HotkeyGesture.TryParse(SearchHotkeyTextBox.Text, out var searchHotkey, out var searchError))
        {
            StatusTextBlock.Text = $"搜索快捷键：{searchError}";
            return false;
        }

        if (screenshotHotkey.Modifiers == searchHotkey.Modifiers && screenshotHotkey.VirtualKey == searchHotkey.VirtualKey)
        {
            StatusTextBlock.Text = "截图和搜索不能使用同一个快捷键。";
            return false;
        }

        var hotkeyError = _registerHotkeys(new AppSettings
        {
            ScreenshotHotkey = screenshotHotkey,
            SearchHotkey = searchHotkey
        });
        ShowHotkeyError(hotkeyError);
        if (!string.IsNullOrWhiteSpace(hotkeyError))
        {
            StatusTextBlock.Text = hotkeyError;
            HotkeyStatusTextBlock.BringIntoView();
            return false;
        }

        _settings.Settings.BaseUrl = BaseUrlTextBox.Text.Trim();
        _settings.Settings.TextModel = TextModelTextBox.Text.Trim();
        _settings.Settings.VisionModel = VisionModelTextBox.Text.Trim();
        _settings.Settings.VisionFallbackEnabled = VisionFallbackCheckBox.IsChecked == true;
        _settings.Settings.HistoryEnabled = HistoryEnabledCheckBox.IsChecked == true;
        _settings.Settings.ScreenshotHotkey = screenshotHotkey;
        _settings.Settings.SearchHotkey = searchHotkey;
        _settings.Settings.Autostart = AutostartCheckBox.IsChecked == true;
        _settings.Settings.FirstRunCompleted = true;

        try
        {
            _credentials.SetApiKey(ApiKeyPasswordBox.Password);
            _autostart.SetEnabled(_settings.Settings.Autostart);
            _settings.Save();
        }
        catch (Exception ex)
        {
            Logger.Error("Settings.Save", ex);
            StatusTextBlock.Text = $"保存失败：{ex.Message}";
            return false;
        }

        StatusTextBlock.Text = "设置已保存。";
        if (closeAfterSave)
            Close();
        return true;
    }

    private void OnSaveClick(object sender, RoutedEventArgs e) => SaveSettings(true);

    private async void OnTestClick(object sender, RoutedEventArgs e)
    {
        if (!SaveSettings(false))
        {
            ShowConnectionStatus(StatusTextBlock.Text, true);
            return;
        }

        StatusTextBlock.Text = string.Empty;
        await TestConnectionAsync();
    }

    internal async Task TestConnectionAsync()
    {
        if (!TestConnectionButton.IsEnabled)
            return;

        TestConnectionButton.IsEnabled = false;
        ShowConnectionStatus("正在测试连接...");
        try
        {
            var result = await _translation.TranslateTextAsync("Hello, world!", CancellationToken.None);
            ShowConnectionStatus($"连接成功，测试结果：{result}");
        }
        catch (Exception ex)
        {
            Logger.Error("Settings.Test", ex);
            ShowConnectionStatus($"连接失败：{ex.Message}", true);
        }
        finally
        {
            TestConnectionButton.IsEnabled = true;
        }
    }

    private void ShowConnectionStatus(string message, bool failed = false)
    {
        ConnectionStatusTextBlock.Text = message;
        ConnectionStatusTextBlock.Foreground = new System.Windows.Media.SolidColorBrush(failed
            ? System.Windows.Media.Color.FromRgb(180, 35, 24)
            : System.Windows.Media.Color.FromRgb(31, 110, 91));
        ConnectionStatusTextBlock.Visibility = Visibility.Visible;
        ConnectionStatusTextBlock.BringIntoView();
    }

    private void OnClearKeyClick(object sender, RoutedEventArgs e)
    {
        try
        {
            _credentials.DeleteApiKey();
            ApiKeyPasswordBox.Clear();
            StatusTextBlock.Text = "已清除 API Key。";
        }
        catch (Exception ex)
        {
            Logger.Error("Settings.ClearKey", ex);
            StatusTextBlock.Text = $"清除失败：{ex.Message}";
        }
    }

    private void OnClearHistoryClick(object sender, RoutedEventArgs e)
    {
        _history.Clear();
        StatusTextBlock.Text = "翻译历史已清空。";
    }

    private void OnOpenLanguageSettingsClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:regionlanguage") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Logger.Error("Settings.OpenLanguage", ex);
            StatusTextBlock.Text = "无法打开 Windows 语言设置。";
        }
    }

    private void OnStartEverythingClick(object sender, RoutedEventArgs e)
    {
        _search.TryLaunchEverything(out var message);
        StatusTextBlock.Text = message;
        EverythingStatusTextBlock.Text = _search.IsAvailable
            ? "Everything：运行中，可进行文件名和路径搜索。"
            : "Everything：未运行或未安装；翻译功能不受影响。";
    }
}
