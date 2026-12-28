using System.Diagnostics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.Graphics.Canvas.UI;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;
using Windows.UI.Text;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Xakpc.WinUI.CodeEditor.Controls;

public sealed partial class CodeEditorControl
{
    private sealed class Row : IDisposable
    {
        public int Index, InputState, Start, Length, Offset;
        public required string Text;
        public required CanvasTextLayout Layout;
        public required CanvasCommandList Glyphs;
        public required CanvasTextLayout Number;
        public double NumberWidth;

        public void Dispose()
        {
            Glyphs.Dispose();
            Layout.Dispose();
            Number.Dispose();
        }
    }

    private readonly List<SyntaxToken> _tokens = [];
    private readonly Color[] _palette = new Color[12];
    private Row?[] _rows = [];
    private CanvasTextFormat? _format;
    internal string? FontSource => _format?.FontFamily;
    private Color _background, _gutterBackground, _gutterForeground, _activeNumber, _divider, _selection, _current;
    private double _scale = 1, _pitch = 20, _advance = 8, _gutter, _baselineOffset;
    private readonly SortedList<int, int> _widthCounts = new() { [0] = 1 };
    private bool _contrastPreview;
    private int _lastFirst;
    private bool _prefetchQueued;
    private int _prefetchLine;

    internal bool ContrastPreview
    {
        get => _contrastPreview;
        set { _contrastPreview = value; RefreshPalette(); }
    }

    internal int LayoutCapacity => _rows.Length;
    internal bool HasRenderResources => _surface is not null && _format is not null;
    internal int VisibleStart => FirstVisible;
    internal int WidestLayout => _rows.Max(row => row?.Length ?? 0);
    internal double ScrollX => Horizontal.Value;
    internal Color SurfaceColor => _background;

    private double WidthAvailable => Math.Max(0, Viewport.ActualWidth - _gutter - 8);
    private int FirstVisible => Math.Min(LineCount - 1, (int)(Vertical.Value / _pitch));
    private int LastVisible => Math.Min(LineCount - 1, (int)((Vertical.Value + Viewport.ActualHeight) / _pitch));
    private float Snap(double dip) => (float)(Math.Round(dip * _scale) / _scale);
    private int Visual(TextPosition pos) => TextMetrics.ColToVisualCol(_doc.Lines[pos.Line], pos.Col, TabSize);

    private void RefreshPalette()
    {
        if (_root is null) return;
        string theme = _contrastPreview || _accessibility.HighContrast ? "HighContrast" : ActualTheme.ToString();
        var colors = Resources.MergedDictionaries[0].MergedDictionaries[0];
        var dictionary = (ResourceDictionary)colors.ThemeDictionaries[theme];
        SolidColorBrush Brush(string key)
        {
            if (Application.Current.Resources.TryGetValue(key, out var value) && value is SolidColorBrush app)
                return app;
            return (SolidColorBrush)dictionary[key];
        }

        foreach (var kind in Enum.GetValues<TokenClass>())
            _palette[(int)kind] = Brush($"Syntax{kind}Brush").Color;
        _background = Brush("CodeEditorBackgroundBrush").Color;
        _background.A = 255;
        _gutterBackground = Brush("CodeEditorGutterBackgroundBrush").Color;
        _gutterForeground = Brush("CodeEditorGutterForegroundBrush").Color;
        _activeNumber = Brush("CodeEditorGutterActiveForegroundBrush").Color;
        _divider = Brush("CodeEditorGutterDividerBrush").Color;
        _current = Brush("CodeEditorCurrentLineBrush").Color;
        _selection = Brush("CodeEditorSelectionBrush").Color;
        Caret.Fill = Brush("CodeEditorCaretBrush");
        ClearLayouts();
        _surface?.Invalidate();
    }

    private void ClearLayouts()
    {
        foreach (var row in _rows) row?.Dispose();
        Array.Clear(_rows);
    }

    private void CreateResources(CanvasControl sender, CanvasCreateResourcesEventArgs args) => ResetFormat();

