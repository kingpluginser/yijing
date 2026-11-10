using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Yijing.Models;
using Yijing.Interop;

namespace Yijing.Services;

public sealed class HotkeyManager : IDisposable
{
    private const int ScreenshotId = 0x4101;
    private const int SearchId = 0x4102;
    private readonly HwndSource _source;
    private readonly Dictionary<int, HotkeyGesture> _registered = new();

    public event EventHandler? ScreenshotPressed;
    public event EventHandler? SearchPressed;

    public HotkeyManager()
    {
        var parameters = new HwndSourceParameters("YijingHotkeys")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0,
            ExtendedWindowStyle = 0
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
    }

    public string? Register(AppSettings settings)
    {
        if (_registered.TryGetValue(ScreenshotId, out var screenshot)
            && _registered.TryGetValue(SearchId, out var search)
            && SameGesture(screenshot, settings.ScreenshotHotkey)
            && SameGesture(search, settings.SearchHotkey))
            return null;

        var previous = _registered.ToArray();
        UnregisterAll();
        var error = RegisterAll(settings);
        if (error is not null && previous.Length > 0)
        {
            UnregisterAll();
            foreach (var entry in previous)
            {
                var name = entry.Key == ScreenshotId ? "截图翻译" : "文件搜索";
                var restoreError = RegisterOne(entry.Key, entry.Value, name);
                if (restoreError is not null)
                    error += $"；恢复原快捷键失败：{restoreError}";
            }
        }

        return error;
    }

    private string? RegisterAll(AppSettings settings)
    {
        var screenshotError = RegisterOne(ScreenshotId, settings.ScreenshotHotkey, "截图翻译");
        var searchError = RegisterOne(SearchId, settings.SearchHotkey, "文件搜索");
        var errors = new[] { screenshotError, searchError }.Where(error => error is not null).ToArray();
        return errors.Length == 0 ? null : string.Join("；", errors);
    }

    private static bool SameGesture(HotkeyGesture left, HotkeyGesture right)
        => left.Modifiers == right.Modifiers && left.VirtualKey == right.VirtualKey;

    private static HotkeyGesture CopyGesture(HotkeyGesture gesture)
        => new() { Modifiers = gesture.Modifiers, VirtualKey = gesture.VirtualKey };

    private string? RegisterOne(int id, HotkeyGesture gesture, string name)
    {
        var modifiers = gesture.Modifiers | NativeMethods.ModNoRepeat;
        if (NativeMethods.RegisterHotKey(_source.Handle, id, modifiers, gesture.VirtualKey))
        {
            _registered[id] = CopyGesture(gesture);
            return null;
        }

        var error = Marshal.GetLastWin32Error();
        Logger.Error("Hotkeys.Register", new Win32Exception(
            error, $"{name} {gesture}: {new Win32Exception(error).Message}"));
        return error == 1409
            ? $"{name}快捷键 {gesture} 已被其他程序占用，请更换快捷键。"
            : $"{name}快捷键 {gesture} 注册失败（错误 {error}）。";
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != NativeMethods.WmHotkey)
            return IntPtr.Zero;

        switch (wParam.ToInt32())
        {
            case ScreenshotId:
                ScreenshotPressed?.Invoke(this, EventArgs.Empty);
                handled = true;
                break;
            case SearchId:
                SearchPressed?.Invoke(this, EventArgs.Empty);
                handled = true;
                break;
        }

        return IntPtr.Zero;
    }

    private void UnregisterAll()
    {
        if (_source.Handle == IntPtr.Zero)
            return;
        foreach (var id in _registered.Keys)
            NativeMethods.UnregisterHotKey(_source.Handle, id);
        _registered.Clear();
    }

    public void Dispose()
    {
        UnregisterAll();
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }
}
