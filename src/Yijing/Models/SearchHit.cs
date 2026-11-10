namespace Yijing.Models;

public sealed class SearchHit
{
    public string Name { get; init; } = string.Empty;
    public string FullPath { get; init; } = string.Empty;
    public long Size { get; init; }
    public DateTimeOffset? ModifiedAt { get; init; }
    public bool IsFolder { get; init; }
}
