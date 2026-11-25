using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Diagnostics;
using Yijing.Models;
using Yijing.Services;

namespace Yijing.Windows;

public partial class ScreenshotResultWindow : Window
{
    private const double MinimumTranslationFontSize = 16;
    private readonly ScreenshotSelection _selection;
    private readonly IOcrService _ocr;
    private readonly ITranslationService _translation;
    private readonly SettingsService _settings;
    private readonly HistoryService _history;
    private readonly Action _openSettings;
    private readonly Action<string> _writeClipboard;
    private readonly CancellationTokenSource _cts = new();
    private IReadOnlyList<OcrBlock> _blocks = Array.Empty<OcrBlock>();
    private IReadOnlyList<TranslatedBlock> _translated = Array.Empty<TranslatedBlock>();
    private string? _fallbackTranslation;
    private bool _showingOriginal;
    private bool _usingReadingLayout;

    public ScreenshotResultWindow(
        ScreenshotSelection selection,
        IOcrService ocr,
        ITranslationService translation,
        SettingsService settings,
        HistoryService history,
        Action openSettings,
        Action<string>? writeClipboard = null)
    {
        InitializeComponent();
        _selection = selection;
        _ocr = ocr;
        _translation = translation;
        _settings = settings;
        _history = history;
        _openSettings = openSettings;
        _writeClipboard = writeClipboard ?? System.Windows.Clipboard.SetText;
        SourceImage.Source = selection.Image;
        FallbackTextBlock.FontSize = MinimumTranslationFontSize;
        Left = selection.ScreenRect.Left;
        Top = selection.ScreenRect.Top;
        Width = selection.ScreenRect.Width;
        CaptureArea.Height = selection.ScreenRect.Height;
        Loaded += OnLoaded;
        Closed += (_, _) => _cts.Cancel();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        FitWithinWorkingArea();
        Activate();
        Focus();
        await ProcessAsync();
    }

    private void FitWithinWorkingArea()
    {
        var screen = System.Windows.Forms.Screen.FromRectangle(new System.Drawing.Rectangle(
            (int)_selection.ScreenRect.Left, (int)_selection.ScreenRect.Top,
            (int)_selection.ScreenRect.Width, (int)_selection.ScreenRect.Height)).WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(this);
        if (_usingReadingLayout)
            Width = Math.Min(Width, screen.Width / dpi.DpiScaleX);
        CaptureArea.MaxHeight = Math.Max(1, screen.Height / dpi.DpiScaleY - HelpPanel.ActualHeight);
        UpdateLayout();
        var screenTop = screen.Top / dpi.DpiScaleY;
        Top = Math.Clamp(Top, screenTop, Math.Max(screenTop, screen.Bottom / dpi.DpiScaleY - ActualHeight));
        if (_usingReadingLayout)
        {
            var screenLeft = screen.Left / dpi.DpiScaleX;
            Left = Math.Clamp(Left, screenLeft, Math.Max(screenLeft, screen.Right / dpi.DpiScaleX - ActualWidth));
        }
    }

