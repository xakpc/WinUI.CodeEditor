using System.Diagnostics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.Graphics.Canvas.UI;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;
using Windows.UI.Text;
using Windows.UI.ViewManagement;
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
    private bool _boundsValid;
    private int _boundsLineCount, _boundsMaxWidth;
    private double _boundsViewWidth, _boundsViewHeight, _boundsPitch, _boundsAdvance, _boundsScale;
    private bool _boundsShowLineNumbers;
    private bool _caretVisible;
    private float _caretLeft = float.NaN, _caretTop = float.NaN;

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
    internal Color SelectionColor => _selection;
    internal Color TextColor => _palette[(int)TokenClass.Text];
    internal bool UsesClearType => _background.A == 255;

    private CanvasTextAntialiasing SurfaceTextAntialiasing =>
        _background.A == 255 ? CanvasTextAntialiasing.ClearType : CanvasTextAntialiasing.Grayscale;

    private CanvasTextAntialiasing GutterTextAntialiasing =>
        _background.A == 255 || _gutterBackground.A == 255
            ? CanvasTextAntialiasing.ClearType
            : CanvasTextAntialiasing.Grayscale;

    private double WidthAvailable => Math.Max(0, Viewport.ActualWidth - _gutter - 8);
    private int FirstVisible => Math.Min(LineCount - 1, (int)(Vertical.Value / _pitch));
    private int LastVisible => Math.Min(LineCount - 1, (int)((Vertical.Value + Viewport.ActualHeight) / _pitch));
    private float Snap(double dip) => (float)(Math.Round(dip * _scale) / _scale);
    private int Visual(TextPosition pos) => TextMetrics.ColToVisualCol(_doc.Lines[pos.Line], pos.Col, TabSize);

    private void RefreshPalette()
    {
        if (_root is null) return;
        bool highContrast = _contrastPreview || _accessibility.HighContrast;
        bool isDark = !highContrast && ActualTheme != ElementTheme.Light;
        bool enabled = IsEnabled;
        string theme = highContrast ? "HighContrast" : isDark ? "Dark" : "Light";
        var syntaxDict = GetSyntaxThemeDictionary(theme);

        Color ResolveOverrideOrDefault(string key, Func<Color> systemDefault)
        {
            if (TryFindHostBrush(theme, key, out var hostBrush))
                return WithOpacity(hostBrush!.Color, hostBrush.Opacity);
            return systemDefault();
        }

        static Color ProbeColor(Brush? brush, Color fallback, double opacity = 1.0) =>
            brush is SolidColorBrush solid
                ? WithOpacity(solid.Color, solid.Opacity * opacity)
                : WithOpacity(fallback, opacity);

        Color DisabledTextColor() => highContrast
            ? _uiSettings.UIElementColor(UIElementType.GrayText)
            : ProbeColor(DisabledProbe.Foreground,
                isDark ? Color.FromArgb(0x5D, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x5C, 0x00, 0x00, 0x00));

        bool hasLocalForeground = ReadLocalValue(ForegroundProperty) != DependencyProperty.UnsetValue &&
            Foreground is SolidColorBrush;

        Color SyntaxColor(TokenClass kind)
        {
            if (!enabled) return DisabledTextColor();

            if (kind == TokenClass.Text && hasLocalForeground && Foreground is SolidColorBrush localForeground)
                return WithOpacity(localForeground.Color, localForeground.Opacity);

            string key = $"Syntax{kind}Brush";
            if (TryFindHostBrush(theme, key, out var hostBrush))
                return WithOpacity(hostBrush!.Color, hostBrush.Opacity);

            if (highContrast)
            {
                return kind is TokenClass.Comment or TokenClass.Preprocessor
                    ? _uiSettings.UIElementColor(UIElementType.GrayText)
                    : _uiSettings.UIElementColor(UIElementType.WindowText);
            }

            return kind switch
            {
                TokenClass.Text => ProbeColor(PrimaryProbe.Foreground,
                    isDark ? Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0xE4, 0x00, 0x00, 0x00)),
                TokenClass.Comment => ProbeColor(isDark ? TertiaryProbe.Foreground : SecondaryProbe.Foreground,
                    isDark ? Color.FromArgb(0x8B, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x9E, 0x00, 0x00, 0x00)),
                TokenClass.Preprocessor => ProbeColor(SecondaryProbe.Foreground,
                    isDark ? Color.FromArgb(0xC5, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x9E, 0x00, 0x00, 0x00)),
                _ => syntaxDict is not null && syntaxDict.TryGetValue(key, out object? value) && value is SolidColorBrush b
                    ? WithOpacity(b.Color, b.Opacity)
                    : _palette[(int)TokenClass.Text]
            };
        }

        foreach (var kind in Enum.GetValues<TokenClass>())
            _palette[(int)kind] = SyntaxColor(kind);

        bool hasControlBackground = Background is SolidColorBrush;
        if (Background is SolidColorBrush controlBackground)
        {
            _background = WithOpacity(controlBackground.Color, controlBackground.Opacity);
        }
        else
        {
            _background = ResolveOverrideOrDefault("CodeEditorBackgroundBrush", () =>
                highContrast
                    ? _uiSettings.UIElementColor(UIElementType.Window)
                    : isDark
                        ? ProbeColor(DarkSurfaceProbe.Background, Color.FromArgb(0xFF, 0x20, 0x20, 0x20))
                        : ProbeColor(LightSurfaceProbe.Background, Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF)));
        }

        if (!enabled && !hasControlBackground && !highContrast && _background.A == 255)
        {
            Color disabledFill = ProbeColor(ControlProbe.Background,
                isDark ? Color.FromArgb(0x0B, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x4D, 0xF9, 0xF9, 0xF9));
            _background = CompositeOver(disabledFill, _background);
        }

        bool hasHostGutterBackground = TryFindHostBrush(theme, "CodeEditorGutterBackgroundBrush", out var hostGutterBrush);
        if (hasHostGutterBackground)
        {
            _gutterBackground = WithOpacity(hostGutterBrush!.Color, hostGutterBrush.Opacity);
        }
        else if (_background.A < 255)
        {
            _gutterBackground = Colors.Transparent;
        }
        else if (!enabled && !highContrast)
        {
            _gutterBackground = _background;
        }
        else
        {
            _gutterBackground = highContrast
                ? _uiSettings.UIElementColor(UIElementType.Window)
                : isDark
                    ? ProbeColor(DarkSurfaceProbe.BorderBrush, Color.FromArgb(0xFF, 0x1C, 0x1C, 0x1C))
                    : ProbeColor(LightSurfaceProbe.BorderBrush, Color.FromArgb(0xFF, 0xF9, 0xF9, 0xF9));
        }

        _gutterForeground = !enabled
            ? DisabledTextColor()
            : ResolveOverrideOrDefault("CodeEditorGutterForegroundBrush", () =>
                highContrast
                    ? _uiSettings.UIElementColor(UIElementType.GrayText)
                    : ProbeColor(TertiaryProbe.Foreground,
                        isDark ? Color.FromArgb(0x8B, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x72, 0x00, 0x00, 0x00)));

        _activeNumber = !enabled
            ? DisabledTextColor()
            : ResolveOverrideOrDefault("CodeEditorGutterActiveForegroundBrush", () =>
                highContrast
                    ? _uiSettings.UIElementColor(UIElementType.WindowText)
                    : ProbeColor(PrimaryProbe.Foreground,
                        isDark ? Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0xE4, 0x00, 0x00, 0x00)));

        _divider = ResolveOverrideOrDefault("CodeEditorGutterDividerBrush", () =>
            highContrast
                ? _uiSettings.UIElementColor(enabled ? UIElementType.WindowText : UIElementType.GrayText)
                : ProbeColor(ChromeProbe.BorderBrush,
                    isDark ? Color.FromArgb(0x15, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x0F, 0x00, 0x00, 0x00)));

        _current = !enabled
            ? Colors.Transparent
            : ResolveOverrideOrDefault("CodeEditorCurrentLineBrush", () =>
                highContrast
                    ? Colors.Transparent
                    : ProbeColor(ChromeProbe.Background,
                        isDark ? Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x09, 0x00, 0x00, 0x00)));

        _selection = !enabled
            ? Colors.Transparent
            : ResolveOverrideOrDefault("CodeEditorSelectionBrush", () =>
            {
                if (highContrast)
                    return WithOpacity(_uiSettings.UIElementColor(UIElementType.Highlight), 0.45);
                double opacity = isDark ? 0.38 : 0.28;
                if (AccentProbe.Background is SolidColorBrush accentBrush && accentBrush.Color.A > 0)
                    return WithOpacity(accentBrush.Color, accentBrush.Opacity * opacity);
                return WithOpacity(_uiSettings.GetColorValue(UIColorType.Accent), opacity);
            });

        Color caretColor = !enabled
            ? DisabledTextColor()
            : ResolveOverrideOrDefault("CodeEditorCaretBrush", () =>
                highContrast
                    ? _uiSettings.UIElementColor(UIElementType.WindowText)
                    : ProbeColor(PrimaryProbe.Foreground,
                        isDark ? Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0xE4, 0x00, 0x00, 0x00)));

        Caret.Fill = new SolidColorBrush(caretColor);
        RootBorder.Background = _background.A == 255 ? new SolidColorBrush(_background) : null;
        if (ReadLocalValue(BorderBrushProperty) != DependencyProperty.UnsetValue && BorderBrush is not null)
        {
            RootBorder.BorderBrush = BorderBrush;
        }
        else
        {
            Color borderColor = ResolveOverrideOrDefault("CodeEditorBorderBrush", () =>
                highContrast
                    ? _uiSettings.UIElementColor(enabled ? UIElementType.WindowText : UIElementType.GrayText)
                    : ProbeColor(ControlProbe.BorderBrush,
                        isDark ? Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x0F, 0x00, 0x00, 0x00)));
            RootBorder.BorderBrush = new SolidColorBrush(borderColor);
        }
        ClearLayouts();
        _surface?.Invalidate();
    }

    private ResourceDictionary? GetSyntaxThemeDictionary(string theme)
    {
        if (Resources.MergedDictionaries.Count == 0) return null;
        var generic = Resources.MergedDictionaries[0];
        if (generic.MergedDictionaries.Count == 0) return null;
        var colors = generic.MergedDictionaries[0];
        return colors.ThemeDictionaries.TryGetValue(theme, out object? dict) ? dict as ResourceDictionary : null;
    }

    private bool TryFindHostBrush(string theme, string key, out SolidColorBrush? brush)
    {
        if (TryFindBrush(Resources, theme, key, out brush, skipFirstMerged: true))
            return true;
        return TryFindBrush(Application.Current?.Resources, theme, key, out brush);
    }

    private static bool TryFindBrush(ResourceDictionary? dictionary, string theme, string key, out SolidColorBrush? brush,
        bool skipFirstMerged = false)
    {
        if (dictionary is null || dictionary is XamlControlsResources)
        {
            brush = null;
            return false;
        }

        if (TryFindInThemeDictionary(dictionary, theme, key, out brush))
            return true;

        if (TryFindLocal(dictionary, key, out object? local) && local is SolidColorBrush localBrush)
        {
            brush = localBrush;
            return true;
        }

        int start = skipFirstMerged ? 1 : 0;
        for (int i = dictionary.MergedDictionaries.Count - 1; i >= start; i--)
        {
            if (TryFindBrush(dictionary.MergedDictionaries[i], theme, key, out brush))
                return true;
        }

        brush = null;
        return false;
    }

    private static bool TryFindLocal(ResourceDictionary dictionary, string key, out object? value)
    {
        if (dictionary.Count > 0)
        {
            foreach (var entry in dictionary)
            {
                if (entry.Key is string k && k == key)
                {
                    value = entry.Value;
                    return true;
                }
            }
        }

        value = null;
        return false;
    }

    private static bool TryFindInThemeDictionary(ResourceDictionary dictionary, string theme, string key, out SolidColorBrush? brush)
    {
        if (dictionary.ThemeDictionaries.TryGetValue(theme, out object? themeObj) &&
            themeObj is ResourceDictionary themeDict &&
            themeDict.TryGetValue(key, out object? value) && value is SolidColorBrush found)
        {
            brush = found;
            return true;
        }

        if (theme == "Dark" &&
            dictionary.ThemeDictionaries.TryGetValue("Default", out object? defaultObj) &&
            defaultObj is ResourceDictionary defaultDict &&
            defaultDict.TryGetValue(key, out object? defaultValue) && defaultValue is SolidColorBrush defaultFound)
        {
            brush = defaultFound;
            return true;
        }

        brush = null;
        return false;
    }

    private static Color WithOpacity(Color color, double opacity)
    {
        if (opacity >= 1) return color;
        color.A = (byte)Math.Round(color.A * Math.Clamp(opacity, 0, 1));
        return color;
    }

    private static Color CompositeOver(Color foreground, Color background)
    {
        double alpha = foreground.A / 255.0;
        double inv = 1.0 - alpha;
        return Color.FromArgb(
            255,
            (byte)Math.Round(foreground.R * alpha + background.R * inv),
            (byte)Math.Round(foreground.G * alpha + background.G * inv),
            (byte)Math.Round(foreground.B * alpha + background.B * inv));
    }

    private bool TryFindHostFontFamily(string key, out FontFamily? fontFamily)
    {
        if (TryFindFontFamily(Resources, key, out fontFamily, skipFirstMerged: true))
            return true;
        return TryFindFontFamily(Application.Current?.Resources, key, out fontFamily);
    }

    private static bool TryFindFontFamily(ResourceDictionary? dictionary, string key, out FontFamily? fontFamily,
        bool skipFirstMerged = false)
    {
        if (dictionary is null || dictionary is XamlControlsResources)
        {
            fontFamily = null;
            return false;
        }

        if (TryFindLocal(dictionary, key, out object? value) && value is FontFamily found)
        {
            fontFamily = found;
            return true;
        }

        int start = skipFirstMerged ? 1 : 0;
        for (int i = dictionary.MergedDictionaries.Count - 1; i >= start; i--)
        {
            if (TryFindFontFamily(dictionary.MergedDictionaries[i], key, out fontFamily))
                return true;
        }

        fontFamily = null;
        return false;
    }

    private bool TryFindHostDouble(string key, out double number)
    {
        if (TryFindDouble(Resources, key, out number, skipFirstMerged: true))
            return true;
        return TryFindDouble(Application.Current?.Resources, key, out number);
    }

    private static bool TryFindDouble(ResourceDictionary? dictionary, string key, out double number,
        bool skipFirstMerged = false)
    {
        if (dictionary is null || dictionary is XamlControlsResources)
        {
            number = 0;
            return false;
        }

        if (TryFindLocal(dictionary, key, out object? value) && value is double found && double.IsFinite(found) && found > 0)
        {
            number = found;
            return true;
        }

        int start = skipFirstMerged ? 1 : 0;
        for (int i = dictionary.MergedDictionaries.Count - 1; i >= start; i--)
        {
            if (TryFindDouble(dictionary.MergedDictionaries[i], key, out number))
                return true;
        }

        number = 0;
        return false;
    }

    private string ResolveFontFamily()
    {
        const string defaultFontPath = "Xakpc.WinUI.CodeEditor/Assets/Fonts/Hack-Regular.ttf";
        string defaultFontFile = Path.Combine(AppContext.BaseDirectory, defaultFontPath);
        string defaultFontSource = File.Exists(defaultFontFile)
            ? new Uri(defaultFontFile).AbsoluteUri + "#Hack"
            : "ms-appx:///" + defaultFontPath + "#Hack";

        string? requested = null;
        if (ReadLocalValue(FontFamilyProperty) != DependencyProperty.UnsetValue &&
            FontFamily is { Source.Length: > 0 } localFont)
        {
            requested = localFont.Source;
        }
        else if (TryFindHostFontFamily("CodeEditorFontFamily", out var hostFont) &&
                 hostFont is { Source.Length: > 0 })
        {
            requested = hostFont.Source;
        }

        if (string.IsNullOrWhiteSpace(requested))
            return defaultFontSource;

        return ResolvePackagedFontUri(requested);
    }

    private static string ResolvePackagedFontUri(string source)
    {
        const string prefix = "ms-appx:///";
        int comma = source.IndexOf(',');
        string primary = (comma >= 0 ? source[..comma] : source).Trim();
        if (!primary.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return source;

        int hash = primary.IndexOf('#');
        string relative = (hash >= 0 ? primary[prefix.Length..hash] : primary[prefix.Length..]).Replace('/', Path.DirectorySeparatorChar);
        string fragment = hash >= 0 ? primary[hash..] : string.Empty;
        string localFile = Path.Combine(AppContext.BaseDirectory, relative);
        if (!File.Exists(localFile))
            return source;

        string resolvedPrimary = new Uri(localFile).AbsoluteUri + fragment;
        return comma >= 0 ? resolvedPrimary + source[comma..] : resolvedPrimary;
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
        double effectiveFontSize = ReadLocalValue(FontSizeProperty) != DependencyProperty.UnsetValue
            ? FontSize
            : TryFindHostDouble("CodeEditorFontSize", out double hostSize) ? hostSize : FontSize;
        _pitch = Math.Max(1, Math.Round(effectiveFontSize * 1.5));
        _format = new CanvasTextFormat
        {
            FontFamily = ResolveFontFamily(),
            FontSize = (float)effectiveFontSize,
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

    private const double ScrollBarThickness = 12;

    private static int CountDigits(int value)
    {
        int digits = 1;
        while (value >= 10)
        {
            value /= 10;
            digits++;
        }
        return digits;
    }

    private void UpdateBounds(bool repaint = true)
    {
        if (Viewport is null) return;
        int lineCount = LineCount;
        int maxWidth = _widthCounts.Keys[^1];
        double viewW = Viewport.ActualWidth;
        double viewH = Viewport.ActualHeight;
        bool showLineNumbers = ShowLineNumbers;

        if (_boundsValid &&
            _boundsLineCount == lineCount &&
            _boundsMaxWidth == maxWidth &&
            _boundsViewWidth == viewW &&
            _boundsViewHeight == viewH &&
            _boundsShowLineNumbers == showLineNumbers &&
            _boundsPitch == _pitch &&
            _boundsAdvance == _advance &&
            _boundsScale == _scale)
        {
            if (repaint) Repaint();
            return;
        }

        _boundsValid = true;
        _boundsLineCount = lineCount;
        _boundsMaxWidth = maxWidth;
        _boundsViewWidth = viewW;
        _boundsViewHeight = viewH;
        _boundsShowLineNumbers = showLineNumbers;
        _boundsPitch = _pitch;
        _boundsAdvance = _advance;
        _boundsScale = _scale;

        _gutter = showLineNumbers ? Snap(20 + Math.Max(2, CountDigits(lineCount)) * _advance) : 0;
        double contentHeight = lineCount * _pitch;
        double contentWidth = maxWidth * _advance + 8;
        bool vertical = contentHeight > viewH;
        double textWidth = Math.Max(0, WidthAvailable - (vertical ? ScrollBarThickness : 0));
        bool horizontal = contentWidth > textWidth;
        if (horizontal && !vertical && contentHeight + ScrollBarThickness > viewH)
        {
            vertical = true;
            textWidth = Math.Max(0, WidthAvailable - ScrollBarThickness);
        }
        double viewHeight = Math.Max(0, viewH - (horizontal ? ScrollBarThickness : 0));

        Vertical.ViewportSize = viewHeight;
        Vertical.SmallChange = _pitch;
        Vertical.LargeChange = viewHeight;
        Vertical.Maximum = vertical ? Math.Max(0, contentHeight - viewHeight) : 0;
        Vertical.Visibility = vertical ? Visibility.Visible : Visibility.Collapsed;
        Vertical.Margin = new Thickness(0, 0, 0, horizontal ? ScrollBarThickness : 0);

        Horizontal.ViewportSize = textWidth;
        Horizontal.SmallChange = _advance;
        Horizontal.LargeChange = textWidth;
        Horizontal.Maximum = horizontal ? Math.Max(0, contentWidth - textWidth) : 0;
        Horizontal.Visibility = horizontal ? Visibility.Visible : Visibility.Collapsed;
        Horizontal.Margin = new Thickness(_gutter, 0, vertical ? ScrollBarThickness : 0, 0);

        int size = (int)Math.Ceiling(viewH / _pitch) + 5;
        if (_rows.Length != size)
        {
            ClearLayouts();
            _rows = new Row?[size];
        }
        if (repaint) Repaint();
    }

    /// <summary>Places the given line at the top or center without changing the selection.</summary>
    public void ScrollToLine(int lineIndex, bool center = false)
    {
        double y = Math.Clamp(lineIndex, 0, LineCount - 1) * _pitch;
        if (center) y -= (Viewport.ActualHeight - _pitch) / 2;
        Vertical.Value = Math.Clamp(y, 0, Vertical.Maximum);
    }

    private void EnsureCaretVisible(bool repaint = true)
    {
        if (Viewport is null || Viewport.ActualHeight <= 0) return;
        double y = _doc.Caret.Line * _pitch;
        double x = Visual(_doc.Caret) * _advance;
        static double Reveal(double scroll, double start, double length, double viewport) =>
            Math.Min(start, Math.Max(scroll, start + length - viewport));
        double height = Math.Max(_pitch, Viewport.ActualHeight - (Horizontal.Visibility == Visibility.Visible ? ScrollBarThickness : 0));
        double width = Math.Max(4, WidthAvailable - (Vertical.Visibility == Visibility.Visible ? ScrollBarThickness : 0));
        double nextV = Reveal(Vertical.Value, y, _pitch, height);
        if (Math.Abs(nextV - Vertical.Value) > 0.0001) Vertical.Value = nextV;
        double nextH = Reveal(Horizontal.Value, x, 4, width);
        if (Math.Abs(nextH - Horizontal.Value) > 0.0001) Horizontal.Value = nextH;
        if (repaint) Repaint();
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
            if (_caretVisible || Caret.Visibility != Visibility.Collapsed)
            {
                _caretVisible = false;
                Caret.Visibility = Visibility.Collapsed;
            }
            return;
        }
        double x = _gutter + 8 + Visual(pos) * _advance - Horizontal.Value;
        if (_rows.Length > 0 && _rows[pos.Line % _rows.Length] is { } row &&
            row.Index == pos.Line && ReferenceEquals(row.Text, _doc.Lines[pos.Line]))
            x = ColumnX(row, pos.Col);
        double y = pos.Line * _pitch - Vertical.Value;
        bool visible = _focused && x >= _gutter && x + 2 <= Viewport.ActualWidth &&
            y >= 0 && y + _pitch <= Viewport.ActualHeight;
        if (_caretVisible != visible)
        {
            _caretVisible = visible;
            Caret.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }
        if (!visible) return;
        float left = Snap(x);
        float top = Snap(y);
        if (left != _caretLeft)
        {
            _caretLeft = left;
            Canvas.SetLeft(Caret, left);
        }
        if (top != _caretTop)
        {
            _caretTop = top;
            Canvas.SetTop(Caret, top);
        }
    }

    private void ResetBlink(bool positionCaret = true)
    {
        if (_blink.IsRunning) _blink.Stop();
        double targetOpacity = _focused ? 1 : 0;
        if (Caret.Opacity != targetOpacity) Caret.Opacity = targetOpacity;
        if (positionCaret) PositionCaret();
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
        if (line.Length > TextMetrics.WindowThreshold && _lexer is BuiltInSyntaxHighlighter builtIn)
            builtIn.TokenizeWindow(line, state, _tokens, start, start + length);
        else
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
            recording.TextAntialiasing = SurfaceTextAntialiasing;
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
        ds.TextAntialiasing = SurfaceTextAntialiasing;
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
            ds.TextAntialiasing = GutterTextAntialiasing;
            if (_gutterBackground.A > 0)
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
