using System.Collections.ObjectModel;
using System.IO;
using Microsoft.Win32;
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
    private readonly ObservableCollection<string> _searchDirectories = new();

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
        foreach (var path in _settings.Settings.SearchDirectories)
            _searchDirectories.Add(path);
        SearchDirectoriesList.ItemsSource = _searchDirectories;
        UpdateDirectoryStatus();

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
        OcrStatusTextBlock.Text = $"随包离线 OCR 模型：中文 {(hasChinese ? "可用" : "缺失，请重新解压")}，英文 {(hasEnglish ? "可用" : "缺失，请重新解压")}";
        EverythingStatusTextBlock.Text = _search.Status;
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
        _settings.Settings.SearchDirectories = _searchDirectories.ToList();
        _settings.Settings.FirstRunCompleted = true;

        try
        {
            _credentials.SetApiKey(ApiKeyPasswordBox.Password);
            _autostart.SetEnabled(_settings.Settings.Autostart);
            _settings.Save();
            if (_search.IsAvailable)
                _search.TryLaunchEverything(out _);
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

    private void OnAddSearchDirectoryClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "选择译镜搜索目录", Multiselect = true };
        if (dialog.ShowDialog(this) != true)
            return;
        foreach (var path in dialog.FolderNames)
            if (!_searchDirectories.Contains(path, StringComparer.OrdinalIgnoreCase))
                _searchDirectories.Add(path);
        UpdateDirectoryStatus();
    }

    private void OnRemoveSearchDirectoryClick(object sender, RoutedEventArgs e)
    {
        if (SearchDirectoriesList.SelectedItem is string path)
            _searchDirectories.Remove(path);
        UpdateDirectoryStatus();
    }

    private void UpdateDirectoryStatus()
    {
        var missing = _searchDirectories.Where(path => !Directory.Exists(path)).ToArray();
        SearchDirectoriesStatus.Text = _searchDirectories.Count == 0
            ? "尚未选择目录，文件搜索保持关闭。"
            : missing.Length == 0 ? "保存后生效；首次扫描需要一些时间。"
            : "暂不可访问（仍保留配置）：" + string.Join("；", missing);
    }

    private void OnStartEverythingClick(object sender, RoutedEventArgs e)
    {
        _search.TryLaunchEverything(out var message);
        StatusTextBlock.Text = message;
        EverythingStatusTextBlock.Text = _search.Status;
    }
}
