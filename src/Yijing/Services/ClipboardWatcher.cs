using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Yijing.Interop;

namespace Yijing.Services;

public sealed class ClipboardWatcher : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly NativeMethods.LowLevelKeyboardProc _callback;
    private IntPtr _hook;
    private long _lastCopyTick;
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

    public void Pause(TimeSpan duration) => _pausedUntil = DateTimeOffset.UtcNow + duration;

    public void Resume() => _pausedUntil = DateTimeOffset.MinValue;

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && (wParam == (IntPtr)NativeMethods.WmKeyDown || wParam == (IntPtr)NativeMethods.WmSysKeyDown))
        {
            var info = Marshal.PtrToStructure<NativeMethods.KbdLlHookStruct>(lParam);
            var controlDown = (NativeMethods.GetAsyncKeyState(NativeMethods.VkControl) & 0x8000) != 0;
            if (info.VkCode == NativeMethods.VkC && controlDown && !IsPaused)
            {
                var now = Environment.TickCount64;
                if (now - _lastCopyTick <= 600)
                {
                    _lastCopyTick = 0;
                    _dispatcher.BeginInvoke(() => DoubleCopy?.Invoke(this, EventArgs.Empty));
                }
                else
                {
                    _lastCopyTick = now;
                }
            }
        }

        return NativeMethods.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hook == IntPtr.Zero)
            return;
        NativeMethods.UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }
}
