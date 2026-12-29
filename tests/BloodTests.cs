using Xunit;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Editor.Tests;

public sealed class BloodTests
{
    private static readonly BuiltInSyntaxHighlighter Lexer = BuiltInSyntaxHighlighter.For(SyntaxLanguage.Blood);

    private static (string Text, TokenClass Role)[] Lex(string line, int stateIn = 0)
    {
        List<SyntaxToken> tokens = [];
        int state = Lexer.TokenizeLine(0, line, stateIn, tokens);
        Assert.Equal(state, Lexer.ScanLineState(line, stateIn));
        return tokens.Select(t => (line.Substring(t.Start, t.Length), t.Class)).ToArray();
    }

    [Theory]
    [InlineData("main.blood")]
    [InlineData("src/package.BLOOD")]
    public void FileAndExplicitLanguageSelectTheSameGrammar(string path)
    {
        Assert.Equal(SyntaxLanguage.Blood, SyntaxLexer.Detect(path));
        Assert.Same(Lexer, BuiltInSyntaxHighlighter.For(SyntaxLexer.Detect(path)));
        Assert.Equal(SyntaxLanguage.Plain, SyntaxLexer.Detect(path + ".txt"));
    }

    [Fact]
    public void RecognizesBloodDeclarationsContractsAndEscapedNames()
    {
        Assert.Equal([
            ("@http.get", TokenClass.Attribute), ("pub", TokenClass.Keyword), ("fn", TokenClass.Keyword),
            ("read", TokenClass.Method), ("r#fn", TokenClass.Variable), ("u64", TokenClass.Type),
            ("str", TokenClass.Type), ("needs", TokenClass.Keyword), ("Clock", TokenClass.Type),
            ("fails", TokenClass.Keyword), ("Error", TokenClass.Type), ("// 13", TokenClass.Comment)
        ], Lex("@http.get pub fn read(r#fn: u64) -> str needs { Clock } fails { Error } // 13"));

        Assert.Equal([
            ("let", TokenClass.Keyword), ("race", TokenClass.Variable), ("race", TokenClass.ControlKeyword),
            ("all", TokenClass.Method), ("0xDE_ADu16", TokenClass.Number), ("0o71", TokenClass.Number),
            ("0b10", TokenClass.Number), ("1.5e-3f32", TokenClass.Number)
        ], Lex("let race = race { all(0xDE_ADu16, 0o71, 0b10, 1.5e-3f32) }"));
        Assert.Equal([("if", TokenClass.ControlKeyword), ("/// doc", TokenClass.Comment)], Lex("/* if */ /// doc"));
        Assert.Equal(TokenClass.Comment, Assert.Single(Lex("#!/usr/bin/env blood")).Role);
    }

    [Fact]
    public void InterpolationBalancesCodeAndDoesNotInterpretEscapedDollarsOrLiteralPrefixes()
    {
        const string line = """ "🩸 $$name $name ${greet("moon", Box { n: 13 })}!" b"$x" c"//" r"$name" '\n' """;
        Assert.Equal([
            ("\"🩸 $$name ", TokenClass.String), ("$name", TokenClass.Variable), (" ", TokenClass.String),
            ("${", TokenClass.Preprocessor), ("greet", TokenClass.Method), ("\"moon\"", TokenClass.String),
            ("Box", TokenClass.Type), ("n", TokenClass.Variable), ("13", TokenClass.Number),
            ("}", TokenClass.Preprocessor), ("!\"", TokenClass.String), ("b\"$x\"", TokenClass.String),
            ("c\"//\"", TokenClass.String), ("r\"$name\"", TokenClass.String), ("'\\n'", TokenClass.String)
        ], Lex(line));
    }

    [Fact]
    public void BlockStringsRequireAlignedDelimitersAndResumeCodeAfterTheCloser()
    {
        int block = Lexer.ScanLineState("let poem = \"\"\"  ", 0);
        Assert.NotEqual(0, block);
        Assert.Equal(0, Lexer.ScanLineState("// \"\"\"", 0));
        Assert.Equal(0, Lexer.ScanLineState("\"\"\"text", 0));
        Assert.Equal(block, Lexer.ScanLineState("", block));
        Assert.Equal([("  // \"\"\" ", TokenClass.String), ("$moon", TokenClass.Variable)], Lex("  // \"\"\" $moon", block));
        Assert.Equal(block, Lexer.ScanLineState("  // \"\"\" $moon", block));
        Assert.Equal([("  \"\"\"", TokenClass.String), ("return", TokenClass.ControlKeyword)], Lex("  \"\"\" return", block));
        Assert.Equal(0, Lexer.ScanLineState("  \"\"\" return", block));
    }

