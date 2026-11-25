using System.Drawing;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Threading;
using Yijing.Models;
using Yijing.Services;
using Yijing.Windows;

namespace Yijing;

public sealed class TrayApplication : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly SettingsService _settings;
    private readonly CredentialService _credentials;
    private readonly HistoryService _history;
    private readonly ITranslationService _translation;
    private readonly IOcrService _ocr;
    private readonly IFileSearchService _search;
    private readonly AutostartService _autostart;
    private readonly ScreenCaptureService _screenCapture;
    private readonly HotkeyManager _hotkeys;
    private readonly ClipboardWatcher _clipboard;
    private NotifyIcon? _notifyIcon;
    private System.Drawing.Icon? _appIcon;
    private ContextMenuStrip? _menu;
    private ToolStripMenuItem? _autostartItem;
    private ToolStripMenuItem? _recentMenu;
    private ToolStripMenuItem? _resumeItem;
    private TranslationPopupWindow? _textPopup;
    private SettingsWindow? _settingsWindow;
    private SearchWindow? _searchWindow;
    private ScreenshotResultWindow? _resultWindow;
    private string? _hotkeyError;
    private bool _disposed;

    public TrayApplication(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _settings = new SettingsService();
        _credentials = new CredentialService();
        _history = new HistoryService();
        _translation = new OpenAiTranslationService(_settings, _credentials);
        _ocr = new WindowsOcrService();
        _search = new EverythingSearchService(_settings);
        _autostart = new AutostartService();
        _screenCapture = new ScreenCaptureService();
        _hotkeys = new HotkeyManager();
        _clipboard = new ClipboardWatcher(dispatcher);

        _hotkeys.ScreenshotPressed += (_, _) => OnScreenshot();
        _hotkeys.SearchPressed += (_, _) => ShowSearch();
        _clipboard.DoubleCopy += (_, _) => OnDoubleCopy();
        _settings.Changed += (_, _) => UpdateAutostartMenu();
    }

    public void Start()
    {
        try { _autostart.RefreshEnabledPath(); }
        catch (Exception ex) { Logger.Error("Autostart.Refresh", ex); }
        _menu = BuildMenu();
        _appIcon = LoadAppIcon();
        _notifyIcon = new NotifyIcon
        {
            Icon = _appIcon,
            Text = "译镜",
            Visible = true,
            ContextMenuStrip = _menu
        };
        _notifyIcon.DoubleClick += (_, _) => ShowSettings();

        var error = RegisterHotkeys();
        UpdateAutostartMenu();
        if (!string.IsNullOrWhiteSpace(error))
        {
            ShowBalloon("快捷键不可用", error, ToolTipIcon.Warning);
            _dispatcher.BeginInvoke(ShowSettings);
        }
        else if (!_settings.Settings.FirstRunCompleted)
            _dispatcher.BeginInvoke(ShowSettings);
        else
            ShowBalloon("译镜已启动", $"截图：{_settings.Settings.ScreenshotHotkey}；搜索：{_settings.Settings.SearchHotkey}", ToolTipIcon.Info);
    }

    private ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("截图翻译", null, (_, _) => OnScreenshot());
        menu.Items.Add("翻译剪贴板", null, (_, _) => TranslateClipboard());
        menu.Items.Add("文件搜索", null, (_, _) => ShowSearch());
        menu.Items.Add(new ToolStripSeparator());

        var pauseMenu = new ToolStripMenuItem("暂停监听");
        pauseMenu.DropDownItems.Add("5 分钟", null, (_, _) => PauseClipboard(TimeSpan.FromMinutes(5)));
        pauseMenu.DropDownItems.Add("30 分钟", null, (_, _) => PauseClipboard(TimeSpan.FromMinutes(30)));
        _resumeItem = new ToolStripMenuItem("恢复监听", null, (_, _) => ResumeClipboard()) { Enabled = false };
        pauseMenu.DropDownItems.Add(new ToolStripSeparator());
        pauseMenu.DropDownItems.Add(_resumeItem);
        menu.Items.Add(pauseMenu);

        _recentMenu = new ToolStripMenuItem("最近翻译");
        menu.Items.Add(_recentMenu);
        menu.Opening += (_, _) => RebuildRecentMenu();

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("设置", null, (_, _) => ShowSettings());
        _autostartItem = new ToolStripMenuItem("开机自启", null, (_, _) => ToggleAutostart());
        menu.Items.Add(_autostartItem);
        menu.Items.Add("退出", null, (_, _) => ExitApplication());
        return menu;
    }

    private string? RegisterHotkeys(AppSettings? settings = null)
    {
        string? error;
        try
        {
            error = _hotkeys.Register(settings ?? _settings.Settings);
        }
        catch (Exception ex)
        {
            Logger.Error("Hotkeys.Register", ex);
            error = "快捷键注册失败，请打开设置检查快捷键。";
        }

        if (settings is null || error is null)
            _hotkeyError = error;
        return error;
    }

    private void UpdateAutostartMenu()
    {
        if (_autostartItem is not null)
            _autostartItem.Checked = _autostart.IsEnabled();
    }

    private void ToggleAutostart()
    {
        try
        {
            var enabled = !_autostart.IsEnabled();
            _autostart.SetEnabled(enabled);
            _settings.Settings.Autostart = enabled;
            _settings.Save();
            UpdateAutostartMenu();
        }
        catch (Exception ex)
        {
            Logger.Error("Autostart.Toggle", ex);
            ShowBalloon("设置失败", ex.Message, ToolTipIcon.Error);
        }
    }

    private void PauseClipboard(TimeSpan duration)
    {
        _clipboard.Pause(duration);
        if (_resumeItem is not null)
            _resumeItem.Enabled = true;
        ShowBalloon("已暂停监听", $"剪切板翻译将在 {duration.TotalMinutes:0} 分钟后恢复。", ToolTipIcon.Info);
    }

    private void ResumeClipboard()
    {
        _clipboard.Resume();
        if (_resumeItem is not null)
            _resumeItem.Enabled = false;
        ShowBalloon("监听已恢复", "再次连续按两次 Ctrl+C 即可翻译。", ToolTipIcon.Info);
    }

    private async void OnScreenshot()
    {
        try
        {
            _resultWindow?.Close();
            var captured = _screenCapture.CaptureVirtualScreen();
            var selection = new ScreenshotSelectionWindow(captured);
            var result = await selection.ShowSelectionAsync();
            if (result is null)
                return;

            _resultWindow?.Close();
            _resultWindow = new ScreenshotResultWindow(
                result,
                _ocr,
                _translation,
                _settings,
                _history,
                ShowSettings);
            _resultWindow.Closed += (_, _) => _resultWindow = null;
            _resultWindow.Show();
        }
        catch (Exception ex)
        {
            Logger.Error("Screenshot", ex);
            ShowBalloon("截图翻译失败", ex.Message, ToolTipIcon.Error);
        }
    }

    private void OnDoubleCopy()
    {
        try
        {
            if (!System.Windows.Clipboard.ContainsText())
                return;
            var text = System.Windows.Clipboard.GetText();
            if (string.IsNullOrWhiteSpace(text))
                return;
            TranslateClipboard(text);
        }
        catch (Exception ex)
        {
            Logger.Error("Clipboard.Read", ex);
        }
    }

    private void TranslateClipboard()
    {
        try
        {
            if (System.Windows.Clipboard.ContainsText())
                TranslateClipboard(System.Windows.Clipboard.GetText());
        }
        catch (Exception ex)
        {
            Logger.Error("Clipboard.ManualRead", ex);
            ShowBalloon("读取剪贴板失败", ex.Message, ToolTipIcon.Error);
        }
    }

    private void TranslateClipboard(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            ShowBalloon("没有可翻译的文字", "先复制一段文字再试。", ToolTipIcon.Info);
            return;
        }

        _textPopup?.Close();
        _textPopup = new TranslationPopupWindow(
            text,
            _translation,
            _history,
            _settings,
            ShowSettings);
        _textPopup.Closed += (_, _) => _textPopup = null;
        _textPopup.Show();
    }

    private void ShowSearch()
    {
        if (_searchWindow is not null)
        {
            _searchWindow.Activate();
            return;
        }

        _searchWindow = new SearchWindow(_search);
        _searchWindow.Closed += (_, _) => _searchWindow = null;
        _searchWindow.Show();
        _searchWindow.Activate();
    }

    private void ShowSettings()
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.ShowHotkeyError(_hotkeyError);
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(
            _settings,
            _credentials,
            _translation,
            _ocr,
            _search,
            _autostart,
            _history,
            settings => RegisterHotkeys(settings));
        _settingsWindow.ShowHotkeyError(_hotkeyError);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void RebuildRecentMenu()
    {
        if (_recentMenu is null)
            return;
        _recentMenu.DropDownItems.Clear();
        var entries = _history.GetRecent(50);
        if (entries.Count == 0)
        {
            _recentMenu.DropDownItems.Add(new ToolStripMenuItem("暂无记录") { Enabled = false });
            return;
        }

        foreach (var entry in entries)
        {
            var label = $"{entry.Timestamp:MM-dd HH:mm}  {TextUtils.Preview(entry.TranslatedText)}";
            var item = new ToolStripMenuItem(label);
            item.Click += (_, _) =>
            {
                try
                {
                    System.Windows.Clipboard.SetText(entry.TranslatedText);
                    ShowBalloon("已复制译文", "最近翻译已复制到剪贴板。", ToolTipIcon.Info);
                }
                catch (Exception ex)
                {
                    Logger.Error("History.Copy", ex);
                }
            };
            _recentMenu.DropDownItems.Add(item);
        }
    }

    private static System.Drawing.Icon LoadAppIcon()
    {
        try
        {
            var resource = System.Windows.Application.GetResourceStream(
                new Uri("pack://application:,,,/Yijing;component/Assets/Yijing.ico"));
            if (resource?.Stream is not System.IO.Stream stream)
                return SystemIcons.Application;
            using (stream)
            {
                return new System.Drawing.Icon(stream, 16, 16);
            }
        }
        catch
        {
            return SystemIcons.Application;
        }
    }

    private void ShowBalloon(string title, string message, ToolTipIcon icon)
    {
        if (_notifyIcon is null)
            return;
        _notifyIcon.BalloonTipTitle = title;
        _notifyIcon.BalloonTipText = message;
        _notifyIcon.BalloonTipIcon = icon;
        _notifyIcon.ShowBalloonTip(3500);
    }

    private void ExitApplication()
    {
        _notifyIcon!.Visible = false;
        System.Windows.Application.Current.Shutdown();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _clipboard.Dispose();
        _hotkeys.Dispose();
        _notifyIcon?.Dispose();
        _appIcon?.Dispose();
        _settingsWindow?.Close();
        _searchWindow?.Close();
        _textPopup?.Close();
        _resultWindow?.Close();
        (_search as IDisposable)?.Dispose();
    }
}
