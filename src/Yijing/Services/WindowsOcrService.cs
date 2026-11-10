using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
using Yijing.Models;

namespace Yijing.Services;

public sealed class WindowsOcrService : IOcrService
{
    private const string ChineseTag = "zh-Hans-CN";
    private const string EnglishTag = "en-US";

    public IReadOnlyList<string> AvailableLanguages
    {
        get
        {
            try
            {
                return OcrEngine.AvailableRecognizerLanguages
                    .Select(language => language.LanguageTag)
                    .ToArray();
            }
            catch (Exception ex)
            {
                Logger.Error("Ocr.Languages", ex);
                return Array.Empty<string>();
            }
        }
    }

    public bool IsLanguageAvailable(string languageTag)
    {
        try
        {
            return OcrEngine.IsLanguageSupported(new Language(languageTag));
        }
        catch
        {
            return false;
        }
    }

    public async Task<IReadOnlyList<OcrBlock>> RecognizeAsync(BitmapSource image, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (image.PixelWidth == 0 || image.PixelHeight == 0)
            return Array.Empty<OcrBlock>();

        var chinese = IsLanguageAvailable(ChineseTag)
            ? await RecognizeLinesAsync(image, ChineseTag, cancellationToken)
            : Array.Empty<LineCandidate>();
        var english = IsLanguageAvailable(EnglishTag)
            ? await RecognizeLinesAsync(image, EnglishTag, cancellationToken)
            : Array.Empty<LineCandidate>();

        var merged = MergeLines(chinese, english);
        if (merged.Count == 0)
            return Array.Empty<OcrBlock>();

        return BuildBlocks(merged);
    }

    private static async Task<IReadOnlyList<LineCandidate>> RecognizeLinesAsync(
        BitmapSource image,
        string languageTag,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var softwareBitmap = await ToSoftwareBitmapAsync(image);
        var engine = OcrEngine.TryCreateFromLanguage(new Language(languageTag));
        if (engine is null)
            return Array.Empty<LineCandidate>();

        var result = await engine.RecognizeAsync(softwareBitmap);
        cancellationToken.ThrowIfCancellationRequested();

        var lines = new List<LineCandidate>();
        foreach (var line in result.Lines)
        {
            var words = line.Words?.ToArray() ?? Array.Empty<OcrWord>();
            if (words.Length == 0)
                continue;

            var left = words.Min(word => word.BoundingRect.X);
            var top = words.Min(word => word.BoundingRect.Y);
            var right = words.Max(word => word.BoundingRect.X + word.BoundingRect.Width);
            var bottom = words.Max(word => word.BoundingRect.Y + word.BoundingRect.Height);
            var text = line.Text?.Trim() ?? string.Empty;
            if (text.Length == 0)
                continue;

            lines.Add(new LineCandidate(
                new Rect(left, top, Math.Max(1, right - left), Math.Max(1, bottom - top)),
                text,
                languageTag == ChineseTag));
        }

        return lines;
    }

    internal static List<LineCandidate> MergeLines(
        IReadOnlyList<LineCandidate> chinese,
        IReadOnlyList<LineCandidate> english)
    {
        var merged = chinese.ToList();
        foreach (var candidate in english)
        {
            var matchIndex = -1;
            var bestOverlap = 0.0;
            for (var index = 0; index < merged.Count; index++)
            {
                var overlap = IntersectionOverUnion(merged[index].Bounds, candidate.Bounds);
                if (overlap > bestOverlap)
                {
                    bestOverlap = overlap;
                    matchIndex = index;
                }
            }

            if (matchIndex >= 0 && bestOverlap >= 0.25)
            {
                if (!TextUtils.ContainsCjk(merged[matchIndex].Text) && !candidate.IsChinese)
                    merged[matchIndex] = candidate;
                continue;
            }

            if (!merged.Any(line => SimilarText(line.Text, candidate.Text) && Intersects(line.Bounds, candidate.Bounds)))
                merged.Add(candidate);
        }

        return merged;
    }

    internal static IReadOnlyList<OcrBlock> BuildBlocks(IReadOnlyList<LineCandidate> lines)
    {
        var sorted = lines
            .OrderBy(line => line.Bounds.Top)
            .ThenBy(line => line.Bounds.Left)
            .ToList();
        var groups = new List<List<LineCandidate>>();

        foreach (var line in sorted)
        {
            var group = groups.LastOrDefault();
            if (group is null)
            {
                groups.Add(new List<LineCandidate> { line });
                continue;
            }

            var last = group[^1];
            var verticalGap = line.Bounds.Top - last.Bounds.Bottom;
            var horizontalGap = Math.Max(0, Math.Max(last.Bounds.Left - line.Bounds.Right, line.Bounds.Left - last.Bounds.Right));
            var sameColumn = line.Bounds.Left <= last.Bounds.Right + 40 || last.Bounds.Left <= line.Bounds.Right + 40;
            if (verticalGap <= Math.Max(8, last.Bounds.Height * 0.8) && sameColumn && horizontalGap < 100)
                group.Add(line);
            else
                groups.Add(new List<LineCandidate> { line });
        }

        var blocks = new List<OcrBlock>();
        var id = 1;
        foreach (var group in groups)
        {
            var left = group.Min(line => line.Bounds.Left);
            var top = group.Min(line => line.Bounds.Top);
            var right = group.Max(line => line.Bounds.Right);
            var bottom = group.Max(line => line.Bounds.Bottom);
            var text = string.Join(Environment.NewLine, group.Select(line => line.Text).Where(value => !string.IsNullOrWhiteSpace(value)));
            if (string.IsNullOrWhiteSpace(text))
                continue;

            blocks.Add(new OcrBlock
            {
                Id = id++,
                Bounds = new Rect(left, top, Math.Max(1, right - left), Math.Max(1, bottom - top)),
                LineHeight = group.Average(line => line.Bounds.Height),
                Text = text
            });
        }

        return blocks;
    }

    private static async Task<SoftwareBitmap> ToSoftwareBitmapAsync(BitmapSource image)
    {
        BitmapSource source = image.Format == PixelFormats.Bgra32
            ? image
            : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);

        var width = source.PixelWidth;
        var height = source.PixelHeight;
        var stride = width * 4;
        var pixels = new byte[stride * height];
        source.CopyPixels(pixels, stride, 0);

        using var stream = new InMemoryRandomAccessStream();
        var encoder = await global::Windows.Graphics.Imaging.BitmapEncoder.CreateAsync(
            global::Windows.Graphics.Imaging.BitmapEncoder.PngEncoderId,
            stream);
        encoder.SetPixelData(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied,
            (uint)width,
            (uint)height,
            source.DpiX > 0 ? source.DpiX : 96,
            source.DpiY > 0 ? source.DpiY : 96,
            pixels);
        await encoder.FlushAsync();
        stream.Seek(0);

        var decoder = await global::Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);
        return await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
    }

    private static double IntersectionOverUnion(Rect a, Rect b)
    {
        var intersection = Rect.Intersect(a, b);
        if (intersection.IsEmpty)
            return 0;
        var intersectionArea = intersection.Width * intersection.Height;
        var unionArea = a.Width * a.Height + b.Width * b.Height - intersectionArea;
        return unionArea <= 0 ? 0 : intersectionArea / unionArea;
    }

    private static bool Intersects(Rect a, Rect b) => Rect.Intersect(a, b) is { IsEmpty: false };

    private static bool SimilarText(string a, string b) =>
        string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    internal sealed record LineCandidate(Rect Bounds, string Text, bool IsChinese);
}
