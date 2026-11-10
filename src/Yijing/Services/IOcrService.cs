using System.Windows.Media.Imaging;
using Yijing.Models;

namespace Yijing.Services;

public interface IOcrService
{
    Task<IReadOnlyList<OcrBlock>> RecognizeAsync(BitmapSource image, CancellationToken cancellationToken);
    bool IsLanguageAvailable(string languageTag);
    IReadOnlyList<string> AvailableLanguages { get; }
}
