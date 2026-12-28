using Microsoft.UI.Xaml.Controls;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Xakpc.WinUI.CodeEditor.Playground.Demos;

public sealed partial class CustomPluginPage : Page
{
    public CustomPluginPage()
    {
        InitializeComponent();
        var plugin = new HttpFileHighlighter();
        Editor.Language = SyntaxLanguage.Json;
        Editor.Highlighter = plugin;
        Plugin.Toggled += (_, _) => Editor.Highlighter = Plugin.IsOn ? plugin : null;
        Editor.LoadText("""
            @host = https://example.org
            ### Add a target
            POST {{host}}/stars
            Content-Type: application/json

            {
              "name": "Vega",
              "magnitude": 0.03
            }
            ### List all targets
            GET {{host}}/stars
            Accept: application/json
            """);
    }
}

internal sealed class HttpFileHighlighter : ISyntaxHighlighter
{
    private const int Headers = 0, Body = 1;

    public int TokenizeLine(int lineIndex, ReadOnlySpan<char> line, int stateIn, List<SyntaxToken> tokens)
    {
        if (line.StartsWith("###"))
        {
            tokens.Add(new(0, line.Length, TokenClass.Preprocessor));
            return Headers;
        }
        if (lineIndex == 0 && line.StartsWith("@"))
        {
            tokens.Add(new(0, line.Length, TokenClass.Variable));
            return Headers;
        }
        if (line.Trim().IsEmpty) return Body;
        if (stateIn == Body)
        {
            SyntaxLexer.TokenizeLine(line, SyntaxLanguage.Json, 0, tokens);
            return Body;
        }
        int split = line.IndexOfAny(' ', ':');
        if (split > 0)
        {
            bool header = line[split] == ':';
            tokens.Add(new(0, split, header ? TokenClass.Attribute : TokenClass.Keyword));
            if (!header) tokens.Add(new(split + 1, line.Length - split - 1, TokenClass.String));
        }
        return Headers;
    }
}
