using Xakpc.WinUI.CodeEditor.Core;

namespace Xakpc.WinUI.CodeEditor.Syntax;

/// <summary>Stores only end states. Layouts depend on both the immutable line and its input state.</summary>
internal sealed class SyntaxStateCache
{
    private int[] _lineEndStates = [];
    private int _validThroughLine = -1;
    private readonly List<SyntaxToken> _scratch = [];

    public void Reset(int count)
    {
        if (_lineEndStates.Length < count) _lineEndStates = new int[count];
        _validThroughLine = -1;
    }

    public bool HasInput(int line) => line <= _validThroughLine + 1;

    public int StateAt(int line, ISyntaxHighlighter lexer) =>
        line == 0 ? lexer.InitialState : _lineEndStates[line - 1];

    private int Scan(int line, EditorDocument doc, ISyntaxHighlighter lexer)
    {
        int stateIn = StateAt(line, lexer);
        if (lexer is BuiltInSyntaxHighlighter builtIn)
            return builtIn.ScanLineState(doc.Lines[line], stateIn);

        _scratch.Clear();
        return lexer.TokenizeLine(line, doc.Lines[line], stateIn, _scratch);
    }

    public void EnsureValidThrough(int last, EditorDocument doc, ISyntaxHighlighter lexer)
    {
        last = Math.Min(last, doc.LineCount - 1);
        if (_validThroughLine >= last) return;

        if (lexer is BuiltInSyntaxHighlighter builtIn)
        {
            var lang = builtIn.Language;
            if (lang is SyntaxLanguage.Plain or SyntaxLanguage.Json or SyntaxLanguage.Yaml or SyntaxLanguage.Shell)
            {
                Array.Clear(_lineEndStates, _validThroughLine + 1, last - _validThroughLine);
                _validThroughLine = last;
                return;
            }

            var lines = doc.Lines;
            int state = _validThroughLine < 0 ? 0 : _lineEndStates[_validThroughLine];
            for (int line = _validThroughLine + 1; line <= last; line++)
            {
                state = SyntaxLexer.ScanLineState(lines[line], lang, state);
                _lineEndStates[line] = state;
            }
            _validThroughLine = last;
            return;
        }

        while (_validThroughLine < last)
        {
            int line = _validThroughLine + 1;
            _lineEndStates[line] = Scan(line, doc, lexer);
            _validThroughLine = line;
        }
    }

    public void Edited(int first, int oldEnd, int delta, int viewportLast, EditorDocument doc, ISyntaxHighlighter lexer)
    {
        if (_lineEndStates.Length < doc.LineCount)
            Array.Resize(ref _lineEndStates, Math.Max(doc.LineCount, _lineEndStates.Length * 2));

        int oldValid = _validThroughLine;
        _validThroughLine = Math.Min(oldValid, first - 1);
        if (oldEnd > oldValid || first > viewportLast) return;

        // A custom grammar can use absolute line numbers. A shifted suffix
        // cannot be reused for that grammar, even if the first state matches.
        if (delta != 0 && lexer is not BuiltInSyntaxHighlighter) return;
        int newEnd = oldEnd + delta;
        if (delta != 0)
            Array.Copy(_lineEndStates, oldEnd, _lineEndStates, newEnd, oldValid - oldEnd + 1);

        for (int i = first; i <= Math.Min(viewportLast, oldValid + delta); i++)
        {
            int previous = _lineEndStates[i];
            int next = Scan(i, doc, lexer);
            _lineEndStates[i] = next;
            _validThroughLine = i;
            if (i >= newEnd && next == previous)
            {
                _validThroughLine = oldValid + delta;
                break;
            }
        }
    }
}
