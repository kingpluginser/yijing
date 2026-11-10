using System.Windows.Media.Imaging;
using Yijing.Models;

namespace Yijing.Services;

public interface ITranslationService
{
    Task<string> TranslateTextAsync(string text, CancellationToken cancellationToken);
    Task<IReadOnlyList<TranslatedBlock>> TranslateBlocksAsync(IReadOnlyList<OcrBlock> blocks, CancellationToken cancellationToken);
    Task<string> TranslateImageAsync(BitmapSource image, CancellationToken cancellationToken);
}

public sealed class TranslationException : Exception
{
    public bool IsConfigurationError { get; }

    public TranslationException(string message, bool isConfigurationError = false, Exception? inner = null)
        : base(message, inner)
    {
        IsConfigurationError = isConfigurationError;
    }
}