    private void ResetFormat()
    {
        if (_surface is null || _root is null) return;
        ClearLayouts();
        _format?.Dispose();
        _scale = _root.RasterizationScale;
        _pitch = Math.Max(1, Math.Round(FontSize * 1.5));
        const string fontPath = "Xakpc.WinUI.CodeEditor/Assets/Fonts/Hack-Regular.ttf";
        string fontFile = Path.Combine(AppContext.BaseDirectory, fontPath);
        _format = new CanvasTextFormat
        {
            FontFamily = File.Exists(fontFile) ? new Uri(fontFile).AbsoluteUri + "#Hack" : "ms-appx:///" + fontPath + "#Hack",
            FontSize = (float)FontSize,
            WordWrapping = CanvasWordWrapping.NoWrap
        };
        using var sample = new CanvasTextLayout(_surface, "M", _format, 1024, (float)_pitch);
        _advance = Math.Max(1, sample.LayoutBounds.Width);
        _baselineOffset = (_pitch - sample.LayoutBounds.Height) / 2;
        _format.IncrementalTabStop = (float)(TabSize * _advance);
        Caret.Height = _pitch;
        UpdateBounds();
        EnsureCaretVisible();
    }

    // Count the display widths of logical lines. Remove the old range before
    // mutation so shrinking the longest line needs no scan of unaffected text.
    private void UpdateWidths(int first, int last, bool reset, bool remove = false)
    {
        if (reset) _widthCounts.Clear();
        int tab = TabSize;
        for (int i = first; i <= last; i++)
        {
            string line = _doc.Lines[i];
            int width = TextMetrics.ColToVisualCol(line, line.Length, tab);
            _widthCounts.TryGetValue(width, out int count);
            if (remove && count <= 1) _widthCounts.Remove(width);
            else _widthCounts[width] = count + (remove ? -1 : 1);
        }
    }

    private void UpdateBounds()
    {
        if (Viewport is null) return;
        _gutter = ShowLineNumbers ? Snap(20 + Math.Max(2, LineCount.ToString().Length) * _advance) : 0;
        Vertical.ViewportSize = Viewport.ActualHeight;
        Vertical.SmallChange = _pitch;
        Vertical.LargeChange = Viewport.ActualHeight;
        Vertical.Maximum = Math.Max(0, LineCount * _pitch - Viewport.ActualHeight);
        Horizontal.ViewportSize = WidthAvailable;
        Horizontal.SmallChange = _advance;
        Horizontal.LargeChange = WidthAvailable;
        Horizontal.Maximum = Math.Max(0, _widthCounts.Keys[^1] * _advance + 8 - WidthAvailable);
        int size = (int)Math.Ceiling(Viewport.ActualHeight / _pitch) + 5;
        if (_rows.Length != size)
        {
            ClearLayouts();
            _rows = new Row?[size];
        }
        Repaint();
    }

    /// <summary>Places the given line at the top or center without changing the selection.</summary>
    public void ScrollToLine(int lineIndex, bool center = false)
    {
        double y = Math.Clamp(lineIndex, 0, LineCount - 1) * _pitch;
        if (center) y -= (Viewport.ActualHeight - _pitch) / 2;
        Vertical.Value = Math.Clamp(y, 0, Vertical.Maximum);
    }

    private void EnsureCaretVisible()
    {
        if (Viewport is null || Viewport.ActualHeight <= 0) return;
        double y = _doc.Caret.Line * _pitch;
        double x = Visual(_doc.Caret) * _advance;
        static double Reveal(double scroll, double start, double length, double viewport) =>
            Math.Min(start, Math.Max(scroll, start + length - viewport));
        Vertical.Value = Reveal(Vertical.Value, y, _pitch, Viewport.ActualHeight);
        Horizontal.Value = Reveal(Horizontal.Value, x, 4, WidthAvailable);
        Repaint();
    }

    private void Repaint()
    {
        if (_surface is null) return;
        PositionCaret();
        _surface.Invalidate();
    }

