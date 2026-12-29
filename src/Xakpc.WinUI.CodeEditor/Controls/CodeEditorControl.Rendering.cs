using System.Diagnostics;
using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.Graphics.Canvas.UI;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;
using Windows.UI.Text;
using Windows.UI.ViewManagement;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Xakpc.WinUI.CodeEditor.Controls;

public sealed partial class CodeEditorControl
{
    private sealed class Row : IDisposable
    {
        public int Index, SubRow, InputState, Start, Length, Offset;
        public List<RangeDecoration>? Styles;
        public required string Text;
        public required CanvasTextLayout Layout;
        public required CanvasCommandList Glyphs;
        public CanvasTextLayout? Number;
        public double NumberWidth;

        public void Dispose()
        {
            Glyphs.Dispose();
            Layout.Dispose();
            Number?.Dispose();
        }
    }

    private readonly List<SyntaxToken> _tokens = [];
    private readonly List<WrapSlice> _wrapSliceScratch = [];
    private string? _sliceText;
    private int _sliceColumns, _sliceTabSize;
    private readonly Color[] _palette = new Color[12];
    private int _builtInBrushOverrides;
    private Row?[] _rows = [];
    private readonly Dictionary<(int Line, int SubRow), Row> _wrappedRows = [];
    private readonly List<(int Line, int SubRow)> _evictWrappedKeys = [];
    private readonly Dictionary<int, CanvasTextLayout> _numberCache = [];
    private CanvasTextFormat? _format;
    private string _resolvedFontFamily = "Consolas";
    internal string? FontSource => _format?.FontFamily;
    private Color _background, _gutterBackground, _gutterForeground, _activeNumber, _divider, _selection, _current, _accentColor;
    private bool _paletteIsDark = true, _paletteHighContrast;
    private double _scale = 1, _pitch = 20, _advance = 8, _gutter, _baselineOffset;
    private int _wrapCols;
    private readonly SortedList<int, int> _widthCounts = new() { [0] = 1 };
    private bool _contrastPreview;
    private int _lastFirst;
    private bool _prefetchQueued;
    private int _prefetchLine;
    private bool _boundsValid;
    private int _boundsLineCount, _boundsMaxWidth;
    private double _boundsViewWidth, _boundsViewHeight, _boundsPitch, _boundsAdvance, _boundsScale;
    private bool _boundsShowLineNumbers, _boundsWordWrap;
    private bool _caretVisible;
    private float _caretLeft = float.NaN, _caretTop = float.NaN;
    private int? _pendingScrollLine;
    private bool _pendingScrollLineCenter;
    private bool _suppressScrollEvent;

    internal bool ContrastPreview
    {
        get => _contrastPreview;
        set { _contrastPreview = value; RefreshPalette(); }
    }

    internal int LayoutCapacity => _rows.Length;
    internal int WrappedLayoutCount => _wrappedRows.Count;
    internal double HorizontalMaximum => Horizontal.Maximum;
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
    private int FirstVisible => _projection.GetFirstLineAtOrAfterY(Vertical.Value);
    private int LastVisible => _projection.GetLastLineAtOrBeforeY(Vertical.Value + Viewport.ActualHeight);
    private float Snap(double dip) => (float)(Math.Round(dip * _scale) / _scale);
    private int Visual(TextPosition pos) => TextMetrics.ColToVisualCol(_doc.Lines[pos.Line], pos.Col, TabSize);

    private void OnViewportSizeChanged()
    {
        _boundsValid = false;
        UpdateBounds();
    }

    private void OnScrollChanged()
    {
        if (_suppressScrollEvent) return;
        DismissHover();
        SyncGutterWidgets();
        SyncViewZones();
        Repaint();
    }

