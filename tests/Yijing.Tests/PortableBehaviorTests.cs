using System.IO;
using Microsoft.Win32;
using System.Windows.Input;
using Yijing.Services;

namespace Yijing.Tests;

public sealed class PortableBehaviorTests
{
    [Theory]
    [InlineData(ModifierKeys.Control, false, false, true)]
    [InlineData(ModifierKeys.Control | ModifierKeys.Shift, false, false, false)]
    [InlineData(ModifierKeys.Control | ModifierKeys.Alt, false, false, false)]
    [InlineData(ModifierKeys.Control | ModifierKeys.Windows, false, false, false)]
    [InlineData(ModifierKeys.Control, true, false, false)]
    [InlineData(ModifierKeys.Control, false, true, false)]
    [InlineData(ModifierKeys.None, false, false, false)]
    public void GlobalCopy_TracksOnlyExternalUnmodifiedCtrlC(ModifierKeys modifiers, bool paused, bool ownWindow, bool expected)
    {
        Assert.Equal(expected, ClipboardWatcher.ShouldTrackCopy(modifiers, paused, ownWindow));
    }

    [Fact]
    public void Autostart_RepairsOnlyAnAlreadyEnabledEntryAfterMove()
    {
        var runKey = @"Software\Yijing.Tests\" + Guid.NewGuid().ToString("N");
        var path = @"C:\译镜 portable\Yijing.exe";
        var service = new AutostartService(runKey, () => path);
        try
        {
            service.RefreshEnabledPath();
            Assert.False(service.IsEnabled());
            Assert.Null(Registry.CurrentUser.OpenSubKey(runKey));
            service.SetEnabled(true);
            path = @"D:\移动后 path\Yijing.exe";
            service.RefreshEnabledPath();
            using var key = Registry.CurrentUser.OpenSubKey(runKey)!;
            Assert.Equal($"\"{path}\" --autostart", key.GetValue("Yijing"));
            service.SetEnabled(false);
            service.RefreshEnabledPath();
            Assert.False(service.IsEnabled());
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(runKey, false); }
    }

    [Fact]
    public void Settings_OldFilesDefaultToNoDirectoriesAndKeepUnavailablePaths()
    {
        var root = Path.Combine(Path.GetTempPath(), "yijing-tests", Guid.NewGuid().ToString("N"));
        AppPaths.SetDataDirectoryForTests(root);
        try
        {
            Directory.CreateDirectory(root);
            File.WriteAllText(AppPaths.SettingsPath, "{}");
            var settings = new SettingsService();
            Assert.Empty(settings.Settings.SearchDirectories);
            var missing = Path.Combine(root, "未连接 drive, space");
            settings.Settings.SearchDirectories.Add(missing);
            settings.Settings.SearchDirectories.Add(missing.ToUpperInvariant());
            settings.Save();
            Assert.Equal(missing, Assert.Single(new SettingsService().Settings.SearchDirectories));
        }
        finally
        {
            AppPaths.SetDataDirectoryForTests(null);
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void DoubleCopy_ExcludedCopiesBreakSequenceAndDoNotFire()
    {
        var gesture = new DoubleCopyGesture();
        Assert.False(gesture.Observe(true, 100));
        Assert.False(gesture.Observe(false, 200)); // Ctrl+Shift+C, app-owned, or paused copy
        Assert.False(gesture.Observe(true, 300));
        Assert.True(gesture.Observe(true, 500));
        Assert.False(gesture.Observe(true, 600));
        Assert.False(gesture.Observe(true, 1201));
        gesture.Reset();
        Assert.False(gesture.Observe(true, 1300));
        Assert.True(gesture.Observe(true, 1400));
    }
}