    private void PositionCaret()
    {
        var pos = _doc.Caret;
        if (!_focused || pos.Line < FirstVisible || pos.Line > LastVisible)
        {
            Caret.Visibility = Visibility.Collapsed;
            return;
        }
        double x = _gutter + 8 + Visual(pos) * _advance - Horizontal.Value;
        if (_rows.Length > 0 && _rows[pos.Line % _rows.Length] is { } row &&
            row.Index == pos.Line && ReferenceEquals(row.Text, _doc.Lines[pos.Line]))
            x = ColumnX(row, pos.Col);
        double y = pos.Line * _pitch - Vertical.Value;
        Caret.Visibility = _focused && x >= _gutter && x + 2 <= Viewport.ActualWidth &&
            y >= 0 && y + _pitch <= Viewport.ActualHeight ? Visibility.Visible : Visibility.Collapsed;
        Canvas.SetLeft(Caret, Snap(x));
        Canvas.SetTop(Caret, Snap(y));
    }

    private void ResetBlink()
    {
        _blink.Stop();
        Caret.Opacity = _focused ? 1 : 0;
        PositionCaret();
        if (_focused && IsLoaded) _blink.Start();
    }

    private Row GetRow(CanvasControl sender, int i, int firstCol, int visible)
    {
        ref var slot = ref _rows[i % _rows.Length];
        string line = _doc.Lines[i];
        int state = _syntax.StateAt(i, _lexer);
        if (slot is not null && slot.Index == i && ReferenceEquals(slot.Text, line) && slot.InputState == state &&
            (line.Length <= TextMetrics.WindowThreshold ||
             (slot.Start == 0 || slot.Offset <= firstCol) &&
             (slot.Start + slot.Length == line.Length || slot.Offset + slot.Length >= firstCol + visible)))
        {
            Metrics.Hits++;
            return slot;
        }

        Metrics.Misses++;
        slot?.Dispose();
        slot = null;
        var (start, length, offset) = TextMetrics.ComputeHorizontalWindow(line, firstCol, visible, TabSize);
        var layout = new CanvasTextLayout(sender, line.Substring(start, length), _format, 1_000_000, (float)_pitch);
        _tokens.Clear();
        _lexer.TokenizeLine(i, line, state, _tokens);
        foreach (var token in _tokens)
        {
            int a = Math.Max(start, token.Start);
            int b = Math.Min(start + length, token.Start + token.Length);
            if (a >= b || (int)token.Class >= _palette.Length) continue;
            layout.SetColor(a - start, b - a, _palette[(int)token.Class]);
            if (token.Class == TokenClass.Comment) layout.SetFontStyle(a - start, b - a, FontStyle.Italic);
        }
        // Record the glyph runs once. Replaying the command list avoids
        // repeating the DirectWrite walk for every token on every frame.
        var glyphs = new CanvasCommandList(sender);
        using (var recording = glyphs.CreateDrawingSession())
        {
            recording.TextAntialiasing = CanvasTextAntialiasing.ClearType;
            recording.DrawTextLayout(layout, 0, 0, _palette[0]);
        }
        var number = new CanvasTextLayout(sender, (i + 1).ToString(), _format, 1024, (float)_pitch);
        return slot = new Row
        {
            Index = i, Text = line, InputState = state, Start = start, Length = length, Offset = offset,
            Layout = layout, Glyphs = glyphs, Number = number, NumberWidth = number.LayoutBounds.Width
        };
    }

    private double Origin(Row row) => _gutter + 8 + row.Offset * _advance - Horizontal.Value;

    private double ColumnX(Row row, int col)
    {
        if (col < row.Start || col > row.Start + row.Length)
            return _gutter + 8 + TextMetrics.ColToVisualCol(row.Text, col, TabSize) * _advance - Horizontal.Value;
        return Origin(row) + (row.Length == 0 ? 0 : row.Layout.GetCaretPosition(col - row.Start, false).X);
    }

