using Yijing.Models;

namespace Yijing.Services;

public interface IFileSearchService
{
    Task<IReadOnlyList<SearchHit>> SearchAsync(string query, bool useRegex, int limit, CancellationToken cancellationToken);
    bool IsAvailable { get; }
    bool TryLaunchEverything(out string message);
}

public sealed class EverythingUnavailableException : Exception
{
    public EverythingUnavailableException(string message) : base(message) { }
}
