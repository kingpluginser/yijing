using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Yijing.Services;
using Yijing.Windows;
using WpfRectangle = System.Windows.Shapes.Rectangle;

namespace Yijing.Tests;

public sealed class ScreenshotSelectionWindowTests
{
    [Fact]
    public void MouseDown_CapturesTheElementReceivingDragEvents()
    {
        WithWindow((window, grid) =>
        {
            grid.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
            {
                RoutedEvent = UIElement.MouseLeftButtonDownEvent
            });

            Assert.Same(grid, Mouse.Captured);
        });
    }

    [Fact]
    public void LostCapture_CancelsTheSelection()
    {
        WithWindow((window, grid) =>
        {
            grid.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
            {
                RoutedEvent = UIElement.MouseLeftButtonDownEvent
            });
            Mouse.Capture(null);

            var rectangle = (WpfRectangle)window.FindName("SelectionRectangle");
            Assert.Equal(Visibility.Collapsed, rectangle.Visibility);
        });
    }

    [Fact]
    public void SmallSelection_ReleasesCaptureAndAllowsAnotherSelection()
    {
        WithWindow((window, grid) =>
        {
            grid.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
            {
                RoutedEvent = UIElement.MouseLeftButtonDownEvent
            });
            grid.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
            {
                RoutedEvent = UIElement.MouseLeftButtonUpEvent
            });

            Assert.Null(Mouse.Captured);
            Assert.True(window.IsVisible);
            var rectangle = (WpfRectangle)window.FindName("SelectionRectangle");
            Assert.Equal(Visibility.Collapsed, rectangle.Visibility);

            grid.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
            {
                RoutedEvent = UIElement.MouseLeftButtonDownEvent
            });
            Assert.Same(grid, Mouse.Captured);
        });
    }

    [Fact]
    public void Escape_CompletesSelectionAndReleasesCapture()
    {
        WithWindow((window, grid) =>
        {
            var selection = window.ShowSelectionAsync();
            grid.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
            {
                RoutedEvent = UIElement.MouseLeftButtonDownEvent
            });
            window.RaiseEvent(new System.Windows.Input.KeyEventArgs(
                Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), 0, Key.Escape)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent
            });

            Assert.True(selection.IsCompletedSuccessfully);
            Assert.Null(selection.Result);
            Assert.Null(Mouse.Captured);
        });
    }

    private static void WithWindow(Action<ScreenshotSelectionWindow, Grid> assertion)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            ScreenshotSelectionWindow? window = null;
            try
            {
                var image = BitmapSource.Create(
                    320, 240, 96, 96, PixelFormats.Bgra32, null, new byte[320 * 240 * 4], 320 * 4);
                image.Freeze();
                window = new ScreenshotSelectionWindow(
                    new CapturedScreen(image, new System.Drawing.Rectangle(0, 0, 320, 240)))
                {
                    Width = 320,
                    Height = 240,
                    Left = 0,
                    Top = 0,
                    Topmost = false,
                    Opacity = 0
                };
                window.Show();
                window.UpdateLayout();
                Mouse.Synchronize();
                assertion(window, (Grid)window.FindName("RootGrid"));
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                window?.Close();
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)), "The window test did not complete.");
        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
    }
}