    [Fact]
    public void RawStringsKeepTheirFullDelimiterLength()
    {
        string hashes = new('#', 300);
        int state = Lexer.TokenizeLine(0, "r" + hashes + "\"", 0, []);
        Assert.Equal(state, Lexer.ScanLineState("\"" + hashes[1..], state));
        Assert.Equal(TokenClass.String, Assert.Single(Lex("// ${ignored}", state)).Role);
        string close = "\"" + hashes;
        Assert.Equal([(close, TokenClass.String), ("fn", TokenClass.Keyword)], Lex(close + " fn", state));
        Assert.Equal(0, Lexer.ScanLineState(close, state));
    }

    [Fact]
    public void ChangingRawHashCountInvalidatesTheCachedSuffix()
    {
        var doc = new EditorDocument();
        doc.SetText("let text = r#\"red\n\"#\n// moon $name\n\"##\nfn main() {}");
        var cache = new SyntaxStateCache();
        cache.Reset(doc.LineCount);
        cache.EnsureValidThrough(4, doc, Lexer);
        Assert.Equal(0, cache.StateAt(2, Lexer));
        doc.InsertText(new(0, 13), "#");
        cache.Edited(0, 0, 0, 4, doc, Lexer);
        Assert.NotEqual(0, cache.StateAt(2, Lexer));
        Assert.Equal(TokenClass.String, Assert.Single(Lex(doc.Lines[2], cache.StateAt(2, Lexer))).Role);
        Assert.Equal(0, cache.StateAt(4, Lexer));
    }

    [Fact]
    public void WindowsKeepTheSameInterpolationSpansStylesAndColors()
    {
        string line = new string(' ', 5000) + """let text = "Found ${count(13)} stars in $field" // catalog""";
        List<SyntaxToken> full = [];
        Lexer.TokenizeLine(0, line, 0, full);
        for (int start = 4999; start < line.Length; start++)
        {
            List<SyntaxToken> window = [];
            Lexer.TokenizeWindow(line, 0, window, start, start + 4);
            Assert.Equal(full.Where(t => t.Start < start + 4 && t.Start + t.Length > start), window);
        }
    }

    [Fact]
    public void RedPaletteIsSpecificToBloodAndYieldsToSystemContrast()
    {
        ISyntaxStylePalette palette = Lexer;
        ISyntaxStylePalette rust = BuiltInSyntaxHighlighter.For(SyntaxLanguage.Rust);
        var tokens = SyntaxLexer.Tokenize(["@derive fn label(x: u64) { if x > 0 { \"star ${x}\" } } // catalog"], SyntaxLanguage.Blood)[0];
        Assert.All(tokens, token => Assert.Equal(TokenStyle.None, token.Style));
        foreach (var token in tokens)
        {
            byte slot = token.PaletteSlot;
            Assert.True(palette.TryGetColor(slot, false, false, out uint light));
            Assert.True(palette.TryGetColor(slot, true, false, out uint dark));
            Assert.NotEqual(light, dark);
            Assert.True(Contrast(0xFFF6F6F6, light) >= 4.5, $"Low light-theme contrast for {token.Class}");
            Assert.True(Contrast(dark, 0xFF2D2D2D) >= 4.5, $"Low dark-theme contrast for {token.Class}");
            Assert.False(palette.TryGetColor(slot, true, true, out _));
            Assert.False(rust.TryGetColor(slot, false, false, out _));
        }
        Assert.False(palette.TryGetColor(0, true, false, out _));
        Assert.False(palette.TryGetColor(255, true, false, out _));
    }

    // Relative luminance against the default active line in each theme.
    private static double Contrast(uint lighter, uint darker)
    {
        static double Linear(uint channel)
        {
            double value = (channel & 255) / 255d;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        static double Luminance(uint color) =>
            0.2126 * Linear(color >> 16) + 0.7152 * Linear(color >> 8) + 0.0722 * Linear(color);

        return (Luminance(lighter) + 0.05) / (Luminance(darker) + 0.05);
    }
}