    private void RefreshPalette()
    {
        if (_root is null) return;
        bool highContrast = _contrastPreview || _accessibility.HighContrast;
        bool isDark = !highContrast && ActualTheme != ElementTheme.Light;
        _paletteIsDark = isDark;
        _paletteHighContrast = highContrast;
        bool enabled = IsEnabled;
        // Host brushes and disabled text take precedence over built-in language colors.
        _builtInBrushOverrides = enabled ? 0 : -1;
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
            {
                _builtInBrushOverrides |= 1 << (int)kind;
                return WithOpacity(hostBrush!.Color, hostBrush.Opacity);
            }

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

        _accentColor = highContrast
            ? _uiSettings.UIElementColor(UIElementType.Highlight)
            : AccentProbe.Background is SolidColorBrush ab && ab.Color.A > 0
                ? ab.Color
                : _uiSettings.GetColorValue(UIColorType.Accent);

        _selection = !enabled
            ? Colors.Transparent
            : ResolveOverrideOrDefault("CodeEditorSelectionBrush", () =>
            {
                if (highContrast)
                    return WithOpacity(_uiSettings.UIElementColor(UIElementType.Highlight), 0.45);
                double opacity = isDark ? 0.38 : 0.28;
                return WithOpacity(_accentColor, opacity);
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
        ClearWrappedLayouts();
        foreach (var num in _numberCache.Values) num.Dispose();
        _numberCache.Clear();
        DisposeGutterDrawCaches();
    }

    private void ClearWrappedLayouts()
    {
        _sliceText = null;
        foreach (var row in _wrappedRows.Values) row.Dispose();
        _wrappedRows.Clear();
    }

    // Draw, caret, hit testing and navigation all use the same slice boundaries.
    private void PrepareSlices(string line)
    {
        int columns = Math.Max(1, _wrapCols);
        int tab = TabSize;
        if (ReferenceEquals(_sliceText, line) && _sliceColumns == columns && _sliceTabSize == tab) return;
        WordWrapMetrics.ComputeSlices(line, columns, tab, _wrapSliceScratch);
        _sliceText = line;
        _sliceColumns = columns;
        _sliceTabSize = tab;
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
        _projection.SetPitch(_pitch);
        _resolvedFontFamily = ResolveFontFamily();
        _format = new CanvasTextFormat
        {
            FontFamily = _resolvedFontFamily,
            FontSize = (float)effectiveFontSize,
            WordWrapping = CanvasWordWrapping.NoWrap
        };
        using var sample = new CanvasTextLayout(_surface, "M", _format, 1024, (float)_pitch);
        _advance = Math.Max(1, sample.LayoutBounds.Width);
        _baselineOffset = (_pitch - sample.LayoutBounds.Height) / 2;
        _format.IncrementalTabStop = (float)(TabSize * _advance);
        Caret.Height = _pitch;
        _wrapCols = 0;
        _boundsValid = false;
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
        bool wordWrap = WordWrap;

        if (_boundsValid &&
            _boundsLineCount == lineCount &&
            _boundsMaxWidth == maxWidth &&
            _boundsViewWidth == viewW &&
            _boundsViewHeight == viewH &&
            _boundsShowLineNumbers == showLineNumbers &&
            _boundsWordWrap == wordWrap &&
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
        _boundsWordWrap = wordWrap;
        _boundsPitch = _pitch;
        _boundsAdvance = _advance;
        _boundsScale = _scale;

        _gutter = ComputeGutterLayout();
        UpdateViewportClips();

        if (wordWrap)
        {
            double textW = Math.Max(_advance, WidthAvailable - ScrollBarThickness - 4);
            int nextWrapCols = Math.Max(1, (int)Math.Floor(textW / _advance));
            if (nextWrapCols != _wrapCols)
            {
                _wrapCols = nextWrapCols;
                ClearWrappedLayouts();
                var counts = new int[lineCount];
                int tab = TabSize;
                for (int i = 0; i < lineCount; i++)
                    counts[i] = WordWrapMetrics.CountWrappedRows(_doc.Lines[i], _wrapCols, tab);
                _projection.SetAllVisualRowCounts(counts);
            }
        }

        double contentHeight = _projection.TotalHeight;
        double contentWidth = wordWrap ? 0 : maxWidth * _advance + 8;
        bool vertical = contentHeight > viewH;
        double textWidth = Math.Max(0, WidthAvailable - (vertical ? ScrollBarThickness : 0));
        bool horizontal = !wordWrap && contentWidth > textWidth;
        if (horizontal && !vertical && contentHeight + ScrollBarThickness > viewH)
        {
            vertical = true;
            textWidth = Math.Max(0, WidthAvailable - ScrollBarThickness);
        }
        double viewHeight = Math.Max(0, viewH - (horizontal ? ScrollBarThickness : 0));

        _suppressScrollEvent = true;
        try
        {
            Vertical.ViewportSize = viewHeight;
            Vertical.SmallChange = _pitch;
            Vertical.LargeChange = viewHeight;
            Vertical.Maximum = vertical ? Math.Max(0, contentHeight - viewHeight) : 0;
            if (Vertical.Value > Vertical.Maximum) Vertical.Value = Vertical.Maximum;
            Vertical.Visibility = vertical ? Visibility.Visible : Visibility.Collapsed;
            Vertical.Margin = new Thickness(0, 0, 0, horizontal ? ScrollBarThickness : 0);

            Horizontal.ViewportSize = textWidth;
            Horizontal.SmallChange = _advance;
            Horizontal.LargeChange = textWidth;
            Horizontal.Maximum = horizontal ? Math.Max(0, contentWidth - textWidth) : 0;
            if (wordWrap || Horizontal.Value > Horizontal.Maximum) Horizontal.Value = Math.Min(Horizontal.Value, Horizontal.Maximum);
            Horizontal.Visibility = horizontal ? Visibility.Visible : Visibility.Collapsed;
            Horizontal.Margin = new Thickness(_gutter, 0, vertical ? ScrollBarThickness : 0, 0);
        }
        finally
        {
            _suppressScrollEvent = false;
        }

        int size = (int)Math.Ceiling(viewH / _pitch) + 5;
        if (_rows.Length != size)
        {
            foreach (var r in _rows) r?.Dispose();
            _rows = new Row?[size];
        }

        SyncGutterWidgets();
        SyncViewZones();
        TryApplyPendingScroll();
        if (repaint) Repaint();
    }

    /// <summary>Places the given line at the top or center without changing the selection. Defers cleanly if not yet laid out.</summary>
    public void ScrollToLine(int lineIndex, bool center = false)
    {
        int clamped = Math.Clamp(lineIndex, 0, LineCount - 1);
        if (!IsLoaded || Viewport is null || Viewport.ActualHeight <= 0)
        {
            _pendingScrollZoneId = null;
            _pendingScrollLine = clamped;
            _pendingScrollLineCenter = center;
            return;
        }

        _pendingScrollLine = null;
        double y = _projection.GetLineTop(clamped);
        if (center) y -= (Viewport.ActualHeight - _pitch) / 2;
        Vertical.Value = Math.Clamp(y, 0, Vertical.Maximum);
    }

    private void TryApplyPendingScroll()
    {
        if (!IsLoaded || Viewport is null || Viewport.ActualHeight <= 0) return;

        if (_pendingScrollLine is int line)
        {
            bool center = _pendingScrollLineCenter;
            _pendingScrollLine = null;
            ScrollToLine(line, center);
        }
        else if (_pendingScrollZoneId is int zoneId)
        {
            bool center = _pendingScrollZoneCenter;
            _pendingScrollZoneId = null;
            if (_viewZonesById.TryGetValue(zoneId, out var zone))
                ScrollToViewZone(zone, center);
        }
    }

    private void EnsureCaretVisible(bool repaint = true)
    {
        if (Viewport is null || Viewport.ActualHeight <= 0) return;
        var bounds = GetDocumentPositionRect(_doc.Caret);
        static double Reveal(double scroll, double start, double length, double viewport) =>
            Math.Min(start, Math.Max(scroll, start + length - viewport));
        double height = Math.Max(_pitch, Viewport.ActualHeight - (Horizontal.Visibility == Visibility.Visible ? ScrollBarThickness : 0));
        double width = Math.Max(4, WidthAvailable - (Vertical.Visibility == Visibility.Visible ? ScrollBarThickness : 0));
        double nextV = Reveal(Vertical.Value, bounds.Y, _pitch, height);
        if (Math.Abs(nextV - Vertical.Value) > 0.0001) Vertical.Value = Math.Clamp(nextV, 0, Vertical.Maximum);
        if (!WordWrap)
        {
            double nextH = Reveal(Horizontal.Value, bounds.X, 4, width);
            if (Math.Abs(nextH - Horizontal.Value) > 0.0001) Horizontal.Value = Math.Clamp(nextH, 0, Horizontal.Maximum);
        }
        if (repaint) Repaint();
    }

    private void Repaint()
    {
        if (_surface is null) return;
        PositionCaret();
        _surface.Invalidate();
    }

    private Rect GetDocumentPositionRect(TextPosition pos)
    {
        pos = _doc.Clamp(pos);
        string line = _doc.Lines[pos.Line];
        double lineTop = _projection.GetLineTop(pos.Line);
        if (!WordWrap || _wrapCols <= 0)
        {
            double x = TextMetrics.ColToVisualCol(line, pos.Col, TabSize) * _advance;
            return new Rect(x, lineTop, _advance, _pitch);
        }

        PrepareSlices(line);
        var (subRow, localCol) = WordWrapMetrics.FindSubRow(_wrapSliceScratch, pos.Col);
        var slice = _wrapSliceScratch[subRow];
        double wx = TextMetrics.ColToVisualCol(line.AsSpan(slice.Start, slice.Length), localCol, TabSize) * _advance;
        return new Rect(wx, lineTop + subRow * _pitch, _advance, _pitch);
    }

    /// <summary>Returns the viewport-relative bounding box in DIPs of a character cell.</summary>
    public Rect GetPositionBounds(TextPosition pos)
    {
        pos = _doc.Clamp(pos);
        var docRect = GetDocumentPositionRect(pos);
        double vx = _gutter + 8 + docRect.X - (WordWrap ? 0 : Horizontal.Value);
        double vy = docRect.Y - Vertical.Value;

        if (!WordWrap && _rows.Length > 0 && _rows[pos.Line % _rows.Length] is { } row &&
            row.Index == pos.Line && ReferenceEquals(row.Text, _doc.Lines[pos.Line]))
        {
            vx = ColumnX(row, pos.Col);
        }
        else if (WordWrap)
        {
            PrepareSlices(_doc.Lines[pos.Line]);
            var (subRow, _) = WordWrapMetrics.FindSubRow(_wrapSliceScratch, pos.Col);
            if (_wrappedRows.TryGetValue((pos.Line, subRow), out var wrow) && ReferenceEquals(wrow.Text, _doc.Lines[pos.Line]))
                vx = ColumnX(wrow, pos.Col);
        }

        return new Rect(vx, vy, _advance, _pitch);
    }

    private void PositionCaret()
    {
        if (SelectionMode == EditorSelectionMode.LineCursor || IsInputLocked)
        {
            if (_caretVisible || Caret.Visibility != Visibility.Collapsed)
            {
                _caretVisible = false;
                Caret.Visibility = Visibility.Collapsed;
            }
            return;
        }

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

        var bounds = GetPositionBounds(pos);
        double x = bounds.X;
        double y = bounds.Y;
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
        bool showCaret = _focused && SelectionMode == EditorSelectionMode.Caret && !IsInputLocked;
        double targetOpacity = showCaret ? 1 : 0;
        if (Caret.Opacity != targetOpacity) Caret.Opacity = targetOpacity;
        if (positionCaret) PositionCaret();
        if (showCaret && IsLoaded) _blink.Start();
    }

    private CanvasTextLayout GetLineNumberLayout(CanvasControl sender, int lineIndex)
    {
        if (!WordWrap && _rows.Length > 0 && _rows[lineIndex % _rows.Length] is { } row &&
            row.Index == lineIndex && row.Number is not null)
        {
            return row.Number;
        }

        if (_numberCache.TryGetValue(lineIndex, out var cached))
            return cached;

        var created = new CanvasTextLayout(sender, (lineIndex + 1).ToString(), _format, 1024, (float)_pitch);
        _numberCache[lineIndex] = created;
        return created;
    }

    private Row GetRow(CanvasControl sender, int i, int firstCol, int visible)
    {
        ref var slot = ref _rows[i % _rows.Length];
        string line = _doc.Lines[i];
        int state = _syntax.StateAt(i, _lexer);
        if (slot is not null && slot.Index == i && ReferenceEquals(slot.Text, line) &&
            slot.InputState == state && ReferenceEquals(slot.Styles, _stylesByLine?.GetValueOrDefault(i)) &&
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
        PrepareTokens(i, line, state, start, start + length);
        var built = BuildRow(sender, i, 0, line, state, start, length, offset, includeNumber: true);
        return slot = built;
    }

    private Row GetWrappedRow(CanvasControl sender, int i, int subRow, string line, int state, WrapSlice slice,
        int clipEnd, ref bool tokensReady)
    {
        var key = (i, subRow);
        if (_wrappedRows.TryGetValue(key, out var cached) &&
            ReferenceEquals(cached.Text, line) &&
            cached.InputState == state &&
            cached.Start == slice.Start &&
            cached.Length == slice.Length &&
            ReferenceEquals(cached.Styles, _stylesByLine?.GetValueOrDefault(i)))
        {
            Metrics.Hits++;
            return cached;
        }

        Metrics.Misses++;
        if (!tokensReady)
        {
            // Tokenize from the first miss through the last visible slice only once.
            PrepareTokens(i, line, state, slice.Start, clipEnd);
            tokensReady = true;
        }
        cached?.Dispose();
        var built = BuildRow(sender, i, subRow, line, state, slice.Start, slice.Length, 0, includeNumber: false);
        _wrappedRows[key] = built;
        return built;
    }

    private void PrepareTokens(int i, string line, int state, int start, int end)
    {
        Metrics.Tokenizations++;
        _tokens.Clear();
        if (line.Length > TextMetrics.WindowThreshold && _lexer is BuiltInSyntaxHighlighter builtIn)
            builtIn.TokenizeWindow(line, state, _tokens, start, end);
        else
            _lexer.TokenizeLine(i, line, state, _tokens);
    }

    private Row BuildRow(
        CanvasControl sender,
        int i,
        int subRow,
        string line,
        int state,
        int start,
        int length,
        int offset,
        bool includeNumber)
    {
        var layout = new CanvasTextLayout(sender, line.Substring(start, length), _format, 1_000_000, (float)_pitch);

        var customPalette = _lexer as ISyntaxStylePalette;
        int overrides = _lexer is BuiltInSyntaxHighlighter ? _builtInBrushOverrides : 0;
        foreach (var token in _tokens)
        {
            int a = Math.Max(start, token.Start);
            int b = Math.Min(start + length, token.Start + token.Length);
            if (a >= b) continue;

            int localStart = a - start;
            int localLen = b - a;
            Color color;
            if (token.PaletteSlot != 0 && customPalette is not null && (overrides & (1 << (int)token.Class)) == 0 &&
                customPalette.TryGetColor(token.PaletteSlot, _paletteIsDark, _paletteHighContrast, out uint argb))
            {
                color = Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
            }
            else if ((int)token.Class < _palette.Length)
            {
                color = _palette[(int)token.Class];
            }
            else
            {
                color = _palette[0];
            }

            layout.SetColor(localStart, localLen, color);

            if ((token.Style & TokenStyle.Bold) != 0)
                layout.SetFontWeight(localStart, localLen, FontWeights.Bold);

            if ((token.Style & TokenStyle.Italic) != 0 ||
                ((token.Style & TokenStyle.Regular) == 0 && token.Class == TokenClass.Comment))
                layout.SetFontStyle(localStart, localLen, FontStyle.Italic);

            if ((token.Style & TokenStyle.Underline) != 0)
                layout.SetUnderline(localStart, localLen, true);
        }

        // Apply inline Foreground and Underline RangeDecorations to the text layout.
        var styles = _stylesByLine?.GetValueOrDefault(i);
        if (styles is not null)
        {
            foreach (var dec in styles)
            {
                int decStart = i == dec.Start.Line ? dec.Start.Col : 0;
                int decEnd = i == dec.End.Line ? dec.End.Col : line.Length;
                int a = Math.Max(start, decStart);
                int b = Math.Min(start + length, decEnd);
                if (a >= b) continue;
                if (dec.Kind == DecorationKind.Foreground)
                    layout.SetColor(a - start, b - a, dec.Color);
                else
                    layout.SetUnderline(a - start, b - a, true);
            }
        }

        // Record the glyph runs once. Replaying the command list avoids
        // repeating the DirectWrite walk for every token on every frame.
        var glyphs = new CanvasCommandList(sender);
        using (var recording = glyphs.CreateDrawingSession())
        {
            recording.TextAntialiasing = SurfaceTextAntialiasing;
            recording.DrawTextLayout(layout, 0, 0, _palette[0]);
        }

        CanvasTextLayout? number = includeNumber
            ? new CanvasTextLayout(sender, (i + 1).ToString(), _format, 1024, (float)_pitch)
            : null;
        return new Row
        {
            Index = i,
            SubRow = subRow,
            Text = line,
            InputState = state,
            Start = start,
            Length = length,
            Offset = offset,
            Styles = styles,
            Layout = layout,
            Glyphs = glyphs,
            Number = number,
            NumberWidth = number?.LayoutBounds.Width ?? 0
        };
    }

    private double Origin(Row row) => _gutter + 8 + row.Offset * _advance - (WordWrap ? 0 : Horizontal.Value);

    private double ColumnX(Row row, int col)
    {
        if (col < row.Start || col > row.Start + row.Length)
            return _gutter + 8 + TextMetrics.ColToVisualCol(row.Text, col, TabSize) * _advance - (WordWrap ? 0 : Horizontal.Value);
        return Origin(row) + (row.Length == 0 ? 0 : row.Layout.GetCaretPosition(col - row.Start, false).X);
    }

    // Prepare two adjacent rows between frames. At most one request survives
    // rapid wheel or thumb changes. Never scan a distant unseen prefix here.
    private void QueueAdjacentRow(int first, int last)
    {
        if (WordWrap) return;
        _prefetchLine = first >= _lastFirst ? last + 1 : first - 1;
        _lastFirst = first;
        if (_prefetchQueued || _prefetchLine < 0 || _prefetchLine >= LineCount) return;
        _prefetchQueued = _queue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Normal, PrepareAdjacentRow);
    }

    private void PrepareAdjacentRow()
    {
        _prefetchQueued = false;
        int line = _prefetchLine;
        if (WordWrap || _surface is null || _format is null || !_surface.ReadyToDraw ||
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

    private void TrimWrappedLayouts(double scroll, double height)
    {
        // A single logical line may have thousands of visual rows. Keep at most
        // four rows beyond each viewport edge, and release previous text versions.
        _evictWrappedKeys.Clear();
        foreach (var (key, row) in _wrappedRows)
        {
            double top = _projection.GetLineTop(key.Line) + key.SubRow * _pitch - scroll;
            if (top + _pitch <= -4 * _pitch || top >= height + 4 * _pitch ||
                !ReferenceEquals(row.Text, _doc.Lines[key.Line]))
                _evictWrappedKeys.Add(key);
        }
        foreach (var key in _evictWrappedKeys)
        {
            if (_wrappedRows.Remove(key, out var row)) row.Dispose();
        }
    }

    private void Draw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        if (_format is null || _rows.Length == 0 || sender != _surface) return;
        long timestamp = Stopwatch.GetTimestamp();
        long misses = Metrics.Misses;
        if (_numberCache.Count > 512)
        {
            foreach (var old in _numberCache.Values) old.Dispose();
            _numberCache.Clear();
        }
        TrimGutterDrawCachesBeforeDraw();
        var ds = args.DrawingSession;
        ds.Clear(_background);
        ds.TextAntialiasing = SurfaceTextAntialiasing;
        int first = FirstVisible, last = LastVisible;
        int firstCol = WordWrap ? 0 : (int)(Horizontal.Value / _advance);
        int visible = (int)Math.Ceiling(WidthAvailable / _advance) + 2;
        _syntax.EnsureValidThrough(last, _doc, _lexer);
        double height = Viewport.ActualHeight, width = Viewport.ActualWidth;
        double scroll = Vertical.Value;
        int active = _doc.Caret.Line;
        var start = SelectionStart;
        var end = SelectionEnd;
        double scrollX = WordWrap ? 0 : Horizontal.Value;
        bool isLineCursor = SelectionMode == EditorSelectionMode.LineCursor;
        if (_wrappedRows.Count > 0) TrimWrappedLayouts(scroll, height);

        using (scrollX == 0 ? null : ds.CreateLayer(1, new Rect(_gutter, 0, Math.Max(0, width - _gutter), height)))
        {
            for (int i = first; i <= last; i++)
            {
                double lineTop = _projection.GetLineTop(i) - scroll;
                double lineCodeH = _projection.GetLineCodeHeight(i);

                // Per-line background decoration (drawn behind current-line and selection).
                bool hasDec = _lineDecorations.TryGetValue(i, out var lineDec);
                if (hasDec && lineDec.Background is { } decBg)
                {
                    ds.FillRectangle(new Rect(_gutter, Snap(lineTop), Math.Max(0, width - _gutter), lineCodeH), decBg);
                }

                if (HighlightCurrentLine && i == active)
                {
                    ds.FillRectangle(new Rect(_gutter, Snap(lineTop), Math.Max(0, width - _gutter), lineCodeH), _current);
                }

                if (!WordWrap)
                {
                    var row = GetRow(sender, i, firstCol, visible);
                    DrawRowVisuals(ds, sender, row, i, lineTop, start, end, scrollX);
                }
                else
                {
                    string line = _doc.Lines[i];
                    int state = _syntax.StateAt(i, _lexer);
                    PrepareSlices(line);
                    int firstRow = Math.Max(0, (int)Math.Floor(-lineTop / _pitch));
                    int lastRow = Math.Min(_wrapSliceScratch.Count - 1, (int)Math.Floor((height - lineTop) / _pitch));
                    if (firstRow > lastRow) continue;
                    var lastSlice = _wrapSliceScratch[lastRow];
                    int clipEnd = lastSlice.Start + lastSlice.Length;
                    bool tokensReady = false;
                    for (int s = firstRow; s <= lastRow; s++)
                    {
                        double subY = lineTop + s * _pitch;
                        var row = GetWrappedRow(sender, i, s, line, state, _wrapSliceScratch[s], clipEnd, ref tokensReady);
                        DrawRowVisuals(ds, sender, row, i, subY, start, end, 0);
                    }
                }
            }
        }

        if (_gutter > 0)
        {
            ds.TextAntialiasing = GutterTextAntialiasing;
            if (_gutterBackground.A > 0)
                ds.FillRectangle(new Rect(0, 0, _gutter, height), _gutterBackground);

            // Per-line gutter tints and left accent stripes.
            for (int i = first; i <= last; i++)
            {
                double lineTop = _projection.GetLineTop(i) - scroll;
                double lineCodeH = _projection.GetLineCodeHeight(i);
                bool hasDec = _lineDecorations.TryGetValue(i, out var lineDec);

                Color? gutterTint = hasDec ? (lineDec.GutterBackground ?? lineDec.Background) : null;
                if (gutterTint is { } gt)
                    ds.FillRectangle(new Rect(0, Snap(lineTop), _gutter, lineCodeH), gt);
                if (HighlightCurrentLine && isLineCursor && i == active)
                    ds.FillRectangle(new Rect(0, Snap(lineTop), _gutter, lineCodeH), _current);

                Color? accent = hasDec && lineDec.AccentBar is { } customAccent
                    ? customAccent
                    : (isLineCursor && i == active ? _accentColor : null);
                if (accent is { } barColor)
                {
                    double barW = hasDec && lineDec.AccentBarWidth > 0 ? lineDec.AccentBarWidth : 2;
                    ds.FillRectangle(new Rect(0, Snap(lineTop), barW, lineCodeH), barColor);
                }
            }

            ds.FillRectangle(new Rect(_gutter - 1 / _scale, 0, 1 / _scale, height), _divider);
            DrawGutterLanes(ds, sender, first, last, scroll, active);
        }

        PositionCaret();
        // Adjacent rows prepared by the dispatcher are outside this draw.
        Metrics.DrawMisses += Metrics.Misses - misses;
        QueueAdjacentRow(first, last);
        Metrics.Draw.Add(Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds);
        Metrics.Frames++;
        if (_loadStart != 0)
        {
            Metrics.Open = Stopwatch.GetElapsedTime(_loadStart).TotalMilliseconds;
            _loadStart = 0;
        }
    }

    private void DrawRowVisuals(
        CanvasDrawingSession ds,
        CanvasControl sender,
        Row row,
        int lineIndex,
        double y,
        TextPosition selStart,
        TextPosition selEnd,
        double scrollX)
    {
        // Range highlight decorations (drawn behind selection and text).
        bool hasLineRangeDecs = _overlaysByLine.TryGetValue(lineIndex, out var lineDecs);
        if (hasLineRangeDecs && lineDecs is not null)
        {
            foreach (var dec in lineDecs)
            {
                if (dec.Kind != DecorationKind.Highlight) continue;
                DrawRangeRect(ds, row, lineIndex, y, dec.Start, dec.End, dec.Color, extendToLineEnd: false);
            }
        }

        if (HasSelection && lineIndex >= selStart.Line && lineIndex <= selEnd.Line)
        {
            DrawRangeRect(ds, row, lineIndex, y, selStart, selEnd, _selection, extendToLineEnd: true);
        }

        ds.DrawImage(row.Glyphs, Snap(_gutter + 8 + row.Offset * _advance - scrollX), Snap(y + _baselineOffset));

        // Squiggle decorations (drawn under text).
        if (hasLineRangeDecs && lineDecs is not null)
        {
            foreach (var dec in lineDecs)
            {
                if (dec.Kind != DecorationKind.Squiggle) continue;
                int decStart = lineIndex == dec.Start.Line ? dec.Start.Col : 0;
                int decEnd = lineIndex == dec.End.Line ? dec.End.Col : row.Text.Length;
                int a = Math.Max(row.Start, decStart);
                int b = Math.Min(row.Start + row.Length, decEnd);
                if (a >= b) continue;
                double left = ColumnX(row, a);
                double right = ColumnX(row, b);
                if (right > left) DrawSquiggle(ds, left, right, y + _pitch - 2.5, dec.Color);
            }
        }
    }

    private void DrawRangeRect(
        CanvasDrawingSession ds,
        Row row,
        int lineIndex,
        double y,
        TextPosition rangeStart,
        TextPosition rangeEnd,
        Color color,
        bool extendToLineEnd)
    {
        int rStart = lineIndex == rangeStart.Line ? rangeStart.Col : 0;
        int rEnd = lineIndex == rangeEnd.Line ? rangeEnd.Col : row.Text.Length;
        int rowEnd = row.Start + row.Length;
        int a = Math.Max(row.Start, rStart);
        int b = Math.Min(rowEnd, rEnd);
        bool extendsPast = extendToLineEnd && lineIndex < rangeEnd.Line && rowEnd == row.Text.Length;
        if (a >= b && !extendsPast) return;

        double left = ColumnX(row, a);
        double right = extendsPast ? ColumnX(row, rowEnd) + _advance : ColumnX(row, b);
        if (right > left)
            ds.FillRectangle(new Rect(Snap(left), Snap(y), right - left, _pitch), color);
    }

    private static void DrawSquiggle(
        CanvasDrawingSession ds,
        double left,
        double right,
        double baselineY,
        Color color)
    {
        const float step = 3f;
        const float amp = 1.5f;
        float x = (float)left;
        float end = (float)right;
        float y = (float)baselineY;
        float prevY = y;
        bool up = true;
        while (x < end)
        {
            float nextX = Math.Min(end, x + step);
            float nextY = up ? y - amp : y + amp;
            ds.DrawLine(new Vector2(x, prevY), new Vector2(nextX, nextY), color, 1.1f);
            x = nextX;
            prevY = nextY;
            up = !up;
        }
    }
}
