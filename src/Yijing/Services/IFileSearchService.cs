using Yijing.Models;

namespace Yijing.Services;

public interface IFileSearchService
{
    Task<IReadOnlyList<SearchHit>> SearchAsync(string query, bool useRegex, int limit, CancellationToken cancellationToken);
    bool IsAvailable { get; }
    bool TryLaunchEverything(out string message);
    string Status => IsAvailable ? "文件搜索组件已就绪。" : "文件搜索组件未运行。";
}

public sealed class EverythingUnavailableException : Exception
{
    public EverythingUnavailableException(string message) : base(message) { }
}
