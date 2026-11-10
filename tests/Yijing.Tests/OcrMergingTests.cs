using System.Windows;
using Yijing.Services;

namespace Yijing.Tests;

public sealed class OcrMergingTests
{
    [Fact]
    public void MergeLines_PrefersEnglishForNonCjkLine()
    {
        var chinese = new List<WindowsOcrService.LineCandidate>
        {
            new(new Rect(20, 20, 120, 24), "Hel1o", true)
        };
        var english = new List<WindowsOcrService.LineCandidate>
        {
            new(new Rect(20, 20, 120, 24), "Hello", false)
        };

        var merged = WindowsOcrService.MergeLines(chinese, english);

        Assert.Single(merged);
        Assert.Equal("Hello", merged[0].Text);
        Assert.False(merged[0].IsChinese);
    }

    [Fact]
    public void MergeLines_KeepsChineseForCjkLine()
    {
        var chinese = new List<WindowsOcrService.LineCandidate>
        {
            new(new Rect(20, 20, 120, 24), "你好", true)
        };
        var english = new List<WindowsOcrService.LineCandidate>
        {
            new(new Rect(20, 20, 120, 24), "nk", false)
        };

        var merged = WindowsOcrService.MergeLines(chinese, english);

        Assert.Single(merged);
        Assert.Equal("你好", merged[0].Text);
    }

    [Fact]
    public void BuildBlocks_GroupsNearbyLines()
    {
        var lines = new List<WindowsOcrService.LineCandidate>
        {
            new(new Rect(10, 10, 100, 20), "first line", true),
            new(new Rect(10, 34, 100, 20), "second line", true),
            new(new Rect(10, 120, 100, 20), "far line", true)
        };

        var blocks = WindowsOcrService.BuildBlocks(lines);

        Assert.Equal(2, blocks.Count);
        Assert.All(blocks, block => Assert.Equal(20, block.LineHeight));
        Assert.Equal(string.Join(Environment.NewLine, new[] { "first line", "second line" }), blocks.First().Text);
        Assert.Contains("first line", blocks[0].Text);
        Assert.Contains("second line", blocks[0].Text);
        Assert.Equal("far line", blocks[1].Text);
    }
}