    private async Task ProcessAsync()
    {
        StatusTextBlock.Text = "正在识别并翻译...";
        var totalTimer = Stopwatch.StartNew();
        var stageTimer = Stopwatch.StartNew();
        var outcome = "failed";
        try
        {
            _blocks = await _ocr.RecognizeAsync(_selection.Image, _cts.Token);
            CopyOriginalButton.IsEnabled = !string.IsNullOrWhiteSpace(OriginalText);
            Logger.Timing("Screenshot.Ocr", stageTimer.Elapsed, $"blocks={_blocks.Count}");
            if (_blocks.Count == 0)
            {
                if (!_settings.Settings.VisionFallbackEnabled)
                {
                    StatusTextBlock.Text = "未识别到文字。可在设置中启用多模态兜底。";
                    outcome = "no_text";
                    return;
                }

                StatusTextBlock.Text = "本地 OCR 未识别到文字，正在调用视觉模型...";
                stageTimer.Restart();
                _fallbackTranslation = await _translation.TranslateImageAsync(_selection.Image, _cts.Token);
                Logger.Timing("Screenshot.Translation", stageTimer.Elapsed, "mode=vision");
                ShowFallback(_fallbackTranslation);
                AddHistory(string.Empty, _fallbackTranslation);
                outcome = "success";
                return;
            }

            StatusTextBlock.Text = "正在翻译识别结果...";
            stageTimer.Restart();
            _translated = await _translation.TranslateBlocksAsync(_blocks, _cts.Token);
            Logger.Timing("Screenshot.Translation", stageTimer.Elapsed, $"mode=blocks blocks={_blocks.Count}");
            RenderTranslations();
            StatusPanel.Visibility = Visibility.Collapsed;
            AddHistory(
                string.Join(Environment.NewLine, _blocks.Select(block => block.Text)),
                string.Join(Environment.NewLine, _translated.Select(block => block.Text)));
            outcome = "success";
        }
        catch (OperationCanceledException)
        {
            outcome = "canceled";
        }
        catch (TranslationException ex)
        {
            StatusTextBlock.Text = ex.Message;
            if (ex.IsConfigurationError)
            {
                var button = new System.Windows.Controls.Button
                {
                    Content = "打开设置",
                    Margin = new Thickness(0, 10, 0, 0),
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center
                };
                button.Click += (_, _) =>
                {
                    _openSettings();
                    Close();
                };
                if (StatusPanel.Child is TextBlock)
                {
                    StatusPanel.Child = null;
                    var panel = new StackPanel();
                    panel.Children.Add(StatusTextBlock);
                    panel.Children.Add(button);
                    StatusPanel.Child = panel;
                }
            }
        }
        catch (Exception ex)
        {
            Logger.Error("ScreenshotResult", ex);
            StatusTextBlock.Text = $"截图翻译失败：{ex.Message}";
        }
        finally
        {
            Logger.Timing("Screenshot.Total", totalTimer.Elapsed, $"outcome={outcome}");
        }
    }