    // Prepare two adjacent rows between frames. At most one request survives
    // rapid wheel or thumb changes. Never scan a distant unseen prefix here.
    private void QueueAdjacentRow(int first, int last)
    {
        _prefetchLine = first >= _lastFirst ? last + 1 : first - 1;
        _lastFirst = first;
        if (_prefetchQueued || _prefetchLine < 0 || _prefetchLine >= LineCount) return;
        _prefetchQueued = _queue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Normal, PrepareAdjacentRow);
    }

    private void PrepareAdjacentRow()
    {
        _prefetchQueued = false;
        int line = _prefetchLine;
        if (_surface is null || _format is null || !_surface.ReadyToDraw ||
            line < 0 || line >= LineCount || (line != FirstVisible - 1 && line != LastVisible + 1) ||
            _doc.Lines[line].Length > TextMetrics.WindowThreshold || !_syntax.HasInput(line)) return;
        GetRow(_surface, line, 0, 0);
        int next = line + (line > LastVisible ? 1 : -1);
        if (next >= 0 && next < LineCount && _doc.Lines[next].Length <= TextMetrics.WindowThreshold)
        {
            _syntax.EnsureValidThrough(next - 1, _doc, _lexer);
            GetRow(_surface, next, 0, 0);
        }
    }

    private void Draw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        if (_format is null || _rows.Length == 0 || sender != _surface) return;
        long timestamp = Stopwatch.GetTimestamp();
        var ds = args.DrawingSession;
        ds.Clear(_background);
        ds.TextAntialiasing = CanvasTextAntialiasing.ClearType;
        int first = FirstVisible, last = LastVisible;
        int firstCol = (int)(Horizontal.Value / _advance);
        int visible = (int)Math.Ceiling(WidthAvailable / _advance) + 2;
        _syntax.EnsureValidThrough(last, _doc, _lexer);
        double height = Viewport.ActualHeight, width = Viewport.ActualWidth;
        double scroll = Vertical.Value;
        int active = _doc.Caret.Line;
        var start = SelectionStart;
        var end = SelectionEnd;
        // With no horizontal offset every glyph starts inside the text area.
        // The opaque gutter also covers any italic overhang.
        double scrollX = Horizontal.Value;
        using (scrollX == 0 ? null : ds.CreateLayer(1, new Rect(_gutter, 0, Math.Max(0, width - _gutter), height)))
        {
            if (HighlightCurrentLine)
                ds.FillRectangle(new Rect(_gutter, Snap(active * _pitch - scroll), width, _pitch), _current);
            for (int i = first; i <= last; i++)
            {
                var row = GetRow(sender, i, firstCol, visible);
                double y = i * _pitch - scroll;
                if (HasSelection && i >= start.Line && i <= end.Line)
                {
                    double left = ColumnX(row, i == start.Line ? start.Col : 0);
                    double right = i == end.Line ? ColumnX(row, end.Col) : ColumnX(row, row.Text.Length) + _advance;
                    if (right > left) ds.FillRectangle(new Rect(Snap(left), Snap(y), right - left, _pitch), _selection);
                }
                ds.DrawImage(row.Glyphs, Snap(_gutter + 8 + row.Offset * _advance - scrollX), Snap(y + _baselineOffset));
            }
        }
        if (_gutter > 0)
        {
            ds.FillRectangle(new Rect(0, 0, _gutter, height), _gutterBackground);
            ds.FillRectangle(new Rect(_gutter - 1 / _scale, 0, 1 / _scale, height), _divider);
            for (int i = first; i <= last; i++)
            {
                var row = _rows[i % _rows.Length]!;
                ds.DrawTextLayout(row.Number, Snap(_gutter - 10 - row.NumberWidth),
                    Snap(i * _pitch - scroll + _baselineOffset), i == active ? _activeNumber : _gutterForeground);
            }
        }

        PositionCaret();
        QueueAdjacentRow(first, last);
        Metrics.Draw.Add(Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds);
        Metrics.Frames++;
        if (_loadStart != 0)
        {
            Metrics.Open = Stopwatch.GetElapsedTime(_loadStart).TotalMilliseconds;
            _loadStart = 0;
        }
    }
}
