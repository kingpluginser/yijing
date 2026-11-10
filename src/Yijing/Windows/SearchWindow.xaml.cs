using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Yijing.Models;
using Yijing.Services;

namespace Yijing.Windows;

public partial class SearchWindow : Window
{
    private readonly IFileSearchService _search;
    private readonly DispatcherTimer _debounce;
    private CancellationTokenSource? _cts;
    private long _searchGeneration;

    public SearchWindow(IFileSearchService search)
    {
        InitializeComponent();
        _search = search;
        _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _debounce.Tick += async (_, _) =>
        {
            _debounce.Stop();
            await RunSearchAsync();
        };
        Loaded += OnLoaded;
        Closed += (_, _) =>
        {
            Interlocked.Increment(ref _searchGeneration);
            _cts?.Cancel();
            _debounce.Stop();
        };
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Activate();
        SearchBox.Focus();
        UpdateAvailability();
    }

    private void UpdateAvailability()
    {
        if (_search.IsAvailable)
        {
            OpenEverythingButton.Visibility = Visibility.Collapsed;
            StatusTextBlock.Text = "输入文件名、ext:pdf、通配符或正则表达式";
        }
        else
        {
            OpenEverythingButton.Visibility = Visibility.Visible;
            StatusTextBlock.Text = "Everything 未运行；可先启动它";
        }
    }

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
    {
        _debounce.Stop();
        _cts?.Cancel();
        Interlocked.Increment(ref _searchGeneration);
        if (string.IsNullOrWhiteSpace(SearchBox.Text))
        {
            ResultsList.ItemsSource = null;
            StatusTextBlock.Text = "输入文件名、ext:pdf、通配符或正则表达式";
            return;
        }

        _debounce.Start();
    }

    private void OnSearchModeChanged(object sender, RoutedEventArgs e)
    {
        _debounce.Stop();
        _cts?.Cancel();
        Interlocked.Increment(ref _searchGeneration);
        if (!string.IsNullOrWhiteSpace(SearchBox.Text))
            _debounce.Start();
    }

    private async Task RunSearchAsync()
    {
        var generation = Interlocked.Increment(ref _searchGeneration);
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        var query = SearchBox.Text.Trim();
        if (query.Length == 0)
            return;

        StatusTextBlock.Text = "搜索中...";
        try
        {
            var results = await _search.SearchAsync(
                query,
                RegexCheckBox.IsChecked == true,
                100,
                token);
            if (token.IsCancellationRequested || generation != _searchGeneration)
                return;

            ResultsList.ItemsSource = results;
            if (results.Count > 0)
                ResultsList.SelectedIndex = 0;
            StatusTextBlock.Text = results.Count == 0
                ? "没有匹配结果"
                : $"找到 {results.Count} 条结果";
        }
        catch (OperationCanceledException)
        {
        }
        catch (EverythingUnavailableException ex)
        {
            if (generation != _searchGeneration)
                return;
            ResultsList.ItemsSource = null;
            StatusTextBlock.Text = ex.Message;
            OpenEverythingButton.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            if (generation != _searchGeneration)
                return;
            Logger.Error("Search", ex);
            ResultsList.ItemsSource = null;
            StatusTextBlock.Text = $"搜索失败：{ex.Message}";
        }
    }

    private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
                RevealSelected();
            else if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
                CopySelectedPath();
            else
                OpenSelected();
            e.Handled = true;
        }
    }

    private void OnResultsDoubleClick(object sender, MouseButtonEventArgs e)
    {
        OpenSelected();
    }

    private void OpenSelected()
    {
        if (ResultsList.SelectedItem is not SearchHit hit)
            return;
        OpenPath(hit.FullPath);
        Close();
    }

    private void RevealSelected()
    {
        if (ResultsList.SelectedItem is not SearchHit hit)
            return;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{hit.FullPath}\"")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Logger.Error("Search.Reveal", ex);
            StatusTextBlock.Text = "无法打开文件位置。";
        }
    }

    private void CopySelectedPath()
    {
        if (ResultsList.SelectedItem is not SearchHit hit)
            return;
        try
        {
            System.Windows.Clipboard.SetText(hit.FullPath);
            StatusTextBlock.Text = "路径已复制";
        }
        catch (Exception ex)
        {
            Logger.Error("Search.CopyPath", ex);
            StatusTextBlock.Text = "复制路径失败。";
        }
    }

    private static void OpenPath(string path)
    {
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    private void OnOpenEverythingClick(object sender, RoutedEventArgs e)
    {
        if (!_search.TryLaunchEverything(out var message))
        {
            try
            {
                Process.Start(new ProcessStartInfo("https://www.voidtools.com/downloads/")
                {
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                Logger.Error("Search.DownloadEverything", ex);
            }
        }

        StatusTextBlock.Text = message;
        OpenEverythingButton.Visibility = Visibility.Collapsed;
    }
}
