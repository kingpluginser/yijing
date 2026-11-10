using System.Globalization;
using System.Text;
using System.Windows.Forms;

namespace Yijing.Models;

public sealed class HotkeyGesture
{
    public uint Modifiers { get; set; }
    public uint VirtualKey { get; set; }

    public static HotkeyGesture Parse(string text)
    {
        if (!TryParse(text, out var gesture, out var error))
            throw new FormatException(error);
        return gesture;
    }

    public static bool TryParse(string? text, out HotkeyGesture gesture, out string error)
    {
        gesture = new HotkeyGesture();
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "快捷键不能为空。";
            return false;
        }

        uint modifiers = 0;
        uint key = 0;
        var parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length < 2)
        {
            error = "快捷键格式应为 Ctrl+Alt+S。";
            return false;
        }

        foreach (var raw in parts)
        {
            var part = raw.Trim();
            if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || part.Equals("Control", StringComparison.OrdinalIgnoreCase))
                modifiers |= 0x0002;
            else if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase))
                modifiers |= 0x0001;
            else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase))
                modifiers |= 0x0004;
            else if (part.Equals("Win", StringComparison.OrdinalIgnoreCase) || part.Equals("Windows", StringComparison.OrdinalIgnoreCase))
                modifiers |= 0x0008;
            else if (key == 0)
            {
                var keyText = part.Length == 1 ? part.ToUpperInvariant() : part;
                if (keyText == "SPACE")
                    key = 0x20;
                else if (keyText == "TAB")
                    key = 0x09;
                else if (keyText == "ENTER")
                    key = 0x0D;
                else if (Enum.TryParse<Keys>(keyText, true, out var parsed) && parsed != Keys.None)
                    key = (uint)parsed;
                else
                {
                    error = $"无法识别按键：{part}";
                    return false;
                }
            }
            else
            {
                error = "快捷键只能包含一个按键。";
                return false;
            }
        }

        if (modifiers == 0 || key == 0)
        {
            error = "快捷键需要至少一个修饰键和一个普通按键。";
            return false;
        }

        gesture = new HotkeyGesture { Modifiers = modifiers, VirtualKey = key };
        return true;
    }

    public override string ToString()
    {
        var builder = new StringBuilder();
        if ((Modifiers & 0x0002) != 0) builder.Append("Ctrl+");
        if ((Modifiers & 0x0001) != 0) builder.Append("Alt+");
        if ((Modifiers & 0x0004) != 0) builder.Append("Shift+");
        if ((Modifiers & 0x0008) != 0) builder.Append("Win+");
        builder.Append(KeyName(VirtualKey));
        return builder.ToString();
    }

    private static string KeyName(uint key)
    {
        if (key == 0x20) return "Space";
        if (key == 0x09) return "Tab";
        if (key == 0x0D) return "Enter";
        var value = (Keys)key;
        return value.ToString().ToUpperInvariant();
    }
}
