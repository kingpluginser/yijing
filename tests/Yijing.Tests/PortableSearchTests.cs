using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Yijing.Services;

namespace Yijing.Tests;

public sealed class PortableSearchTests : IDisposable
{
    private readonly string _data = Path.Combine(Path.GetTempPath(), "yijing-search-tests", Guid.NewGuid().ToString("N"));
    public PortableSearchTests() => AppPaths.SetDataDirectoryForTests(_data);

    [Fact]
    public async Task NoDirectories_DoesNotLaunchOrBorrowDefault()
    {
        using var service = new EverythingSearchService(new SettingsService());
        Assert.Empty(await service.SearchAsync(" ", false, 100, CancellationToken.None));
        Assert.False(service.TryLaunchEverything(out var message));
        Assert.Contains("添加搜索目录", message);
        await Assert.ThrowsAsync<EverythingUnavailableException>(() => service.SearchAsync("ext:exe", false, 10, CancellationToken.None));
        Assert.Null(service.OwnedProcessId);
        Assert.False(File.Exists(AppPaths.EverythingConfigPath));
        service.Dispose();
        Assert.False(service.TryLaunchEverything(out _));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => service.SearchAsync("x", false, 10, CancellationToken.None));
    }

    [Fact]
    public void Configuration_IsIdempotentAndExplicit()
    {
        Directory.CreateDirectory(AppPaths.EverythingDirectory);
        var folder = @"C:\测试 文件,目录";
        File.WriteAllLines(AppPaths.EverythingConfigPath, new[] { "[Everything]", "show_tray_icon=1",
            "ntfs_volume_guids=old", "search_history_enabled=0", "[Other]", "show_tray_icon=1" });
        EverythingSearchService.EnsureHiddenConfiguration(AppPaths.EverythingConfigPath, new[] { folder });
        var config = File.ReadAllLines(AppPaths.EverythingConfigPath);
        EverythingSearchService.EnsureHiddenConfiguration(AppPaths.EverythingConfigPath, new[] { folder });
        Assert.Equal(config, File.ReadAllLines(AppPaths.EverythingConfigPath));
        foreach (var value in new[] { "auto_include_fixed_volumes=0", "auto_include_fixed_refs_volumes=0",
            "ntfs_volume_guids=", "show_in_taskbar=0", "run_in_background=1" }) Assert.Contains(value, config);
        Assert.Contains(@"folders=""C:\\测试 文件,目录""", config);
        Assert.Equal(new[] { "[Other]", "show_tray_icon=1" }, config.TakeLast(2));
        var info = EverythingSearchService.CreateStartupInfo(@"C:\译镜 portable\Everything.exe", "local.ini", "local.db");
        Assert.False(info.UseShellExecute);
        Assert.True(info.CreateNoWindow);
        Assert.Equal(ProcessWindowStyle.Hidden, info.WindowStyle);
        Assert.Equal(new[] { "-first-instance", "-instance", "Yijing", "-startup", "-config", "local.ini", "-db", "local.db" }, info.ArgumentList);
    }

    [Fact]
    public async Task FolderIndex_SyntaxIsolationRestartAndUnavailableFolders()
    {
        Assert.Equal(IntPtr.Zero, FindWindowW(EverythingSearchService.WindowClass, null));
        var settings = new SettingsService();
        var folder = Path.Combine(_data, "中文 空格,目录");
        var second = Path.Combine(_data, "第二目录");
        var outside = Path.Combine(_data, "outside");
        foreach (var path in new[] { folder, second, outside }) Directory.CreateDirectory(path);
        var file = Path.Combine(folder, "yijing-portable-example.txt");
        var other = Path.Combine(second, "yijing-portable-second.txt");
        var excluded = Path.Combine(outside, "yijing-portable-excluded.txt");
        foreach (var path in new[] { file, other, excluded }) File.WriteAllText(path, "offline fixture");
        settings.Settings.SearchDirectories = new() { folder, second };
        settings.Save();
        Process? defaultProcess = null;
        var window = FindWindowW("EVERYTHING_TASKBAR_NOTIFICATION", null);
        var defaultConfig = Path.Combine(_data, "default.ini");
        if (window == IntPtr.Zero)
        {
            EverythingSearchService.EnsureHiddenConfiguration(defaultConfig, new[] { outside });
            var info = EverythingSearchService.CreateStartupInfo(Path.Combine(AppContext.BaseDirectory, "Everything.exe"), defaultConfig, Path.Combine(_data, "default.db"));
            info.ArgumentList.RemoveAt(2);
            info.ArgumentList.RemoveAt(1);
            defaultProcess = Process.Start(info)!;
            for (var i = 0; i < 100 && window == IntPtr.Zero; i++)
            {
                await Task.Delay(100);
                window = FindWindowW("EVERYTHING_TASKBAR_NOTIFICATION", null);
            }
        }
        Assert.NotEqual(IntPtr.Zero, window);
        GetWindowThreadProcessId(window, out var pid);
        var bytes = defaultProcess is null ? null : File.ReadAllBytes(defaultConfig);
        try
        {
            using (var service = new EverythingSearchService(settings))
            {
                await WaitForFile(service, "ext:txt yijing-portable", false, file);
                await WaitForFile(service, @"yijing-portable-.*\.txt$", true, other);
                var all = await service.SearchAsync("*yijing-portable-*", false, 100, CancellationToken.None);
                Assert.DoesNotContain(all, hit => hit.FullPath == excluded);
                Assert.Equal(2, all.Count);
                Assert.NotNull(service.OwnedProcessId);
                using var process = Process.GetProcessById(service.OwnedProcessId!.Value);
                Assert.Equal(IntPtr.Zero, process.MainWindowHandle);
                Assert.True(service.TryLaunchEverything(out _));
                Assert.Equal(process.Id, service.OwnedProcessId);
                settings.Settings.SearchDirectories.Remove(folder);
                settings.Save();
                await WaitForFile(service, "yijing-portable", false, other);
                Assert.Single(await service.SearchAsync("yijing-portable", false, 100, CancellationToken.None));
                settings.Settings.SearchDirectories.Add(folder);
                settings.Save();
                await WaitForFile(service, "yijing-portable", false, file);
            }
            Assert.True(new FileInfo(AppPaths.EverythingDatabasePath).Length > 0);
            using (var service = new EverythingSearchService(new SettingsService()))
                await WaitForFile(service, "yijing-portable-example.txt", false, file);
            settings.Settings.SearchDirectories.Remove(folder);
            settings.Save();
            using (var service = new EverythingSearchService(settings))
            {
                await WaitForFile(service, "yijing-portable", false, other);
                Assert.Single(await service.SearchAsync("yijing-portable", false, 100, CancellationToken.None));
                Directory.Delete(second, true);
                Assert.Contains("暂不可访问", service.Status);
                Assert.Contains(second, new SettingsService().Settings.SearchDirectories);
                settings.Settings.SearchDirectories.Clear();
                settings.Save();
                Assert.False(service.TryLaunchEverything(out _));
                Assert.Null(service.OwnedProcessId);
            }
            Assert.Equal(window, FindWindowW("EVERYTHING_TASKBAR_NOTIFICATION", null));
            GetWindowThreadProcessId(window, out var after);
            Assert.Equal(pid, after);
            if (bytes is not null) Assert.Equal(bytes, File.ReadAllBytes(defaultConfig));
        }
        finally
        {
            if (defaultProcess is not null)
            {
                PostMessageW(window, 0x0400, 4, 0);
                if (!defaultProcess.WaitForExit(10000)) defaultProcess.Kill();
                defaultProcess.Dispose();
            }
        }
    }

    private static async Task WaitForFile(EverythingSearchService service, string query, bool regex, string path)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        var attempts = 0;
        while (true)
        {
            var hits = await service.SearchAsync(query, regex, 100, timeout.Token);
            if (hits.Any(hit => hit.FullPath.Equals(path, StringComparison.OrdinalIgnoreCase))) return;
            if (++attempts == 300)
                throw new Exception("Query: " + query + " Results: " + string.Join(";", hits.Select(hit => hit.FullPath))
                    + " Config: " + File.ReadAllText(AppPaths.EverythingConfigPath));
            await Task.Delay(100, timeout.Token);
        }
    }

    public void Dispose()
    {
        AppPaths.SetDataDirectoryForTests(null);
        if (Directory.Exists(_data)) Directory.Delete(_data, true);
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowW(string className, string? name);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] private static extern bool PostMessageW(IntPtr window, uint message, nuint wParam, nint lParam);
}
