using Godot;

namespace AutoModSubscriber.UI;

internal static class DialogTheme
{
    public static void ApplyTextDirection(Node root, bool rightToLeft)
    {
        var direction = rightToLeft ? Control.TextDirection.Rtl : Control.TextDirection.Ltr;
        // Layout direction mirrors containers, but Auto text direction still follows
        // the first strong character (e.g. a Latin mod ID in an Arabic sentence).
        // Keep explicit LTR identifiers while fixing translated paragraph direction.
        if (root is Label label && label.TextDirection != Control.TextDirection.Ltr)
            label.TextDirection = direction;
        else if (root is Button button && button.TextDirection != Control.TextDirection.Ltr)
            button.TextDirection = direction;
        foreach (var child in root.GetChildren())
            ApplyTextDirection(child, rightToLeft);
    }

    public static Theme Create(string language)
    {
        var theme = (Theme)ThemeDB.GetDefaultTheme().Duplicate();
        theme.DefaultFontSize = 24;
        string? fontPath = language switch
        {
            "ara" => "res://themes/fonts/ara/alyamama_regular_shared.tres",
            "jpn" => "res://themes/fonts/jpn/noto_sans_cjkjp_regular_shared.tres",
            "kor" => "res://themes/fonts/kor/gyeonggi_cheonnyeon_batang_bold_shared.tres",
            "tha" => "res://themes/fonts/tha/cs_chat_thai_ui_shared.tres",
            "zhs" => "res://themes/fonts/zhs/noto_sans_mono_cjksc_regular_shared.tres",
            "zht" => "res://themes/fonts/zht/noto_sans_mono_cjktc_regular_shared.tres",
            _ => null,
        };
        // Retain the native Godot face; explicitly supply the game's script coverage.
        Font font = theme.GetFont("font", "Label") ?? ThemeDB.FallbackFont;
        if (fontPath != null && ResourceLoader.Exists(fontPath)
            && ResourceLoader.Load<Font>(fontPath) is { } scriptFont)
            font = new FontVariation { BaseFont = font, Fallbacks = new Godot.Collections.Array<Font> { scriptFont } };
        theme.DefaultFont = font;
        foreach (var type in new[] { "Label", "Button", "CheckBox", "TooltipLabel" })
        {
            theme.SetFont("font", type, font);
            theme.SetFontSize("font_size", type, type == "TooltipLabel" ? 20 : 24);
        }
        return theme;
    }
}