    private void RenderTranslations()
    {
        TranslationCanvas.Children.Clear();
        var byId = _translated.ToDictionary(item => item.Id, item => item.Text);
        var scaleX = TranslationCanvas.ActualWidth / Math.Max(1, _selection.Image.PixelWidth);
        var scaleY = TranslationCanvas.ActualHeight / Math.Max(1, _selection.Image.PixelHeight);
        foreach (var block in _blocks)
        {
            if (!byId.TryGetValue(block.Id, out var text))
                continue;

            var area = new Rect(
                block.Bounds.Left * scaleX, block.Bounds.Top * scaleY,
                block.Bounds.Width * scaleX, block.Bounds.Height * scaleY);
            area.Intersect(new Rect(0, 0, TranslationCanvas.ActualWidth, TranslationCanvas.ActualHeight));
            if (area.IsEmpty || area.Width < 1 || area.Height < 1)
                continue;

            var textBlock = new TextBlock
            {
                Text = text,
                FontFamily = FontFamily,
                Foreground = System.Windows.Media.Brushes.White,
                TextWrapping = TextWrapping.Wrap,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                VerticalAlignment = VerticalAlignment.Top
            };
            var availableBottom = TranslationCanvas.ActualHeight;
            foreach (var next in _blocks)
            {
                var nextTop = next.Bounds.Top * scaleY;
                if (nextTop > area.Bottom
                    && next.Bounds.Left * scaleX < area.Right
                    && next.Bounds.Right * scaleX > area.Left)
                    availableBottom = Math.Min(availableBottom, nextTop);
            }

            var textWidth = Math.Max(1, area.Width - 6);
            textBlock.FontSize = MinimumTranslationFontSize;
            textBlock.LineHeight = MinimumTranslationFontSize * 1.2;
            textBlock.Measure(new System.Windows.Size(textWidth, double.PositiveInfinity));
            var requiredHeight = Math.Max(area.Height, textBlock.DesiredSize.Height + 6);
            if (textWidth < MinimumTranslationFontSize || requiredHeight > availableBottom - area.Top)
            {
                TranslationCanvas.Children.Clear();
                ShowFallback(string.Join(Environment.NewLine + Environment.NewLine,
                    _blocks.Where(item => byId.ContainsKey(item.Id)).Select(item => byId[item.Id])));
                return;
            }

            area.Height = requiredHeight;
            var preferredFontSize = block.LineHeight > 0
                ? Math.Clamp(block.LineHeight * scaleY * 1.1, MinimumTranslationFontSize, 28)
                : 18;
            FitTranslationText(textBlock, Math.Max(1, area.Width - 6), Math.Max(1, area.Height - 6), preferredFontSize);
            var border = new Border
            {
                Width = area.Width,
                Height = area.Height,
                Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(24, 27, 25)),
                BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(160, 94, 215, 174)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(2),
                ClipToBounds = true,
                Child = textBlock
            };
            Canvas.SetLeft(border, area.Left);
            Canvas.SetTop(border, area.Top);
            TranslationCanvas.Children.Add(border);
        }
    }

    private static void FitTranslationText(TextBlock text, double width, double height, double preferredFontSize)
    {
        var lower = MinimumTranslationFontSize;
        var upper = Math.Max(lower, Math.Min(preferredFontSize, height / 1.2));
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var fontSize = (lower + upper) / 2;
            text.FontSize = fontSize;
            text.LineHeight = fontSize * 1.2;
            text.Measure(new System.Windows.Size(width, double.PositiveInfinity));
            if (text.DesiredSize.Height <= height)
                lower = fontSize;
            else
                upper = fontSize;
        }

        text.FontSize = Math.Max(MinimumTranslationFontSize, Math.Floor(lower * 10) / 10);
        text.LineHeight = text.FontSize * 1.2;
    }

    private void ShowFallback(string text)
    {
        _usingReadingLayout = true;
        _fallbackTranslation = text;
        TranslationCanvas.Visibility = Visibility.Collapsed;
        SourceImage.Stretch = Stretch.Uniform;
        Width = Math.Max(320, Width);
        MinWidth = Math.Max(320, MinWidth);
        CaptureArea.Height = Math.Max(200, CaptureArea.Height);
        FallbackTextBlock.Text = text;
        FallbackPanel.Visibility = _showingOriginal ? Visibility.Collapsed : Visibility.Visible;
        StatusPanel.Visibility = Visibility.Collapsed;
        FitWithinWorkingArea();
    }

    private void AddHistory(string source, string translated)
    {
        if (!_settings.Settings.HistoryEnabled || string.IsNullOrWhiteSpace(translated))
            return;
        _history.Add(new HistoryEntry
        {
            Timestamp = DateTimeOffset.Now,
            SourceType = "截图",
            SourceText = source,
            TranslatedText = translated
        });
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!_usingReadingLayout && _translated.Count > 0 && TranslationCanvas.ActualWidth > 0)
            RenderTranslations();
    }

    private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Space)
        {
            _showingOriginal = !_showingOriginal;
            TranslationCanvas.Visibility = _showingOriginal ? Visibility.Collapsed : Visibility.Visible;
            FallbackPanel.Visibility = _showingOriginal ? Visibility.Collapsed : (_fallbackTranslation is null ? Visibility.Collapsed : Visibility.Visible);
            e.Handled = true;
            return;
        }

        e.Handled = HandleCopyShortcut(e.Key, Keyboard.Modifiers);
    }

    internal string OriginalText => string.Join(Environment.NewLine,
        _blocks.Select(block => block.Text).Where(text => !string.IsNullOrWhiteSpace(text)));

    internal bool HandleCopyShortcut(Key key, ModifierKeys modifiers)
    {
        if (key != Key.C)
            return false;
        if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
            CopyText(OriginalText, "原文");
        else if (modifiers == ModifierKeys.Control)
            CopyTranslation();
        else
            return false;
        return true;
    }

    private void OnCopyOriginalClick(object sender, RoutedEventArgs e) => CopyText(OriginalText, "原文");

    private void CopyTranslation()
    {
        var text = _fallbackTranslation
            ?? string.Join(Environment.NewLine, _translated.Select(item => item.Text));
        CopyText(text, "译文");
    }

    private void CopyText(string text, string label)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;
        try
        {
            _writeClipboard(text);
            StatusPanel.Visibility = Visibility.Visible;
            StatusTextBlock.Text = $"{label}已复制";
        }
        catch (Exception ex)
        {
            Logger.Error("Screenshot.Copy", ex);
            StatusPanel.Visibility = Visibility.Visible;
            StatusTextBlock.Text = $"复制{label}失败。";
        }
    }
}
