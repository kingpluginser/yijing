using Microsoft.Win32;

namespace Yijing.Services;

public sealed class AutostartService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Yijing";
    private readonly string _runKey;
    private readonly Func<string?> _executable;

    public AutostartService() : this(RunKey, () => Environment.ProcessPath) { }

    internal AutostartService(string runKey, Func<string?> executable)
    {
        _runKey = runKey;
        _executable = executable;
    }

    public void RefreshEnabledPath()
    {
        if (IsEnabled())
            SetEnabled(true);
    }

    public bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(_runKey, false);
        return key?.GetValue(ValueName) is string value && !string.IsNullOrWhiteSpace(value);
    }

    public void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(_runKey, true)
            ?? throw new InvalidOperationException("无法打开开机启动注册表项。");

        if (!enabled)
        {
            key.DeleteValue(ValueName, false);
            return;
        }

        var executable = _executable();
        if (string.IsNullOrWhiteSpace(executable))
            throw new InvalidOperationException("无法确定当前程序路径。");

        key.SetValue(ValueName, $"\"{executable}\" --autostart", RegistryValueKind.String);
    }
}
