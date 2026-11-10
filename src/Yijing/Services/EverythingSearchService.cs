using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Yijing.Models;

namespace Yijing.Services;

public sealed class EverythingSearchService : IFileSearchService
{
    private const uint RequestFileName = 0x00000001;
    private const uint RequestPath = 0x00000002;
    private const uint RequestFullPath = 0x00000004;
    private const uint RequestSize = 0x00000010;
    private const uint RequestDateModified = 0x00000040;
    private const uint SortDateModifiedDescending = 14;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public bool IsAvailable
    {
        get
        {
            try
            {
                if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "Everything64.dll")))
                    return false;
                var currentSession = Process.GetCurrentProcess().SessionId;
                var hasUserSessionInstance = Process.GetProcessesByName("Everything")
                    .Any(process => process.SessionId == currentSession);
                return EverythingNative.Everything_IsDBLoaded() || hasUserSessionInstance;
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
        var candidates = new[]
        {
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "Everything",
                "Everything.exe"),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                "Everything",
                "Everything.exe")
        };

        var executable = candidates.FirstOrDefault(File.Exists);
        if (executable is null)
        {
            message = "未找到 Everything，请先从 https://www.voidtools.com/downloads/ 安装。";
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(executable) { UseShellExecute = true });
            message = "已启动 Everything，请等待索引加载完成后重试。";
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error("Everything.Launch", ex);
            message = "启动 Everything 失败，请手动打开。";
            return false;
        }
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
                    2 => "Everything 未运行，或 IPC 服务不可用。请启动 Everything 后重试。",
                    1 => "Everything 返回内存错误。",
                    7 => "Everything 查询参数无效。",
                    _ => $"Everything 查询失败（错误 {error}）。"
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
    }
}
