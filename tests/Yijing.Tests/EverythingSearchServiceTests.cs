using System.Diagnostics;
using Yijing.Services;
using System.IO;

namespace Yijing.Tests;

public sealed class EverythingSearchServiceTests : IDisposable
{
    private readonly string _dataDirectory =
        Path.Combine(Path.GetTempPath(), "yijing-everything-tests", Guid.NewGuid().ToString("N"));

    public EverythingSearchServiceTests()
    {
        AppPaths.SetDataDirectoryForTests(_dataDirectory);
    }

    [Fact]
    public async Task SearchAsync_ReturnsEmptyForBlankQuery()
    {
        using var service = new EverythingSearchService();
        var results = await service.SearchAsync("   ", false, 100, CancellationToken.None);
        Assert.Empty(results);
    }

    [Fact]
    public void IsAvailable_DoesNotThrow()
    {
        using var service = new EverythingSearchService();
        _ = service.IsAvailable;
    }

    [Fact]
    public void EnsureHiddenConfiguration_DisablesTaskbarAndTrayIcons()
    {
        Directory.CreateDirectory(AppPaths.EverythingDirectory);
        File.WriteAllLines(AppPaths.EverythingConfigPath, new[]
        {
            "[Everything]",
            "show_in_taskbar=1",
            "show_tray_icon=1",
            "run_in_background=0",
            "search_history_enabled=0",
            "[Other]",
            "show_tray_icon=1"
        });

        EverythingSearchService.EnsureHiddenConfiguration(AppPaths.EverythingConfigPath);
        var configuration = File.ReadAllLines(AppPaths.EverythingConfigPath);
        EverythingSearchService.EnsureHiddenConfiguration(AppPaths.EverythingConfigPath);

        Assert.Equal(configuration, File.ReadAllLines(AppPaths.EverythingConfigPath));
        Assert.Contains("show_in_taskbar=0", configuration);
        Assert.Contains("show_tray_icon=0", configuration);
        Assert.Contains("run_in_background=1", configuration);
        Assert.Contains("search_history_enabled=0", configuration);
        Assert.Single(configuration, line => line.StartsWith("show_in_taskbar=", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(new[] { "[Other]", "show_tray_icon=1" }, configuration.TakeLast(2));
    }

    [Fact]
    public void EnsureHiddenConfiguration_CreatesSectionForNewFile()
    {
        Directory.CreateDirectory(AppPaths.EverythingDirectory);

        EverythingSearchService.EnsureHiddenConfiguration(AppPaths.EverythingConfigPath);

        var configuration = File.ReadAllLines(AppPaths.EverythingConfigPath);
        Assert.Equal("[Everything]", configuration[0]);
        Assert.Contains("show_in_taskbar=0", configuration);
        Assert.Contains("show_tray_icon=0", configuration);
        Assert.Contains("run_in_background=1", configuration);
    }

    [Fact]
    public void CreateStartupInfo_UsesHiddenFirstInstanceWithPerUserPaths()
    {
        var info = EverythingSearchService.CreateStartupInfo(
            @"C:\Yijing\Everything.exe",
            @"C:\Users\User\AppData\Local\Yijing\Everything\Everything.ini",
            @"C:\Users\User\AppData\Local\Yijing\Everything\Everything.db");

        Assert.Equal(@"C:\Yijing", info.WorkingDirectory);
        Assert.False(info.UseShellExecute);
        Assert.True(info.CreateNoWindow);
        Assert.Equal(ProcessWindowStyle.Hidden, info.WindowStyle);
        Assert.Equal(new[]
        {
            "-first-instance",
            "-startup",
            "-config",
            @"C:\Users\User\AppData\Local\Yijing\Everything\Everything.ini",
            "-db",
            @"C:\Users\User\AppData\Local\Yijing\Everything\Everything.db"
        }, info.ArgumentList);
    }

    [Fact]
    public async Task SearchAsync_SupportsInstalledEverythingQuery()
    {
        using var service = new EverythingSearchService();
        if (!service.IsAvailable)
            return;

        var extensionResults = await service.SearchAsync("ext:exe", false, 5, CancellationToken.None);
        var regexResults = await service.SearchAsync(@".*\.dll$", true, 5, CancellationToken.None);

        Assert.NotNull(extensionResults);
        Assert.NotNull(regexResults);
    }

    [Fact]
    public async Task Dispose_PreventsLaunchingAnotherProcess()
    {
        using var service = new EverythingSearchService();
        service.Dispose();

        Assert.False(service.TryLaunchEverything(out _));
        Assert.Null(service.OwnedProcessId);
        await Assert.ThrowsAsync<ObjectDisposedException>(
            () => service.SearchAsync("ext:exe", false, 5, CancellationToken.None));
        Assert.False(File.Exists(AppPaths.EverythingConfigPath));
    }

    [Fact]
    public async Task SearchAsync_AutoStartsHiddenComponentAndPreservesDatabaseOnExit()
    {
        using var service = new EverythingSearchService();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        if (service.IsAvailable)
        {
            var results = await service.SearchAsync("ext:exe", false, 5, timeout.Token);
            Assert.NotNull(results);
            Assert.Null(service.OwnedProcessId);
            Assert.False(File.Exists(AppPaths.EverythingConfigPath));
            service.Dispose();
            using var check = new EverythingSearchService();
            Assert.True(check.IsAvailable);
            return;
        }

        var indexDirectory = Path.Combine(_dataDirectory, "Index");
        var escapedIndexDirectory = indexDirectory.Replace("\\", "\\\\");
        Directory.CreateDirectory(indexDirectory);
        var fileName = $"yijing-search-{Guid.NewGuid():N}.txt";
        var filePath = Path.Combine(indexDirectory, fileName);
        File.WriteAllText(filePath, "Yijing file search integration test.");
        Directory.CreateDirectory(AppPaths.EverythingDirectory);
        // A small folder index keeps this test independent of NTFS privileges and installed services.
        File.WriteAllLines(AppPaths.EverythingConfigPath, new[]
        {
            "[Everything]",
            "auto_include_fixed_volumes=0",
            "auto_include_fixed_refs_volumes=0",
            $"folders=\"{escapedIndexDirectory}\""
        });

        var matches = await service.SearchAsync(fileName, false, 5, timeout.Token);

        Assert.Contains(matches, result => result.FullPath.Equals(filePath, StringComparison.OrdinalIgnoreCase));
        var extensionMatches = await service.SearchAsync($"ext:txt {fileName}", false, 5, timeout.Token);
        Assert.Contains(extensionMatches, result => result.FullPath.Equals(filePath, StringComparison.OrdinalIgnoreCase));
        var regexMatches = await service.SearchAsync(@"yijing-search-.*\.txt$", true, 5, timeout.Token);
        Assert.Contains(regexMatches, result => result.FullPath.Equals(filePath, StringComparison.OrdinalIgnoreCase));
        Assert.True(service.IsAvailable);
        Assert.NotNull(service.OwnedProcessId);
        using var process = Process.GetProcessById(service.OwnedProcessId!.Value);
        Assert.Equal(IntPtr.Zero, process.MainWindowHandle);
        Assert.True(service.TryLaunchEverything(out _));
        Assert.Equal(process.Id, service.OwnedProcessId);

        using (var borrower = new EverythingSearchService())
        {
            var reused = await borrower.SearchAsync(fileName, false, 5, timeout.Token);
            Assert.Contains(reused, result => result.FullPath.Equals(filePath, StringComparison.OrdinalIgnoreCase));
            Assert.Null(borrower.OwnedProcessId);
        }
        Assert.True(service.IsAvailable);
        Assert.False(process.HasExited);

        service.Dispose();

        Assert.True(process.HasExited);
        Assert.True(File.Exists(AppPaths.EverythingDatabasePath));
        Assert.True(new FileInfo(AppPaths.EverythingDatabasePath).Length > 0);
        var savedConfiguration = File.ReadAllLines(AppPaths.EverythingConfigPath);
        Assert.Contains("show_in_taskbar=0", savedConfiguration);
        Assert.Contains("show_tray_icon=0", savedConfiguration);
        Assert.Contains("run_in_background=1", savedConfiguration);

        using var restarted = new EverythingSearchService();
        var restored = await restarted.SearchAsync(fileName, false, 5, timeout.Token);
        Assert.Contains(restored, result => result.FullPath.Equals(filePath, StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(restarted.OwnedProcessId);
    }

    public void Dispose()
    {
        AppPaths.SetDataDirectoryForTests(null);
        if (Directory.Exists(_dataDirectory))
        {
            Directory.Delete(_dataDirectory, recursive: true);
        }
    }
}
