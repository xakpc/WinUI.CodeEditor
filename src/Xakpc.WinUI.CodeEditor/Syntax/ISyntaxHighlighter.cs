namespace Xakpc.WinUI.CodeEditor.Syntax;

/// <summary>Tokenizes a document one line at a time. State IDs must have stable value equality.</summary>
public interface ISyntaxHighlighter
{
    /// <summary>Input state of line zero.</summary>
    int InitialState => 0;

    /// <summary>Appends UTF-16 spans to the caller's empty list and returns the next line's input state.</summary>
    int TokenizeLine(int lineIndex, ReadOnlySpan<char> line, int stateIn, List<SyntaxToken> tokens);
}

/// <summary>Shared immutable adapter for one built-in grammar.</summary>
public sealed class BuiltInSyntaxHighlighter(SyntaxLanguage language) : ISyntaxHighlighter
{
    private static readonly BuiltInSyntaxHighlighter[] Instances = Enum.GetValues<SyntaxLanguage>()
        .Select(value => new BuiltInSyntaxHighlighter(value)).ToArray();

    /// <summary>The built-in language grammar used by this highlighter.</summary>
    public SyntaxLanguage Language => language;

    /// <summary>Returns the shared highlighter for a language.</summary>
    public static BuiltInSyntaxHighlighter For(SyntaxLanguage value) => Instances[(int)value];

    /// <inheritdoc/>
    public int TokenizeLine(int lineIndex, ReadOnlySpan<char> line, int stateIn, List<SyntaxToken> tokens) =>
        SyntaxLexer.TokenizeLine(line, language, stateIn, tokens);

    internal int ScanLineState(ReadOnlySpan<char> line, int stateIn) =>
        SyntaxLexer.ScanLineState(line, language, stateIn);

    internal void TokenizeWindow(ReadOnlySpan<char> line, int stateIn, List<SyntaxToken> tokens, int clipStart, int clipEnd) =>
        SyntaxLexer.TokenizeWindow(line, language, stateIn, tokens, clipStart, clipEnd);
}
