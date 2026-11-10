namespace Yijing.Services;

public static class TextUtils
{
    public static string Preview(string? text, int maxLength = 52)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "(空)";
        var normalized = string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return normalized.Length <= maxLength ? normalized : normalized[..maxLength] + "...";
    }

    public static bool ContainsCjk(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return false;
        return text.Any(ch => ch >= '\u3400' && ch <= '\u9FFF');
    }
}
