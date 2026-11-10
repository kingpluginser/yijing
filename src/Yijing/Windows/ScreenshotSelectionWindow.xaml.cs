using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Yijing.Services;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;
using WpfMouseEventArgs = System.Windows.Input.MouseEventArgs;
using WpfPoint = System.Windows.Point;

namespace Yijing.Windows;

public sealed record ScreenshotSelection(BitmapSource Image, Rect ScreenRect);

public partial class ScreenshotSelectionWindow : Window
{
    private readonly CapturedScreen _captured;
    private readonly TaskCompletionSource<ScreenshotSelection?> _completion =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private WpfPoint _start;
    private bool _selecting;
    private bool _completed;

    public ScreenshotSelectionWindow(CapturedScreen captured)
    {
        InitializeComponent();
        _captured = captured;
        ScreenshotImage.Source = captured.Image;
        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;
        Closed += (_, _) =>
        {
            if (!_completed)
                _completion.TrySetResult(null);
        };
    }

    public Task<ScreenshotSelection?> ShowSelectionAsync()
    {
        Show();
        Activate();
        Focus();
        return _completion.Task;
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!RootGrid.CaptureMouse())
            return;

        _start = e.GetPosition(RootGrid);
        _selecting = true;
        SelectionRectangle.Visibility = Visibility.Visible;
        System.Windows.Controls.Canvas.SetLeft(SelectionRectangle, _start.X);
        System.Windows.Controls.Canvas.SetTop(SelectionRectangle, _start.Y);
        SelectionRectangle.Width = 0;
        SelectionRectangle.Height = 0;
        e.Handled = true;
    }

    private void OnMouseMove(object sender, WpfMouseEventArgs e)
    {
        if (!_selecting)
            return;

        var current = e.GetPosition(RootGrid);
        var left = Math.Min(_start.X, current.X);
        var top = Math.Min(_start.Y, current.Y);
        var width = Math.Abs(current.X - _start.X);
        var height = Math.Abs(current.Y - _start.Y);
        System.Windows.Controls.Canvas.SetLeft(SelectionRectangle, left);
        System.Windows.Controls.Canvas.SetTop(SelectionRectangle, top);
        SelectionRectangle.Width = width;
        SelectionRectangle.Height = height;
        e.Handled = true;
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_selecting)
            return;

        _selecting = false;
        RootGrid.ReleaseMouseCapture();
        e.Handled = true;
        var current = e.GetPosition(RootGrid);
        var left = Math.Min(_start.X, current.X);
        var top = Math.Min(_start.Y, current.Y);
        var width = Math.Abs(current.X - _start.X);
        var height = Math.Abs(current.Y - _start.Y);
        if (width < 8 || height < 8)
        {
            HintText.Text = "区域太小，请重新拖动选择";
            SelectionRectangle.Visibility = Visibility.Collapsed;
            return;
        }

        var scaleX = _captured.Image.PixelWidth / Math.Max(1, RootGrid.ActualWidth);
        var scaleY = _captured.Image.PixelHeight / Math.Max(1, RootGrid.ActualHeight);
        var pixelX = (int)Math.Round(left * scaleX);
        var pixelY = (int)Math.Round(top * scaleY);
        var pixelWidth = (int)Math.Round(width * scaleX);
        var pixelHeight = (int)Math.Round(height * scaleY);
        pixelX = Math.Clamp(pixelX, 0, Math.Max(0, _captured.Image.PixelWidth - 1));
        pixelY = Math.Clamp(pixelY, 0, Math.Max(0, _captured.Image.PixelHeight - 1));
        pixelWidth = Math.Clamp(pixelWidth, 1, _captured.Image.PixelWidth - pixelX);
        pixelHeight = Math.Clamp(pixelHeight, 1, _captured.Image.PixelHeight - pixelY);

        var cropped = new CroppedBitmap(
            _captured.Image,
            new Int32Rect(pixelX, pixelY, pixelWidth, pixelHeight));
        cropped.Freeze();

        var screenRect = new Rect(
            _captured.Bounds.Left + pixelX,
            _captured.Bounds.Top + pixelY,
            pixelWidth,
            pixelHeight);
        _completed = true;
        _completion.TrySetResult(new ScreenshotSelection(cropped, screenRect));
        Close();
    }

    private void OnLostMouseCapture(object sender, WpfMouseEventArgs e)
    {
        if (!_selecting)
            return;

        _selecting = false;
        SelectionRectangle.Visibility = Visibility.Collapsed;
    }

    private void OnPreviewKeyDown(object sender, WpfKeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;
        _completed = true;
        _completion.TrySetResult(null);
        Close();
        e.Handled = true;
    }
}
