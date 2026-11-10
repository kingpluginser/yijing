using System.IO;
using System.Text.Json;
using Yijing.Models;
using Yijing.Services;

namespace Yijing.Tests;

public sealed class CoreServicesTests : IDisposable
{
    private readonly string _dataDirectory =
        Path.Combine(Path.GetTempPath(), "yijing-tests", Guid.NewGuid().ToString("N"));

    public CoreServicesTests()
    {
        AppPaths.SetDataDirectoryForTests(_dataDirectory);
    }

    [Fact]
    public void HotkeyGesture_ParsesAndFormats()
    {
        var gesture = HotkeyGesture.Parse("Ctrl+Alt+S");
        Assert.Equal(0x0002u | 0x0001u, gesture.Modifiers);
        Assert.Equal((uint)'S', gesture.VirtualKey);
        Assert.Equal("Ctrl+Alt+S", gesture.ToString());
        Assert.True(HotkeyGesture.TryParse("Ctrl+Shift+Space", out _, out _));
        Assert.False(HotkeyGesture.TryParse("A", out _, out _));
    }

    [Fact]
    public void AppSettings_DoesNotContainSecretStorage()
    {
        var json = JsonSerializer.Serialize(new AppSettings());
        Assert.DoesNotContain("ApiKey", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Secret", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void HistoryService_KeepsFiftyEntries()
    {
        var history = new HistoryService();
        for (var index = 0; index < 60; index++)
        {
            history.Add(new HistoryEntry
            {
                Timestamp = DateTimeOffset.Now.AddSeconds(index),
                SourceType = "test",
                SourceText = $"source-{index}",
                TranslatedText = $"translated-{index}"
            });
        }

        var recent = history.GetRecent(50);
        Assert.Equal(50, recent.Count);
        Assert.Contains(recent, entry => entry.TranslatedText == "translated-59");
        Assert.DoesNotContain(recent, entry => entry.TranslatedText == "translated-0");
    }

    [Fact]
    public void TextUtils_DetectsChinese()
    {
        Assert.True(TextUtils.ContainsCjk("你好 world"));
        Assert.False(TextUtils.ContainsCjk("hello world"));
        Assert.Equal("hello...", TextUtils.Preview("hello world", 5));
    }

    public void Dispose()
    {
        AppPaths.SetDataDirectoryForTests(null);
        try
        {
            if (Directory.Exists(_dataDirectory))
                Directory.Delete(_dataDirectory, true);
        }
        catch
        {
        }
    }
}
