using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.IO;
using System.Threading;
using System.Windows.Interop;
using System.Windows.Threading;
using Yijing.Models;
using Yijing.Services;

namespace Yijing.Tests;

public sealed class HotkeyManagerTests
{
    [Fact]
    public void Register_ReportsAnOccupiedShortcut()
    {
        OnStaThread(() =>
        {
            using var reservation = new ShortcutReservation();
            var settings = reservation.CreateSettings();
            using var manager = new HotkeyManager();

            var error = manager.Register(settings);

            Assert.NotNull(error);
            Assert.Contains("截图翻译", error);
            Assert.Contains(settings.ScreenshotHotkey.ToString(), error);
            Assert.Contains("占用", error);
        });
    }

    [Fact]
    public void Register_FailedChangePreservesPreviouslyRegisteredShortcuts()
    {
        OnStaThread(() =>
        {
            using var reservation = new ShortcutReservation();
            var original = reservation.CreateSettings();
            reservation.Release();
            using var manager = new HotkeyManager();
            Assert.Null(manager.Register(original));

            using var conflict = new ShortcutReservation();
            var replacement = conflict.CreateSettings();
            Assert.NotNull(manager.Register(replacement));

            Assert.False(reservation.TryRegister(original.ScreenshotHotkey));
            Assert.False(reservation.TryRegister(original.SearchHotkey));
        });
    }

    [Fact]
    public void Register_FailedChangePreservesWorkingShortcutAfterPartialStartupFailure()
    {
        OnStaThread(() =>
        {
            using var reservation = new ShortcutReservation();
            var original = reservation.CreateSettings();
            reservation.Release();
            Assert.True(reservation.TryRegister(original.ScreenshotHotkey));
            using var manager = new HotkeyManager();
            Assert.NotNull(manager.Register(original));

            using var conflict = new ShortcutReservation();
            Assert.NotNull(manager.Register(conflict.CreateSettings()));

            Assert.False(reservation.TryRegister(original.SearchHotkey));
        });
    }

    [Fact]
    public void Register_AcceptsTheSameSettingsTwiceAndReleasesOnDispose()
    {
        OnStaThread(() =>
        {
            using var reservation = new ShortcutReservation();
            var settings = reservation.CreateSettings();
            reservation.Release();
            var manager = new HotkeyManager();
            try
            {
                Assert.Null(manager.Register(settings));
                Assert.Null(manager.Register(settings));
                Assert.False(reservation.TryRegister(settings.ScreenshotHotkey));
                Assert.False(reservation.TryRegister(settings.SearchHotkey));
            }
            finally
            {
                manager.Dispose();
            }

            Assert.True(reservation.TryRegister(settings.ScreenshotHotkey));
            Assert.True(reservation.TryRegister(settings.SearchHotkey));
        });
    }

    private static void OnStaThread(Action assertion)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            var dataDirectory = Path.Combine(Path.GetTempPath(), "yijing-tests", Guid.NewGuid().ToString("N"));
            AppPaths.SetDataDirectoryForTests(dataDirectory);
            try
            {
                assertion();
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                AppPaths.SetDataDirectoryForTests(null);
                if (Directory.Exists(dataDirectory))
                    Directory.Delete(dataDirectory, true);
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)), "The hotkey test did not complete.");
        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
    }

    private sealed class ShortcutReservation : IDisposable
    {
        private readonly HwndSource _source = new(new HwndSourceParameters("YijingHotkeyTest"));
        private readonly List<int> _ids = new();
        private int _nextId = 1;

        public AppSettings CreateSettings()
        {
            var gestures = new List<HotkeyGesture>();
            for (uint key = 0x70; key <= 0x7A && gestures.Count < 2; key++)
            {
                var gesture = new HotkeyGesture { Modifiers = 7, VirtualKey = key };
                if (TryRegister(gesture))
                    gestures.Add(gesture);
            }

            Assert.Equal(2, gestures.Count);
            return new AppSettings
            {
                ScreenshotHotkey = gestures[0],
                SearchHotkey = gestures[1]
            };
        }

        public bool TryRegister(HotkeyGesture gesture)
        {
            var id = _nextId++;
            if (!RegisterHotKey(_source.Handle, id, gesture.Modifiers | 0x4000, gesture.VirtualKey))
                return false;
            _ids.Add(id);
            return true;
        }

        public void Release()
        {
            foreach (var id in _ids)
                UnregisterHotKey(_source.Handle, id);
            _ids.Clear();
        }

        public void Dispose()
        {
            Release();
            _source.Dispose();
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr window, int id);
    }
}
