using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Tesseract;
using Yijing.Models;
using WpfRect = System.Windows.Rect;

namespace Yijing.Services;

public sealed class WindowsOcrService : IOcrService
{
    private const string ChineseTag = "zh-Hans-CN";
    private const string EnglishTag = "en-US";
    private const string ChineseModel = "chi_sim";
    private const string EnglishModel = "eng";
    private static readonly string DataPath = Path.Combine(AppContext.BaseDirectory, "tessdata");

    public IReadOnlyList<string> AvailableLanguages
    {
        get => new[] { ChineseTag, EnglishTag }.Where(IsLanguageAvailable).ToArray();
    }

    public bool IsLanguageAvailable(string languageTag)
    {
        var model = ResolveModel(languageTag);
        return model is not null && File.Exists(Path.Combine(DataPath, model + ".traineddata"));
    }

    public async Task<IReadOnlyList<OcrBlock>> RecognizeAsync(BitmapSource image, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (image.PixelWidth == 0 || image.PixelHeight == 0)
            return Array.Empty<OcrBlock>();
        if (!IsLanguageAvailable(ChineseTag) || !IsLanguageAvailable(EnglishTag))
            throw new InvalidOperationException("离线 OCR 模型缺失，请重新解压完整的译镜便携包（tessdata 目录）。");

        var imageBytes = EncodePng(image);
        var chineseTask = RecognizeLinesAsync(imageBytes, ChineseModel, cancellationToken);
        var englishTask = RecognizeLinesAsync(imageBytes, EnglishModel, cancellationToken);
        var results = await Task.WhenAll(chineseTask, englishTask);
        var chinese = results[0];
        var english = results[1];

        var merged = MergeLines(chinese, english);
        if (merged.Count == 0)
            return Array.Empty<OcrBlock>();

        return BuildBlocks(merged);
    }

    private static Task<IReadOnlyList<LineCandidate>> RecognizeLinesAsync(
        byte[] imageBytes,
        string languageModel,
        CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var engine = new TesseractEngine(DataPath, languageModel, EngineMode.LstmOnly);
            using var pix = Pix.LoadFromMemory(imageBytes);
            using var page = engine.Process(pix, PageSegMode.Auto);
            using var iterator = page.GetIterator();
            iterator.Begin();

            var lines = new List<LineCandidate>();
            do
            {
                cancellationToken.ThrowIfCancellationRequested();
                var text = iterator.GetText(PageIteratorLevel.TextLine)?.Trim() ?? string.Empty;
                if (text.Length > 0 && iterator.TryGetBoundingBox(PageIteratorLevel.TextLine, out var bounds))
                {
                    lines.Add(new LineCandidate(
                        new WpfRect(bounds.X1, bounds.Y1, Math.Max(1, bounds.X2 - bounds.X1), Math.Max(1, bounds.Y2 - bounds.Y1)),
                        text,
                        languageModel == ChineseModel));
                }
            }
            while (iterator.Next(PageIteratorLevel.TextLine));

            return (IReadOnlyList<LineCandidate>)lines;
        }, cancellationToken);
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
                Bounds = new WpfRect(left, top, Math.Max(1, right - left), Math.Max(1, bottom - top)),
                LineHeight = group.Average(line => line.Bounds.Height),
                Text = text
            });
        }

        return blocks;
    }

    private static byte[] EncodePng(BitmapSource image)
    {
        BitmapSource source = image.Format == PixelFormats.Bgra32
            ? image
            : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        using var stream = new MemoryStream();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static double IntersectionOverUnion(WpfRect a, WpfRect b)
    {
        var intersection = WpfRect.Intersect(a, b);
        if (intersection.IsEmpty)
            return 0;
        var intersectionArea = intersection.Width * intersection.Height;
        var unionArea = a.Width * a.Height + b.Width * b.Height - intersectionArea;
        return unionArea <= 0 ? 0 : intersectionArea / unionArea;
    }

    private static bool Intersects(WpfRect a, WpfRect b) => WpfRect.Intersect(a, b) is { IsEmpty: false };

    private static bool SimilarText(string a, string b) =>
        string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string? ResolveModel(string languageTag) =>
        (languageTag.Equals("zh", StringComparison.OrdinalIgnoreCase) || languageTag.StartsWith("zh-", StringComparison.OrdinalIgnoreCase)) ? ChineseModel
        : (languageTag.Equals("en", StringComparison.OrdinalIgnoreCase) || languageTag.StartsWith("en-", StringComparison.OrdinalIgnoreCase)) ? EnglishModel
        : null;

    internal sealed record LineCandidate(WpfRect Bounds, string Text, bool IsChinese);
}
