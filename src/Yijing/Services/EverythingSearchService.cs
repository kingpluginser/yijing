using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Yijing.Models;

namespace Yijing.Services;

public sealed class EverythingSearchService : IFileSearchService, IDisposable
{
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(20);
    private const uint RequestFileName = 0x00000001;
    private const uint RequestPath = 0x00000002;
    private const uint RequestFullPath = 0x00000004;
    private const uint RequestSize = 0x00000010;
    private const uint RequestDateModified = 0x00000040;
    private const uint SortDateModifiedDescending = 14;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _processLock = new();
    private Process? _ownedProcess;
    private volatile bool _disposed;
    internal int? OwnedProcessId
    {
        get
        {
            lock (_processLock)
                return _ownedProcess is { HasExited: false } process ? process.Id : null;
        }
    }

    public bool IsAvailable
    {
        get
        {
            try
            {
                if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "Everything64.dll")))
                    return false;
                return EverythingNative.Everything_IsDBLoaded();
            }
            catch (Exception ex)
            {
                Logger.Error("Everything.Availability", ex);
                return false;
            }
        }
    }

    public async Task<IReadOnlyList<SearchHit>> SearchAsync(
        string query,
        bool useRegex,
        int limit,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query))
            return Array.Empty<SearchHit>();

        await _gate.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            await EnsureRunningAsync(cancellationToken);
            return await Task.Run(
                () => SearchCore(query.Trim(), useRegex, Math.Clamp(limit, 1, 100), cancellationToken),
                cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public bool TryLaunchEverything(out string message)
    {
        if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "Everything64.dll")))
        {
            message = "译镜内置搜索接口缺失，请重新解压完整的译镜便携包。";
            return false;
        }

        try
        {
            lock (_processLock)
            {
                if (_disposed)
                {
                    message = "文件搜索组件已关闭。";
                    return false;
                }

                if (EverythingNative.Everything_IsDBLoaded())
                {
                    message = "文件搜索组件已就绪。";
                    return true;
                }

                if (_ownedProcess is { HasExited: false }
                    || EverythingNative.FindWindowW("EVERYTHING_TASKBAR_NOTIFICATION", null) != IntPtr.Zero)
                {
                    message = "文件搜索组件已在后台启动，正在建立索引。";
                    return true;
                }

                var executable = Path.Combine(AppContext.BaseDirectory, "Everything.exe");
                if (!File.Exists(executable))
                {
                    message = "译镜内置文件搜索组件缺失，请重新解压完整的译镜便携包。";
                    return false;
                }

                _ownedProcess?.Dispose();
                _ownedProcess = null;
                AppPaths.Ensure();
                Directory.CreateDirectory(AppPaths.EverythingDirectory);
                EnsureHiddenConfiguration(AppPaths.EverythingConfigPath);

                var startInfo = CreateStartupInfo(
                    executable,
                    AppPaths.EverythingConfigPath,
                    AppPaths.EverythingDatabasePath);
                _ownedProcess = Process.Start(startInfo);
                if (_ownedProcess is null)
                {
                    message = "启动文件搜索组件失败。";
                    return false;
                }

                message = "已在后台启动文件搜索组件，首次启动可能需要建立索引。";
                return true;
            }
        }
        catch (Exception ex)
        {
            Logger.Error("Everything.Launch", ex);
            message = "启动文件搜索组件失败。";
            return false;
        }
    }

    internal static ProcessStartInfo CreateStartupInfo(string executable, string configPath, string databasePath)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            WorkingDirectory = Path.GetDirectoryName(executable)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        startInfo.ArgumentList.Add("-first-instance");
        startInfo.ArgumentList.Add("-startup");
        startInfo.ArgumentList.Add("-config");
        startInfo.ArgumentList.Add(configPath);
        startInfo.ArgumentList.Add("-db");
        startInfo.ArgumentList.Add(databasePath);
        return startInfo;
    }

    private async Task EnsureRunningAsync(CancellationToken cancellationToken)
    {
        if (IsAvailable)
            return;

        if (!TryLaunchEverything(out var message))
            throw new EverythingUnavailableException(message);

        var deadline = DateTime.UtcNow + StartupTimeout;
        while (DateTime.UtcNow < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (EverythingNative.Everything_IsDBLoaded())
                return;
            await Task.Delay(100, cancellationToken);
        }

        throw new EverythingUnavailableException("文件搜索组件正在建立索引，请稍后重试。");
    }

    internal static void EnsureHiddenConfiguration(string path)
    {
        var lines = File.Exists(path)
            ? File.ReadAllLines(path).ToList()
            : new List<string>();
        if (!lines.Any(line => line.Trim().Equals("[Everything]", StringComparison.OrdinalIgnoreCase)))
            lines.Insert(0, "[Everything]");

        SetIniValue(lines, "show_in_taskbar", "0");
        SetIniValue(lines, "show_tray_icon", "0");
        SetIniValue(lines, "run_in_background", "1");
        SetIniValue(lines, "check_for_updates_on_startup", "0");
        File.WriteAllLines(path, lines);
    }

    private static void SetIniValue(List<string> lines, string key, string value)
    {
        var prefix = key + "=";
        var index = lines.FindIndex(line => line.Trim().Equals("[Everything]", StringComparison.OrdinalIgnoreCase)) + 1;
        for (; index < lines.Count; index++)
        {
            if (lines[index].TrimStart().StartsWith('['))
                break;
            if (lines[index].TrimStart().StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                lines[index] = prefix + value;
                return;
            }
        }

        lines.Insert(index, prefix + value);
    }

    private static IReadOnlyList<SearchHit> SearchCore(
        string query,
        bool useRegex,
        int limit,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            EverythingNative.Everything_SetSearchW(query);
            EverythingNative.Everything_SetMatchPath(true);
            EverythingNative.Everything_SetRegex(useRegex);
            EverythingNative.Everything_SetMax((uint)limit);
            EverythingNative.Everything_SetSort(SortDateModifiedDescending);
            EverythingNative.Everything_SetRequestFlags(
                RequestFileName | RequestPath | RequestFullPath | RequestSize | RequestDateModified);

            if (!EverythingNative.Everything_QueryW(true))
            {
                var error = EverythingNative.Everything_GetLastError();
                throw new EverythingUnavailableException(error switch
                {
                    2 => "文件搜索组件未就绪，请稍后重试。",
                    1 => "文件搜索组件内存不足。",
                    7 => "搜索参数无效。",
                    _ => $"文件搜索组件查询失败（错误 {error}）。"
                });
            }

            cancellationToken.ThrowIfCancellationRequested();
            var total = EverythingNative.Everything_GetNumResults();
            var count = (int)Math.Min(total, (uint)limit);
            var results = new List<SearchHit>(count);
            for (var index = 0; index < count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var namePointer = EverythingNative.Everything_GetResultFileNameW((uint)index);
                var name = namePointer == IntPtr.Zero
                    ? string.Empty
                    : Marshal.PtrToStringUni(namePointer) ?? string.Empty;

                var pathBuffer = new StringBuilder(32768);
                EverythingNative.Everything_GetResultFullPathNameW(
                    (uint)index,
                    pathBuffer,
                    (uint)pathBuffer.Capacity);
                var fullPath = pathBuffer.ToString();
                if (string.IsNullOrWhiteSpace(fullPath))
                    continue;

                if (string.IsNullOrWhiteSpace(name))
                    name = Path.GetFileName(fullPath);

                EverythingNative.Everything_GetResultSize((uint)index, out var size);
                DateTimeOffset? modified = null;
                if (EverythingNative.Everything_GetResultDateModified((uint)index, out var fileTime))
                {
                    try
                    {
                        modified = new DateTimeOffset(DateTime.FromFileTimeUtc(fileTime).ToLocalTime());
                    }
                    catch
                    {
                        modified = null;
                    }
                }

                results.Add(new SearchHit
                {
                    Name = name,
                    FullPath = fullPath,
                    Size = size,
                    ModifiedAt = modified,
                    IsFolder = EverythingNative.Everything_IsFolderResult((uint)index)
                });
            }

            return results;
        }
        catch (DllNotFoundException ex)
        {
            throw new EverythingUnavailableException(
                $"找不到 Everything64.dll。{ex.Message}");
        }
        catch (EntryPointNotFoundException ex)
        {
            throw new EverythingUnavailableException(
                $"Everything SDK 版本不兼容。{ex.Message}");
        }
    }

    private static class EverythingNative
    {
        private const string Dll = "Everything64.dll";

        [DllImport(Dll, CharSet = CharSet.Unicode)]
        internal static extern void Everything_SetSearchW(string search);

        [DllImport(Dll)]
        internal static extern void Everything_SetMatchPath(bool enable);

        [DllImport(Dll)]
        internal static extern void Everything_SetRegex(bool enable);

        [DllImport(Dll)]
        internal static extern void Everything_SetMax(uint max);

        [DllImport(Dll)]
        internal static extern void Everything_SetSort(uint sort);

        [DllImport(Dll)]
        internal static extern void Everything_SetRequestFlags(uint flags);

        [DllImport(Dll)]
        internal static extern bool Everything_QueryW(bool wait);

        [DllImport(Dll)]
        internal static extern uint Everything_GetNumResults();

        [DllImport(Dll, CharSet = CharSet.Unicode)]
        internal static extern IntPtr Everything_GetResultFileNameW(uint index);

        [DllImport(Dll, CharSet = CharSet.Unicode)]
        internal static extern uint Everything_GetResultFullPathNameW(
            uint index,
            StringBuilder buffer,
            uint bufferSize);

        [DllImport(Dll)]
        internal static extern bool Everything_GetResultSize(uint index, out long size);

        [DllImport(Dll)]
        internal static extern bool Everything_GetResultDateModified(uint index, out long fileTime);

        [DllImport(Dll)]
        internal static extern bool Everything_IsFolderResult(uint index);

        [DllImport(Dll)]
        internal static extern bool Everything_IsDBLoaded();

        [DllImport(Dll)]
        internal static extern uint Everything_GetLastError();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern IntPtr FindWindowW(string className, string? windowName);

        [DllImport("user32.dll")]
        internal static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool PostMessageW(IntPtr window, uint message, nuint wParam, nint lParam);
    }

    public void Dispose()
    {
        lock (_processLock)
        {
            _disposed = true;
            if (_ownedProcess is null)
                return;

            try
            {
                if (!_ownedProcess.HasExited)
                {
                    var window = EverythingNative.FindWindowW("EVERYTHING_TASKBAR_NOTIFICATION", null);
                    EverythingNative.GetWindowThreadProcessId(window, out var processId);
                    if (window != IntPtr.Zero && processId == _ownedProcess.Id)
                    {
                        // The official IPC exit command saves the database before shutting down.
                        EverythingNative.PostMessageW(window, 0x0400, 4, 0);
                    }

                    if (!_ownedProcess.WaitForExit(10000))
                    {
                        _ownedProcess.Kill();
                        _ownedProcess.WaitForExit(5000);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Everything.Stop", ex);
            }
            finally
            {
                _ownedProcess.Dispose();
                _ownedProcess = null;
            }
        }
    }
}
