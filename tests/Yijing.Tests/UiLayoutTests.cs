using System.Globalization;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Markup;
using System.Xml.Linq;
using Yijing.Models;
using Yijing.Services;
using Yijing.Windows;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using FlowDirection = System.Windows.FlowDirection;
using FontFamily = System.Windows.Media.FontFamily;
using GroupBox = System.Windows.Controls.GroupBox;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace Yijing.Tests;

public sealed class UiLayoutTests
{
    private const string Paragraph =
        "原先预计到2030年，入学人数会减少200万。教育专家表示，学校需要调整规划，"
        + "为学生提供稳定的学习环境，并改善课堂资源的分配。";

    [Theory]
    [InlineData(520, 90)]
    [InlineData(240, 72)]
    public void ScreenshotTranslation_KeepsReadableTextWithoutClipping(double width, double height)
    {
        RunOnUiThread(async () =>
        {
            var bounds = new Rect(10, 10, width, height);
            var services = new UiServices
            {
                Blocks = new[] { new OcrBlock { Id = 1, Bounds = bounds, Text = "Example paragraph" } },
                Translations = new[] { new TranslatedBlock { Id = 1, Text = Paragraph } }
            };
            var window = CreateScreenshotWindow(services, (int)width + 20, (int)height + 20);
            try
            {
                window.Show();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                window.UpdateLayout();
                var canvas = (Canvas)window.FindName("TranslationCanvas");
                if (width == 240)
                {
                    var panel = (Border)window.FindName("FallbackPanel");
                    var result = (TextBlock)window.FindName("FallbackTextBlock");
                    Assert.Empty(canvas.Children.Cast<UIElement>());
                    Assert.Equal(Visibility.Visible, panel.Visibility);
                    Assert.True(result.FontSize >= 16);
                    Assert.Equal(Paragraph, result.Text);
                    Assert.Equal(TextTrimming.None, result.TextTrimming);
                    SavePreview((FrameworkElement)window.Content, "screenshot-readable-longtext.png");
                    return;
                }

                var overlay = Assert.IsType<Border>(Assert.Single(canvas.Children.Cast<UIElement>()));
                var text = Assert.IsType<TextBlock>(overlay.Child);
                var availableWidth = overlay.ActualWidth
                    - overlay.Padding.Left - overlay.Padding.Right
                    - overlay.BorderThickness.Left - overlay.BorderThickness.Right;
                var availableHeight = overlay.ActualHeight
                    - overlay.Padding.Top - overlay.Padding.Bottom
                    - overlay.BorderThickness.Top - overlay.BorderThickness.Bottom;
                text.Measure(new Size(availableWidth, double.PositiveInfinity));

                Assert.True(Canvas.GetTop(overlay) + overlay.ActualHeight <= canvas.ActualHeight + 0.5);
                Assert.True(text.FontSize >= 16);
                Assert.True(text.DesiredSize.Height <= availableHeight + 0.5,
                    $"Translation needs {text.DesiredSize.Height:0.0}px but has {availableHeight:0.0}px.");
                Assert.Equal(255, Assert.IsType<SolidColorBrush>(overlay.Background).Color.A);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void ScreenshotTranslation_ClipsBlocksToTheImage()
    {
        RunOnUiThread(() =>
        {
            var services = new UiServices
            {
                Blocks = new[] { new OcrBlock { Id = 1, Bounds = new Rect(520, 175, 100, 40), Text = "Example" } },
                Translations = new[] { new TranslatedBlock { Id = 1, Text = "示例" } }
            };
            var window = CreateScreenshotWindow(services, 560, 201);
            try
            {
                window.Show();
                window.UpdateLayout();
                var canvas = (Canvas)window.FindName("TranslationCanvas");
                var overlay = Assert.IsType<Border>(Assert.Single(canvas.Children.Cast<UIElement>()));

                Assert.True(Canvas.GetLeft(overlay) + overlay.ActualWidth <= canvas.ActualWidth + 0.5);
                Assert.True(Canvas.GetTop(overlay) + overlay.ActualHeight <= canvas.ActualHeight + 0.5);
            }
            finally
            {
                window.Close();
            }
            return Task.CompletedTask;
        });
    }

    [Fact]
    public void ScreenshotTranslation_UsesTheSourceLineHeightForParagraphs()
    {
        RunOnUiThread(() =>
        {
            var services = new UiServices
            {
                Blocks = new[]
                {
                    new OcrBlock { Id = 1, Bounds = new Rect(10, 10, 520, 150), LineHeight = 16, Text = "Example paragraph" }
                },
                Translations = new[] { new TranslatedBlock { Id = 1, Text = Paragraph } }
            };
            var window = CreateScreenshotWindow(services, 540, 170);
            try
            {
                window.Show();
                window.UpdateLayout();
                var canvas = (Canvas)window.FindName("TranslationCanvas");
                var overlay = Assert.IsType<Border>(Assert.Single(canvas.Children.Cast<UIElement>()));
                var text = Assert.IsType<TextBlock>(overlay.Child);

                Assert.InRange(text.FontSize, 16, 17.6);
            }
            finally
            {
                window.Close();
            }
            return Task.CompletedTask;
        });
    }

    [Fact]
    public void ScreenshotHelp_AppearsBelowTheImage()
    {
        RunOnUiThread(() =>
        {
            var services = new UiServices
            {
                Blocks = new[]
                {
                    new OcrBlock { Id = 1, Bounds = new Rect(10, 8, 110, 18), LineHeight = 13, Text = "Only at Example" },
                    new OcrBlock { Id = 2, Bounds = new Rect(10, 36, 530, 38), LineHeight = 24, Text = "Why school enrollment is changing" },
                    new OcrBlock { Id = 3, Bounds = new Rect(10, 88, 530, 110), LineHeight = 16, Text = "Example paragraph" }
                },
                Translations = new[]
                {
                    new TranslatedBlock { Id = 1, Text = "示例报道" },
                    new TranslatedBlock { Id = 2, Text = "为什么学校的学生人数正在发生变化" },
                    new TranslatedBlock { Id = 3, Text = Paragraph }
                }
            };
            var window = CreateScreenshotWindow(services, 560, 210);
            try
            {
                window.Show();
                window.UpdateLayout();
                var root = (FrameworkElement)window.Content;
                var canvas = (Canvas)window.FindName("TranslationCanvas");
                var help = (Border)window.FindName("HelpPanel");
                var imageBottom = canvas.TranslatePoint(new Point(0, canvas.ActualHeight), root).Y;
                var helpTop = help.TranslatePoint(new Point(), root).Y;

                Assert.True(helpTop >= imageBottom - 0.5);
                Assert.Equal(3, canvas.Children.Count);
                Assert.All(canvas.Children.Cast<Border>(),
                    overlay => Assert.True(((TextBlock)overlay.Child).FontSize >= 16));
                SavePreview(root, "screenshot-layout.png");
            }
            finally
            {
                window.Close();
            }
            return Task.CompletedTask;
        });
    }

    [Fact]
    public void ConnectionTest_ShowsSuccessBesideItsButton()
    {
        RunOnUiThread(async () =>
        {
            var window = CreateSettingsWindow(new UiServices());
            try
            {
                window.Show();
                await window.TestConnectionAsync();
                window.UpdateLayout();
                var result = Assert.IsType<TextBlock>(window.FindName("ConnectionStatusTextBlock"));
                var button = Assert.IsType<Button>(window.FindName("TestConnectionButton"));
                var section = FindParent<GroupBox>(button);
                var statusSection = FindParent<GroupBox>(result);
                var buttonBottom = button.TranslatePoint(new Point(0, button.ActualHeight), section).Y;
                var resultTop = result.TranslatePoint(new Point(), section).Y;

                Assert.Same(section, statusSection);
                Assert.True(resultTop >= buttonBottom);
                Assert.True(resultTop - buttonBottom <= 16);
                Assert.Contains("连接成功", result.Text);
                Assert.Contains("你好，世界！", result.Text);
                Assert.True(button.IsEnabled);
                SavePreview(section, "connection-status-layout.png");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void ConnectionTest_ShowsFailureBesideItsButton()
    {
        RunOnUiThread(async () =>
        {
            var services = new UiServices
            {
                TranslateText = _ => Task.FromException<string>(new TranslationException("服务暂时不可用"))
            };
            var window = CreateSettingsWindow(services);
            try
            {
                await window.TestConnectionAsync();
                var result = Assert.IsType<TextBlock>(window.FindName("ConnectionStatusTextBlock"));

                Assert.Contains("连接失败", result.Text);
                Assert.Contains("服务暂时不可用", result.Text);
                Assert.True(((Button)window.FindName("TestConnectionButton")).IsEnabled);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void ConnectionTest_PreventsDuplicateRequestsWhileRunning()
    {
        RunOnUiThread(async () =>
        {
            var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var services = new UiServices { TranslateText = _ => completion.Task };
            var window = CreateSettingsWindow(services);
            var pending = window.TestConnectionAsync();
            try
            {
                var button = Assert.IsType<Button>(window.FindName("TestConnectionButton"));
                Assert.False(button.IsEnabled);
                Assert.True(window.TestConnectionAsync().IsCompletedSuccessfully);
                Assert.Equal(1, services.TextCalls);
            }
            finally
            {
                completion.TrySetResult("你好，世界！");
                await pending;
                window.Close();
            }
        });
    }

    [ Fact ]
    public void ScreenshotTranslation_UsesMinimum16ForTinySourceFonts()
    {
        RunOnUiThread(() =>
        {
            var services = new UiServices
            {
                Blocks = new[  ]
                {
                    new OcrBlock { Id = 1, Bounds = new Rect(10, 10, 300, 100), LineHeight = 6, Text = "Example paragraph" }
                },
                Translations = new[  ] { new TranslatedBlock { Id = 1, Text = Paragraph } }
            };
            var window = CreateScreenshotWindow(services, 320, 120);
            try
            {
                window.Show();
                window.UpdateLayout();
                var canvas = (Canvas)window.FindName("TranslationCanvas");
                var overlay = Assert.IsType<Border>(Assert.Single(canvas.Children.Cast<UIElement>()));
                Assert.True(((TextBlock)overlay.Child).FontSize >= 16);
            }
            finally
            {
                window.Close();
            }
            return Task.CompletedTask;
        });
    }

    [ Fact ]
    public void ScreenshotReadingLayout_KeepsAllTextAndCanToggleTheOriginal()
    {
        RunOnUiThread(async () =>
        {
            var translated = Paragraph + Environment.NewLine + Paragraph;
            var services = new UiServices
            {
                Blocks = new[  ]
                {
                    new OcrBlock { Id = 1, Bounds = new Rect(0, 0, 120, 30), LineHeight = 8, Text = "Example" }
                },
                Translations = new[  ] { new TranslatedBlock { Id = 1, Text = translated } }
            };
            var window = CreateScreenshotWindow(services, 120, 30);
            try
            {
                window.Show();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                window.UpdateLayout();
                var panel = (Border)window.FindName("FallbackPanel");
                var result = (TextBlock)window.FindName("FallbackTextBlock");
                Assert.Equal(Visibility.Visible, panel.Visibility);
                Assert.True(result.FontSize >= 16);
                Assert.Equal(translated, result.Text);
                Assert.True(window.ActualWidth >= 320);

                for (var press = 0; press < 2; press++)
                {
                    window.RaiseEvent(new System.Windows.Input.KeyEventArgs(
                        System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), 0,
                        System.Windows.Input.Key.Space)
                    {
                        RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent
                    });
                    Assert.Equal(press == 0 ? Visibility.Collapsed : Visibility.Visible, panel.Visibility);
                }
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void OfflineOcr_RecognizesEnglishChineseOrderAndPixelBounds()
    {
        RunOnUiThread(async () =>
        {
            using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ocr-bilingual.png"));
            var image = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            image.Freeze();
            var service = new WindowsOcrService();
            Assert.Equal(2, service.AvailableLanguages.Count);
            Assert.False(service.IsLanguageAvailable("french"));
            var blocks = await service.RecognizeAsync(image, CancellationToken.None);
            var text = string.Join("\n", blocks.Select(block => block.Text));
            Assert.Contains("Hello portable world", text);
            Assert.Contains("离线中文识别", text.Replace(" ", ""));
            Assert.True(text.IndexOf("Hello", StringComparison.Ordinal) < text.IndexOf("离", StringComparison.Ordinal));
            Assert.All(blocks, block =>
            {
                Assert.True(block.Bounds.Left >= 15 && block.Bounds.Right <= 720);
                Assert.True(block.Bounds.Top >= 15 && block.Bounds.Bottom <= 210);
                Assert.True(block.LineHeight > 0);
            });
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ScreenshotOriginal_IsAvailableWhilePendingAndAfterFailure(bool configurationFailure)
    {
        RunOnUiThread(async () =>
        {
            var pending = new TaskCompletionSource<IReadOnlyList<TranslatedBlock>>();
            var copies = new List<string>();
            var services = new UiServices
            {
                Blocks = new[]
                {
                    new OcrBlock { Id = 3, Text = "First line", Bounds = new Rect(10, 10, 200, 30) },
                    new OcrBlock { Id = 1, Text = "第二行", Bounds = new Rect(10, 60, 200, 30) }
                },
                TranslateBlocks = _ => pending.Task
            };
            var window = CreateScreenshotWindow(services, 360, 140, copies.Add);
            try
            {
                Assert.False(((Button)window.FindName("CopyOriginalButton")).IsEnabled);
                window.Show();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Assert.True(((Button)window.FindName("CopyOriginalButton")).IsEnabled);
                Assert.Empty(copies);
                Assert.True(window.HandleCopyShortcut(System.Windows.Input.Key.C,
                    System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift));
                Assert.Equal("First line" + Environment.NewLine + "第二行", Assert.Single(copies));
                copies.Clear();
                window.HandleCopyShortcut(System.Windows.Input.Key.C, System.Windows.Input.ModifierKeys.Control);
                Assert.Empty(copies);
                pending.SetException(new TranslationException("offline test failure", configurationFailure));
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                ((Button)window.FindName("CopyOriginalButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(window.OriginalText, Assert.Single(copies));
                Assert.True(((Button)window.FindName("CopyOriginalButton")).IsEnabled);
                SavePreview((FrameworkElement)window.Content, "screenshot-copy-original.png");
            }
            finally { pending.TrySetCanceled(); window.Close(); }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ScreenshotWithoutOcr_DisablesSourceCopyIncludingVision(bool vision)
    {
        RunOnUiThread(async () =>
        {
            var copies = new List<string>();
            var services = new UiServices();
            var window = CreateScreenshotWindow(services, 120, 30, copies.Add, vision);
            try
            {
                window.Show();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                window.UpdateLayout();
                Assert.False(((Button)window.FindName("CopyOriginalButton")).IsEnabled);
                window.HandleCopyShortcut(System.Windows.Input.Key.C,
                    System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift);
                Assert.Empty(copies);
                window.HandleCopyShortcut(System.Windows.Input.Key.C, System.Windows.Input.ModifierKeys.Control);
                if (vision) Assert.Equal("示例译文", Assert.Single(copies));
                else Assert.Empty(copies);
                Assert.False(window.HandleCopyShortcut(System.Windows.Input.Key.C,
                    System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Alt));
                SavePreview((FrameworkElement)window.Content, "screenshot-no-ocr-" + vision + ".png");
            }
            finally { window.Close(); }
        });
    }

    private static ScreenshotResultWindow CreateScreenshotWindow(UiServices services, int width, int height,
        Action<string>? writeClipboard = null, bool vision = false)
    {
        var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            drawing.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
            foreach (var block in services.Blocks)
            {
                var text = new FormattedText(block.Text, CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, new Typeface("Segoe UI"), 15, Brushes.Black, 1)
                {
                    MaxTextWidth = Math.Max(1, block.Bounds.Width),
                    MaxTextHeight = Math.Max(1, block.Bounds.Height)
                };
                drawing.DrawText(text, block.Bounds.TopLeft);
            }
        }
        image.Render(visual);
        image.Freeze();
        var settings = new SettingsService();
        settings.Settings.HistoryEnabled = false;
        settings.Settings.VisionFallbackEnabled = vision;
        var window = new ScreenshotResultWindow(
            new ScreenshotSelection(image, new Rect(0, 0, width, height)),
            services, services, settings, new HistoryService(), () => { }, writeClipboard)
        {
            Topmost = false,
            ShowActivated = false,
            Opacity = 0,
            FontFamily = new FontFamily("Microsoft YaHei UI")
        };
        ApplyPreviewTheme(window);
        return window;
    }

    [Fact]
    public void SearchDirectorySettings_ShowsUnavailablePathAndRetainsIt()
    {
        RunOnUiThread(() =>
        {
            var settings = new SettingsService();
            var path = Path.Combine(AppPaths.DataDirectory, "未连接的目录, space");
            settings.Settings.SearchDirectories.Add(path);
            settings.Save();
            var window = CreateSettingsWindow(new UiServices(), settings);
            try
            {
                window.Show();
                window.UpdateLayout();
                var list = (System.Windows.Controls.ListBox)window.FindName("SearchDirectoriesList");
                Assert.Contains(path, list.Items.Cast<string>());
                Assert.Contains("暂不可访问", ((TextBlock)window.FindName("SearchDirectoriesStatus")).Text);
                Assert.Contains(path, new SettingsService().Settings.SearchDirectories);
                SavePreview(FindParent<GroupBox>(list), "search-directory-settings.png");
            }
            finally { window.Close(); }
            return Task.CompletedTask;
        });
    }

    private static SettingsWindow CreateSettingsWindow(UiServices services, SettingsService? settings = null)
    {
        var window = new SettingsWindow(
            settings ?? new SettingsService(), new CredentialService($"Yijing.Tests/{Guid.NewGuid():N}"), services, services, services,
            new AutostartService(), new HistoryService(), _ => null)
        {
            ShowActivated = false,
            Opacity = 0,
            FontFamily = new FontFamily("Microsoft YaHei UI")
        };
        ((PasswordBox)window.FindName("ApiKeyPasswordBox")).Clear();
        ApplyPreviewTheme(window);
        return window;
    }

    private static T FindParent<T>(DependencyObject element) where T : DependencyObject
    {
        for (var parent = VisualTreeHelper.GetParent(element); parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            if (parent is T match)
                return match;
        }
        throw new InvalidOperationException($"No parent of type {typeof(T).Name}.");
    }

    private static void ApplyPreviewTheme(Window window)
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("YIJING_UI_PREVIEW_DIR")))
            return;
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Yijing.sln")))
            directory = directory.Parent;
        if (directory is null)
            throw new InvalidOperationException("Cannot find the application theme.");
        XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var document = XDocument.Load(Path.Combine(directory.FullName, "src", "Yijing", "App.xaml"));
        var resources = document.Root!.Element(presentation + "Application.Resources")!;
        var dictionary = new XElement(presentation + "ResourceDictionary",
            new XAttribute(XNamespace.Xmlns + "x", xaml), resources.Elements());
        window.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(dictionary.ToString()));
    }

    private static void SavePreview(FrameworkElement element, string name)
    {
        var directory = Environment.GetEnvironmentVariable("YIJING_UI_PREVIEW_DIR");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        Directory.CreateDirectory(directory);
        var width = (int)Math.Ceiling(element.ActualWidth);
        var height = (int)Math.Ceiling(element.ActualHeight);
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            drawing.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
            drawing.DrawRectangle(new VisualBrush(element), null, new Rect(0, 0, width, height));
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(Path.Combine(directory, name));
        encoder.Save(stream);
    }

    private static void RunOnUiThread(Func<Task> assertion)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            var directory = Path.Combine(Path.GetTempPath(), "yijing-tests", Guid.NewGuid().ToString("N"));
            AppPaths.SetDataDirectoryForTests(directory);
            var dispatcher = Dispatcher.CurrentDispatcher;
            dispatcher.BeginInvoke(new Action(async () =>
            {
                try
                {
                    await assertion();
                }
                catch (Exception ex)
                {
                    error = ex;
                }
                finally
                {
                    AppPaths.SetDataDirectoryForTests(null);
                    if (Directory.Exists(directory))
                        Directory.Delete(directory, true);
                    dispatcher.InvokeShutdown();
                }
            }));
            Dispatcher.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "The UI layout test did not finish.");
        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
    }

    private sealed class UiServices : IOcrService, ITranslationService, IFileSearchService
    {
        public IReadOnlyList<OcrBlock> Blocks { get; init; } = Array.Empty<OcrBlock>();
        public IReadOnlyList<TranslatedBlock> Translations { get; init; } = Array.Empty<TranslatedBlock>();
        public Func<CancellationToken, Task<string>> TranslateText { get; init; } = _ => Task.FromResult("你好，世界！");
        public Func<CancellationToken, Task<IReadOnlyList<TranslatedBlock>>>? TranslateBlocks { get; init; }
        public int TextCalls { get; private set; }
        public IReadOnlyList<string> AvailableLanguages => new[] { "zh-Hans-CN", "en-US" };
        public bool IsAvailable => true;
        public bool IsLanguageAvailable(string languageTag) => true;
        public Task<IReadOnlyList<OcrBlock>> RecognizeAsync(BitmapSource image, CancellationToken cancellationToken)
            => Task.FromResult(Blocks);
        public Task<string> TranslateTextAsync(string text, CancellationToken cancellationToken)
        {
            TextCalls++;
            return TranslateText(cancellationToken);
        }
        public Task<IReadOnlyList<TranslatedBlock>> TranslateBlocksAsync(IReadOnlyList<OcrBlock> blocks, CancellationToken cancellationToken)
            => TranslateBlocks?.Invoke(cancellationToken) ?? Task.FromResult(Translations);
        public Task<string> TranslateImageAsync(BitmapSource image, CancellationToken cancellationToken)
            => Task.FromResult("示例译文");
        public Task<IReadOnlyList<SearchHit>> SearchAsync(string query, bool useRegex, int limit, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<SearchHit>>(Array.Empty<SearchHit>());
        public bool TryLaunchEverything(out string message)
        {
            message = string.Empty;
            return true;
        }
    }
}
