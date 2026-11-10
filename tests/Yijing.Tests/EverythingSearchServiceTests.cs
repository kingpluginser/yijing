using Yijing.Services;

namespace Yijing.Tests;

public sealed class EverythingSearchServiceTests
{
    [Fact]
    public async Task SearchAsync_ReturnsEmptyForBlankQuery()
    {
        var service = new EverythingSearchService();
        var results = await service.SearchAsync("   ", false, 100, CancellationToken.None);
        Assert.Empty(results);
    }

    [Fact]
    public void IsAvailable_DoesNotThrow()
    {
        var service = new EverythingSearchService();
        _ = service.IsAvailable;
    }

    [Fact]
    public async Task SearchAsync_SupportsInstalledEverythingQuery()
    {
        var service = new EverythingSearchService();
        if (!service.IsAvailable)
            return;

        var extensionResults = await service.SearchAsync("ext:exe", false, 5, CancellationToken.None);
        var regexResults = await service.SearchAsync(@".*\.dll$", true, 5, CancellationToken.None);

        Assert.NotNull(extensionResults);
        Assert.NotNull(regexResults);
    }
}
