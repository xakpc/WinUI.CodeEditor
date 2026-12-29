using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Xakpc.WinUI.CodeEditor.Playground.Demos;

public sealed partial class SyntaxPage : Page
{
    private const string CustomSample =
        "# Release Checklist\n" +
        "// Comments render in italic when TokenStyle.Italic is enabled.\n" +
        "Docs: https://learn.microsoft.com/windows/apps/winui/winui3/\n" +
        "Repo: https://github.com/microsoft/WinUI-Gallery\n" +
        "\n" +
        "# Palette Slots\n" +
        "// Palette slots let custom highlighters supply light, dark, and high-contrast ARGB colors\n" +
        "// without overriding the built-in TokenClass theme brushes.\n" +
        "Status: READY";

    public SyntaxPage()
    {
        InitializeComponent();
        CustomEditor.LoadText(CustomSample);

        LanguageBox.SelectionChanged += (_, _) => ApplyBuiltIn();
        ThemeBox.SelectionChanged += (_, _) => ApplyBuiltIn();

        EnableCustomToggle.Toggled += (_, _) => ApplyCustom();
        BoldCheck.Checked += (_, _) => ApplyCustom();
        BoldCheck.Unchecked += (_, _) => ApplyCustom();
        ItalicCheck.Checked += (_, _) => ApplyCustom();
        ItalicCheck.Unchecked += (_, _) => ApplyCustom();
        UnderlineCheck.Checked += (_, _) => ApplyCustom();
        UnderlineCheck.Unchecked += (_, _) => ApplyCustom();
        PaletteCheck.Checked += (_, _) => ApplyCustom();
        PaletteCheck.Unchecked += (_, _) => ApplyCustom();

        ApplyBuiltIn();
        ApplyCustom();
    }

    private void ApplyBuiltIn()
    {
        var language = LanguageBox.SelectedIndex switch
        {
            1 => SyntaxLanguage.Json,
            2 => SyntaxLanguage.Python,
            3 => SyntaxLanguage.Sql,
            4 => SyntaxLanguage.Markdown,
            5 => SyntaxLanguage.Xml,
            6 => SyntaxLanguage.Yaml,
            7 => SyntaxLanguage.Rust,
            8 => SyntaxLanguage.Go,
            9 => SyntaxLanguage.Blood,
            _ => SyntaxLanguage.CSharp
        };
        var theme = ThemeBox.SelectedIndex switch
        {
            1 => ElementTheme.Light,
            2 => ElementTheme.Dark,
            _ => ElementTheme.Default
        };

        BuiltInEditor.RequestedTheme = theme;
        BuiltInEditor.LoadText(Samples.For(language), language);

        SubLanguage.Value = language.ToString();
        SubTheme.Value = theme.ToString();
    }

    private void ApplyCustom()
    {
        bool enabled = EnableCustomToggle.IsOn;
        bool bold = BoldCheck.IsChecked == true;
        bool italic = ItalicCheck.IsChecked == true;
        bool underline = UnderlineCheck.IsChecked == true;
        bool usePalette = PaletteCheck.IsChecked == true;

        CustomEditor.Highlighter = enabled
            ? new NotesHighlighter(bold, italic, underline, usePalette)
            : null;
        CustomEditor.Language = SyntaxLanguage.Plain;

        SubHeadingStyle.Value = bold ? "TokenStyle.Bold" : "TokenStyle.None";
        SubCommentStyle.Value = italic ? "TokenStyle.Italic" : "TokenStyle.None";
        SubLinkStyle.Value = underline ? "TokenStyle.Underline" : "TokenStyle.None";
        SubHeadingSlot.Value = usePalette ? "1" : "0";
        SubLinkSlot.Value = usePalette ? "2" : "0";
        SubHighlighterAssign.Value = enabled ? "new NotesHighlighter()" : "null";
    }

    private sealed class NotesHighlighter(bool bold, bool italic, bool underline, bool usePalette)
        : ISyntaxHighlighter, ISyntaxStylePalette
    {
        public int TokenizeLine(int lineIndex, ReadOnlySpan<char> line, int startState, List<SyntaxToken> tokens)
        {
            if (line.IsEmpty) return 0;
            if (line.StartsWith("#"))
            {
                tokens.Add(new SyntaxToken(0, line.Length, TokenClass.Keyword,
                    bold ? TokenStyle.Bold : TokenStyle.None,
                    usePalette ? (byte)1 : (byte)0));
                return 0;
            }
            if (line.StartsWith("//"))
            {
                tokens.Add(new SyntaxToken(0, line.Length, TokenClass.Comment,
                    italic ? TokenStyle.Italic : TokenStyle.None));
                return 0;
            }

            int urlIndex = line.IndexOf("https://", StringComparison.OrdinalIgnoreCase);
            if (urlIndex >= 0)
            {
                int end = urlIndex;
                while (end < line.Length && !char.IsWhiteSpace(line[end])) end++;
                if (urlIndex > 0)
                    tokens.Add(new SyntaxToken(0, urlIndex, TokenClass.Attribute));
                tokens.Add(new SyntaxToken(urlIndex, end - urlIndex, TokenClass.String,
                    underline ? TokenStyle.Underline : TokenStyle.None,
                    usePalette ? (byte)2 : (byte)0));
                return 0;
            }

            int colon = line.IndexOf(':');
            if (colon > 0)
            {
                tokens.Add(new SyntaxToken(0, colon, TokenClass.Attribute));
                tokens.Add(new SyntaxToken(colon + 1, line.Length - colon - 1, TokenClass.Type,
                    bold ? TokenStyle.Bold : TokenStyle.None));
            }
            return 0;
        }

        public bool TryGetColor(byte paletteSlot, bool isDark, bool isHighContrast, out uint argb)
        {
            if (isHighContrast || !usePalette)
            {
                argb = 0;
                return false;
            }
            argb = paletteSlot switch
            {
                1 => isDark ? 0xFF38BDF8u : 0xFF0369A1u,
                2 => isDark ? 0xFFA78BFAu : 0xFF6D28D9u,
                _ => 0u
            };
            return argb != 0u;
        }
    }
}
