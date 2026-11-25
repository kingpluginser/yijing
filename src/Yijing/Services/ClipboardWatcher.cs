using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using System.Windows.Input;
using Yijing.Interop;

namespace Yijing.Services;

public sealed class ClipboardWatcher : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly NativeMethods.LowLevelKeyboardProc _callback;
    private IntPtr _hook;
    private readonly DoubleCopyGesture _gesture = new();
    private bool _copyKeyDown;
    private DateTimeOffset _pausedUntil;

    public event EventHandler? DoubleCopy;

    public bool IsPaused => DateTimeOffset.UtcNow < _pausedUntil;

    public ClipboardWatcher(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _callback = HookCallback;
        _hook = NativeMethods.SetWindowsHookEx(
            NativeMethods.WhKeyboardLl,
            _callback,
            NativeMethods.GetModuleHandle(null),
            0);
        if (_hook == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "无法安装剪贴板快捷键监听。");
    }

    public void Pause(TimeSpan duration)
    {
        _gesture.Reset();
        _pausedUntil = DateTimeOffset.UtcNow + duration;
    }

    public void Resume() => _pausedUntil = DateTimeOffset.MinValue;

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var info = Marshal.PtrToStructure<NativeMethods.KbdLlHookStruct>(lParam);
            if (info.VkCode == NativeMethods.VkC)
            {
                if (wParam == (IntPtr)NativeMethods.WmKeyUp || wParam == (IntPtr)NativeMethods.WmSysKeyUp)
                    _copyKeyDown = false;
                else if (!_copyKeyDown && (wParam == (IntPtr)NativeMethods.WmKeyDown || wParam == (IntPtr)NativeMethods.WmSysKeyDown))
                {
                    _copyKeyDown = true;
                    NativeMethods.GetWindowThreadProcessId(NativeMethods.GetForegroundWindow(), out var foregroundProcess);
                    var modifiers = ModifierKeys.None;
                    if (IsDown(NativeMethods.VkControl)) modifiers |= ModifierKeys.Control;
                    if (IsDown(NativeMethods.VkShift)) modifiers |= ModifierKeys.Shift;
                    if (IsDown(NativeMethods.VkAlt)) modifiers |= ModifierKeys.Alt;
                    if (IsDown(NativeMethods.VkLWin) || IsDown(NativeMethods.VkRWin)) modifiers |= ModifierKeys.Windows;
                    var eligible = ShouldTrackCopy(modifiers, IsPaused, foregroundProcess == Environment.ProcessId);
                    if (_gesture.Observe(eligible, Environment.TickCount64))
                        _dispatcher.BeginInvoke(() => DoubleCopy?.Invoke(this, EventArgs.Empty));
                }
            }
        }

        return NativeMethods.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private static bool IsDown(int key) => (NativeMethods.GetAsyncKeyState(key) & 0x8000) != 0;

    internal static bool ShouldTrackCopy(ModifierKeys modifiers, bool paused, bool isAppWindow) =>
        modifiers == ModifierKeys.Control && !paused && !isAppWindow;

    public void Dispose()
    {
        if (_hook == IntPtr.Zero)
            return;
        NativeMethods.UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }
}

internal sealed class DoubleCopyGesture
{
    private long? _lastCopyTick;

    public void Reset() => _lastCopyTick = null;

    public bool Observe(bool eligible, long now)
    {
        if (!eligible)
        {
            Reset();
            return false;
        }
        if (_lastCopyTick is long last && now - last is >= 0 and <= 600)
        {
            Reset();
            return true;
        }
        _lastCopyTick = now;
        return false;
    }
}
