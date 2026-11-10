using System.Windows;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Media;
using System.Diagnostics;
using Yijing.Models;
using Yijing.Services;

namespace Yijing.Windows;

public partial class TranslationPopupWindow : Window
{
    private readonly string _sourceText;
    private readonly ITranslationService _translation;
    private readonly HistoryService _history;
    private readonly SettingsService _settings;
    private readonly Action _openSettings;
    private readonly CancellationTokenSource _cts = new();
    private string? _translatedText;

    public TranslationPopupWindow(
        string sourceText,
        ITranslationService translation,
        HistoryService history,
        SettingsService settings,
        Action openSettings)
    {
        InitializeComponent();
        _sourceText = sourceText;
        _translation = translation;
        _history = history;
        _settings = settings;
        _openSettings = openSettings;
        SourcePreview.Text = TextUtils.Preview(sourceText, 160);
        Loaded += OnLoaded;
        Closed += (_, _) => _cts.Cancel();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        PositionNearCursor();
        await TranslateAsync();
    }

    private async Task TranslateAsync()
    {
        if (_sourceText.Length > _settings.Settings.MaxTextLength)
        {
            SetError($"文本超过 {_settings.Settings.MaxTextLength:N0} 字符，请缩短后重试。");
            return;
        }

        SetBusy(true);
        StatusText.Text = "正在翻译...";
        ResultText.Text = "正在翻译...";
        var timer = Stopwatch.StartNew();
        var outcome = "failed";
        try
        {
            _translatedText = await _translation.TranslateTextAsync(_sourceText, _cts.Token);
            ResultText.Text = _translatedText;
            StatusText.Text = $"翻译完成（{timer.Elapsed.TotalSeconds:0.0} 秒）";
            CopyButton.IsEnabled = true;
            ReplaceButton.IsEnabled = true;
            RetryButton.Visibility = Visibility.Collapsed;
            OpenSettingsButton.Visibility = Visibility.Collapsed;

            if (_settings.Settings.HistoryEnabled)
            {
                _history.Add(new HistoryEntry
                {
                    Timestamp = DateTimeOffset.Now,
                    SourceType = "文字",
                    SourceText = _sourceText,
                    TranslatedText = _translatedText
                });
            }
            outcome = "success";
        }
        catch (OperationCanceledException)
        {
            outcome = "canceled";
        }
        catch (TranslationException ex)
        {
            SetError(ex.Message);
            OpenSettingsButton.Visibility = ex.IsConfigurationError ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            Logger.Error("TranslationPopup", ex);
            SetError(ex.Message);
        }
        finally
        {
            Logger.Timing("TranslationPopup.Total", timer.Elapsed, $"outcome={outcome} chars={_sourceText.Length}");
            SetBusy(false);
        }
    }

    private void SetBusy(bool busy)
    {
        CopyButton.IsEnabled = !busy && _translatedText is not null;
        ReplaceButton.IsEnabled = !busy && _translatedText is not null;
        RetryButton.IsEnabled = !busy;
    }

    private void SetError(string message)
    {
        _translatedText = null;
        ResultText.Text = message;
        StatusText.Text = "翻译失败";
        RetryButton.Visibility = Visibility.Visible;
    }

    private void PositionNearCursor()
    {
        var point = System.Windows.Forms.Cursor.Position;
        var screen = Screen.FromPoint(point);
        var dpi = VisualTreeHelper.GetDpi(this);
        var left = point.X / dpi.DpiScaleX + 16;
        var top = point.Y / dpi.DpiScaleY + 16;
        var maxLeft = screen.WorkingArea.Right / dpi.DpiScaleX - ActualWidth - 8;
        var maxTop = screen.WorkingArea.Bottom / dpi.DpiScaleY - ActualHeight - 8;
        Left = Math.Clamp(left, screen.WorkingArea.Left / dpi.DpiScaleX + 8, Math.Max(8, maxLeft));
        Top = Math.Clamp(top, screen.WorkingArea.Top / dpi.DpiScaleY + 8, Math.Max(8, maxTop));
    }

    private void OnCopyClick(object sender, RoutedEventArgs e) => CopyTranslation();

    private void OnReplaceClick(object sender, RoutedEventArgs e)
    {
        if (CopyTranslation())
            Close();
    }

    private bool CopyTranslation()
    {
        if (string.IsNullOrWhiteSpace(_translatedText))
            return false;
        try
        {
            System.Windows.Clipboard.SetText(_translatedText);
            StatusText.Text = "已复制到剪贴板";
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error("TranslationPopup.Copy", ex);
            StatusText.Text = "复制失败，请检查剪贴板权限。";
            return false;
        }
    }

    private async void OnRetryClick(object sender, RoutedEventArgs e)
    {
        await TranslateAsync();
    }

    private void OnOpenSettingsClick(object sender, RoutedEventArgs e)
    {
        _openSettings();
        Close();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnDragHandleMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed)
            return;

        e.Handled = true;
        DragMove();
    }

    private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
        else if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 && e.Key == Key.C)
        {
            CopyTranslation();
            e.Handled = true;
        }
    }
}
