using System.Windows;

namespace Yijing.Models;

public sealed class OcrBlock
{
    public int Id { get; init; }
    public Rect Bounds { get; init; }
    public double LineHeight { get; init; }
    public string Text { get; init; } = string.Empty;
}
