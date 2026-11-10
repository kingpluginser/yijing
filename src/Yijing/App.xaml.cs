using System.Threading;
using System.Windows;

namespace Yijing;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstance;
    private TrayApplication? _tray;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _singleInstance = new Mutex(true, "Yijing.SingleInstance", out var created);
        if (!created)
        {
            System.Windows.MessageBox.Show(
                "译镜已经在运行。",
                "译镜",
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Information);
            Shutdown();
            return;
        }

        try
        {
            _tray = new TrayApplication(Dispatcher);
            _tray.Start();
        }
        catch (Exception ex)
        {
            Yijing.Services.Logger.Error("App.Startup", ex);
            System.Windows.MessageBox.Show(
                $"译镜启动失败：{ex.Message}",
                "译镜",
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
            Shutdown();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
