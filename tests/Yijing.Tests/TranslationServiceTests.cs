using System.IO;
using System.Text.Json;
using Yijing.Models;
using Yijing.Services;

namespace Yijing.Tests;

public sealed class TranslationServiceTests : IAsyncLifetime
{
    private const string TestApiKey = "test-api-key";
    private readonly string _dataDirectory =
        Path.Combine(Path.GetTempPath(), "yijing-tests", Guid.NewGuid().ToString("N"));
    private SettingsService _settings = null!;

    public Task InitializeAsync()
    {
        AppPaths.SetDataDirectoryForTests(_dataDirectory);
        _settings = new SettingsService();
        return Task.CompletedTask;
    }

    public Task DisposeAsync()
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
        return Task.CompletedTask;
    }

    [Fact]
    public async Task TranslateTextAsync_ReturnsAssistantContent()
    {
        await using var server = new TestHttpServer();
        server.Enqueue(200, "{\"choices\":[{\"message\":{\"content\":\"你好\"}}]}");
        _settings.Settings.BaseUrl = server.BaseUrl;
        _settings.Settings.TextModel = "test-model";
        var service = new OpenAiTranslationService(_settings, () => TestApiKey);

        var result = await service.TranslateTextAsync("Hello", CancellationToken.None);

        Assert.Equal("你好", result);
        Assert.Contains("/v1/chat/completions", server.LastRequest);
        Assert.Equal($"Bearer {TestApiKey}", server.LastAuthorizationHeader);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task TranslateTextAsync_OmitsAuthorizationWhenKeyIsEmpty(string? apiKey)
    {
        await using var server = new TestHttpServer();
        server.Enqueue(200, ChatContent("你好"));
        _settings.Settings.BaseUrl = server.BaseUrl;
        _settings.Settings.TextModel = "test-model";
        var service = new OpenAiTranslationService(_settings, () => apiKey);

        var result = await service.TranslateTextAsync("Hello", CancellationToken.None);

        Assert.Equal("你好", result);
        Assert.Null(server.LastAuthorizationHeader);
    }

    [Fact]
    public async Task TranslateTextAsync_DisablesReasoning()
    {
        await using var server = new TestHttpServer();
        server.Enqueue(200, ChatContent("你好"));
        _settings.Settings.BaseUrl = server.BaseUrl;
        _settings.Settings.TextModel = "test-model";
        var service = new OpenAiTranslationService(_settings, () => TestApiKey);

        await service.TranslateTextAsync("Hello", CancellationToken.None);

        Assert.Contains("\"reasoning_effort\":\"none\"", server.LastRequest);
    }

    [Fact]
    public async Task TranslateTextAsync_LogsRequestTimingWithoutTextContent()
    {
        await using var server = new TestHttpServer();
        server.Enqueue(200, ChatContent("private translated text"));
        _settings.Settings.BaseUrl = server.BaseUrl;
        _settings.Settings.TextModel = "test-model";
        var service = new OpenAiTranslationService(_settings, () => TestApiKey);

        await service.TranslateTextAsync("private source text", CancellationToken.None);

        var log = await File.ReadAllTextAsync(AppPaths.LogPath);
        Assert.Contains("[Translation.Http]", log);
        Assert.Contains("elapsed_ms=", log);
        Assert.Contains("attempt=1", log);
        Assert.Contains("status=200", log);
        Assert.Contains("headers_ms=", log);
        Assert.Contains("body_ms=", log);
        Assert.DoesNotContain("private source text", log);
        Assert.DoesNotContain("private translated text", log);
        Assert.DoesNotContain(TestApiKey, log);
    }

    [Fact]
    public async Task TranslateTextAsync_RetriesWithoutReasoningEffortOn400()
    {
        await using var server = new TestHttpServer();
        server.Enqueue(400, "{\"error\":\"unknown parameter reasoning_effort\"}");
        server.Enqueue(200, ChatContent("重试成功"));
        _settings.Settings.BaseUrl = server.BaseUrl;
        _settings.Settings.TextModel = "test-model";
        var service = new OpenAiTranslationService(_settings, () => TestApiKey);

        var result = await service.TranslateTextAsync("Hello", CancellationToken.None);

        Assert.Equal("重试成功", result);
        Assert.DoesNotContain("\"reasoning_effort\"", server.LastRequest);
    }
    [Fact]
    public async Task TranslateTextAsync_StripsToolCallMarkup()
    {
        await using var server = new TestHttpServer();
        server.Enqueue(200, ChatContent("<｜｜DSML｜｜ calls>\n<｜｜DSML｜｜ invoke name=\"WebSearch\">\n<｜｜DSML｜｜ parameter name=\"query\" string=\"true\">x</｜｜DSML｜｜ parameter>\n</｜｜DSML｜｜ invoke>\n</｜｜DSML｜｜ calls>\n你好"));
        _settings.Settings.BaseUrl = server.BaseUrl;
        _settings.Settings.TextModel = "test-model";
        var service = new OpenAiTranslationService(_settings, () => TestApiKey);

        var result = await service.TranslateTextAsync("Hello", CancellationToken.None);

        Assert.Equal("你好", result);
    }

    [Fact]
    public async Task TranslateTextAsync_ThrowsWhenOnlyToolCallReturned()
    {
        await using var server = new TestHttpServer();
        server.Enqueue(200, ChatContent("<｜｜DSML｜｜ calls>\n<｜｜DSML｜｜ invoke name=\"WebSearch\">\n</｜｜DSML｜｜ invoke>\n</｜｜DSML｜｜ calls>"));
        _settings.Settings.BaseUrl = server.BaseUrl;
        _settings.Settings.TextModel = "test-model";
        var service = new OpenAiTranslationService(_settings, () => TestApiKey);

        var error = await Assert.ThrowsAsync<TranslationException>(
            () => service.TranslateTextAsync("Hello", CancellationToken.None));

        Assert.Contains("工具调用", error.Message);
    }

    [Fact]
    public async Task TranslateTextAsync_ReportsHtmlResponseAsConfigurationError()
    {
        await using var server = new TestHttpServer();
        server.Enqueue(200, "<!doctype html><html></html>");
        _settings.Settings.BaseUrl = server.BaseUrl;
        _settings.Settings.TextModel = "test-model";
        var service = new OpenAiTranslationService(_settings, () => TestApiKey);

        var error = await Assert.ThrowsAsync<TranslationException>(
            () => service.TranslateTextAsync("Hello", CancellationToken.None));

        Assert.True(error.IsConfigurationError);
    }
    [Fact]
    public async Task TranslateTextAsync_ReturnsConfigurationErrorOn401()
    {
        await using var server = new TestHttpServer();
        server.Enqueue(401, "{\"error\":\"invalid key\"}");
        _settings.Settings.BaseUrl = server.BaseUrl;
        _settings.Settings.TextModel = "test-model";
        var service = new OpenAiTranslationService(_settings, () => TestApiKey);

        var error = await Assert.ThrowsAsync<TranslationException>(
            () => service.TranslateTextAsync("Hello", CancellationToken.None));

        Assert.True(error.IsConfigurationError);
    }

    [Fact]
    public async Task TranslateTextAsync_RetriesOnceOn429()
    {
        await using var server = new TestHttpServer();
        server.Enqueue(429, "{\"error\":\"rate limited\"}");
        server.Enqueue(200, "{\"choices\":[{\"message\":{\"content\":\"重试成功\"}}]}");
        _settings.Settings.BaseUrl = server.BaseUrl;
        _settings.Settings.TextModel = "test-model";
        var service = new OpenAiTranslationService(_settings, () => TestApiKey);

        var result = await service.TranslateTextAsync("Hello", CancellationToken.None);

        Assert.Equal("重试成功", result);
    }

    [Fact]
    public async Task TranslateBlocksAsync_RepairsInvalidJson()
    {
        await using var server = new TestHttpServer();
        server.Enqueue(200, ChatContent("not-json"));
        server.Enqueue(200, ChatContent("[{\"id\":1,\"text\":\"第一块\"},{\"id\":2,\"text\":\"第二块\"}]"));
        _settings.Settings.BaseUrl = server.BaseUrl;
        _settings.Settings.TextModel = "test-model";
        var service = new OpenAiTranslationService(_settings, () => TestApiKey);
        var blocks = new[]
        {
            new OcrBlock { Id = 1, Bounds = new System.Windows.Rect(0, 0, 100, 20), Text = "one" },
            new OcrBlock { Id = 2, Bounds = new System.Windows.Rect(0, 30, 100, 20), Text = "two" }
        };

        var result = await service.TranslateBlocksAsync(blocks, CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.Equal("第一块", result.Single(item => item.Id == 1).Text);
    }

    [Fact]
    public async Task TranslateBlocksAsync_RejectsMissingIds()
    {
        await using var server = new TestHttpServer();
        server.Enqueue(200, ChatContent("[{\"id\":1,\"text\":\"只有一块\"}]"));
        server.Enqueue(200, ChatContent("[{\"id\":1,\"text\":\"只有一块\"}]"));
        _settings.Settings.BaseUrl = server.BaseUrl;
        _settings.Settings.TextModel = "test-model";
        var service = new OpenAiTranslationService(_settings, () => TestApiKey);
        var blocks = new[]
        {
            new OcrBlock { Id = 1, Bounds = new System.Windows.Rect(0, 0, 100, 20), Text = "one" },
            new OcrBlock { Id = 2, Bounds = new System.Windows.Rect(0, 30, 100, 20), Text = "two" }
        };

        await Assert.ThrowsAsync<TranslationException>(
            () => service.TranslateBlocksAsync(blocks, CancellationToken.None));
    }

    [ Fact ]
    public async Task TranslateTextAsync_DisablesToolCalls()
    {
        await using var server = new TestHttpServer();
        server.Enqueue(200, ChatContent("你好"));
        _settings.Settings.BaseUrl = server.BaseUrl;
        var service = new OpenAiTranslationService(_settings, () => TestApiKey);

        await service.TranslateTextAsync("Hello", CancellationToken.None);

        using var request = JsonDocument.Parse(server.LastRequest!.Split(Environment.NewLine, 2)[ 1 ]);
        Assert.Equal("none", request.RootElement.GetProperty("tool_choice").GetString());
    }

    [ Fact ]
    public async Task TranslateTextAsync_UnsupportedToolChoiceKeepsReasoningDisabled()
    {
        await using var server = new TestHttpServer();
        server.Enqueue(400, "{\"error\":\"unknown parameter tool_choice\"}");
        server.Enqueue(200, ChatContent("你好"));
        _settings.Settings.BaseUrl = server.BaseUrl;
        var service = new OpenAiTranslationService(_settings, () => TestApiKey);

        Assert.Equal("你好", await service.TranslateTextAsync("Hello", CancellationToken.None));

        Assert.Equal(2, server.RequestCount);
        Assert.DoesNotContain("\"tool_choice\"", server.LastRequest);
        Assert.Contains("\"reasoning_effort\":\"none\"", server.LastRequest);
    }

    [ Fact ]
    public async Task TranslateTextAsync_HandlesSeparatelyRejectedOptionalParameters()
    {
        await using var server = new TestHttpServer();
        server.Enqueue(400, "{\"error\":\"unknown parameter reasoning_effort\"}");
        server.Enqueue(400, "{\"error\":\"unknown parameter tool_choice\"}");
        server.Enqueue(200, ChatContent("你好"));
        _settings.Settings.BaseUrl = server.BaseUrl;
        var service = new OpenAiTranslationService(_settings, () => TestApiKey);

        Assert.Equal("你好", await service.TranslateTextAsync("Hello", CancellationToken.None));

        Assert.Equal(3, server.RequestCount);
        Assert.DoesNotContain("\"tool_choice\"", server.LastRequest);
        Assert.DoesNotContain("\"reasoning_effort\"", server.LastRequest);
    }

    [ Fact ]
    public async Task TranslateTextAsync_TimesOutWithoutRepeatingTheRequest()
    {
        await using var server = new TestHttpServer();
        server.Enqueue(200, ChatContent("你好"), headerDelay: 1500);
        server.Enqueue(200, ChatContent("你好"), headerDelay: 1500);
        _settings.Settings.BaseUrl = server.BaseUrl;
        var service = new OpenAiTranslationService(
            _settings, () => TestApiKey, TimeSpan.FromMilliseconds(300));

        var error = await Assert.ThrowsAsync<TranslationException>(
            () => service.TranslateTextAsync("Hello", CancellationToken.None));

        Assert.Contains("超时", error.Message);
        Assert.Equal(1, server.RequestCount);
    }

    [ Fact ]
    public async Task TranslateTextAsync_TimesOutWhenResponseBodyStalls()
    {
        await using var server = new TestHttpServer();
        server.Enqueue(200, ChatContent("你好"), bodyDelay: 1500);
        _settings.Settings.BaseUrl = server.BaseUrl;
        var service = new OpenAiTranslationService(
            _settings, () => TestApiKey, TimeSpan.FromMilliseconds(300));

        var error = await Assert.ThrowsAsync<TranslationException>(
            () => service.TranslateTextAsync("Hello", CancellationToken.None));

        Assert.Contains("超时", error.Message);
        Assert.Equal(1, server.RequestCount);
    }

    [ Fact ]
    public async Task TranslateTextAsync_PreservesCallerCancellation()
    {
        await using var server = new TestHttpServer();
        server.Enqueue(200, ChatContent("你好"), headerDelay: 1500);
        _settings.Settings.BaseUrl = server.BaseUrl;
        var service = new OpenAiTranslationService(_settings, () => TestApiKey);
        using var canceled = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.TranslateTextAsync("Hello", canceled.Token));

        Assert.Equal(1, server.RequestCount);
    }

    [ Fact ]
    public async Task TranslateTextAsync_RetriesNetworkFailureOnlyOnce()
    {
        await using var server = new TestHttpServer();
        for (var attempt = 0; attempt < 4; attempt++)
            server.Enqueue(0, string.Empty);
        _settings.Settings.BaseUrl = server.BaseUrl;
        var service = new OpenAiTranslationService(_settings, () => TestApiKey);

        var error = await Assert.ThrowsAsync<TranslationException>(
            () => service.TranslateTextAsync("Hello", CancellationToken.None));

        Assert.Contains("无法连接", error.Message);
        Assert.Equal(2, server.RequestCount);
    }

    [ Fact ]
    public async Task TranslateTextAsync_RetryBackoffSharesTheRequestDeadline()
    {
        await using var server = new TestHttpServer();
        server.Enqueue(429, "{\"error\":\"rate limited\"}");
        server.Enqueue(200, ChatContent("你好"));
        _settings.Settings.BaseUrl = server.BaseUrl;
        var service = new OpenAiTranslationService(
            _settings, () => TestApiKey, TimeSpan.FromMilliseconds(300));

        var error = await Assert.ThrowsAsync<TranslationException>(
            () => service.TranslateTextAsync("Hello", CancellationToken.None));

        Assert.Contains("超时", error.Message);
        Assert.Equal(1, server.RequestCount);
    }

    [ Fact ]
    public async Task TranslateBlocksAsync_PreservesHeadlineAndDateLineBreaks()
    {
        const string source = "A headline\nNovember 5, 2026 • Example body.";
        const string translated = "示例标题\n2026年11月5日 · 正文示例。";
        await using var server = new TestHttpServer();
        server.Enqueue(200, ChatContent(JsonSerializer.Serialize(new[  ] { new { id = 1, text = translated } })));
        _settings.Settings.BaseUrl = server.BaseUrl;
        var service = new OpenAiTranslationService(_settings, () => TestApiKey);

        var result = await service.TranslateBlocksAsync(
            new[  ] { new OcrBlock { Id = 1, Text = source } }, CancellationToken.None);

        using var request = JsonDocument.Parse(server.LastRequest!.Split(Environment.NewLine, 2)[ 1 ]);
        var content = request.RootElement.GetProperty("messages")[ 1 ].GetProperty("content").GetString()!;
        using var payload = JsonDocument.Parse(content[content.IndexOf('[')..]);
        Assert.Equal(source, payload.RootElement[ 0 ].GetProperty("text").GetString());
        Assert.Equal(translated, Assert.Single(result).Text);
    }

    private static string ChatContent(string content) =>
        JsonSerializer.Serialize(new
        {
            choices = new[]
            {
                new { message = new { content } }
            }
        });
}
