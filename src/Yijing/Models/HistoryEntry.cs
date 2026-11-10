namespace Yijing.Models;

public sealed class HistoryEntry
{
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
    public string SourceType { get; init; } = string.Empty;
    public string SourceText { get; init; } = string.Empty;
    public string TranslatedText { get; init; } = string.Empty;
}
