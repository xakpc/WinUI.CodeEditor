using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Windows.ApplicationModel.DataTransfer;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Xakpc.WinUI.CodeEditor.Playground.Controls;

/// <summary>
/// WinUI-Gallery-style sample card with a live example surface, right-hand configuration options,
/// optional event output, and an inline collapsible Source code panel with live <c>$(Key)</c> substitutions.
/// </summary>
[ContentProperty(Name = nameof(Example))]
public sealed partial class ControlExample : UserControl
{
    public static readonly DependencyProperty HeaderTextProperty = DependencyProperty.Register(
        nameof(HeaderText), typeof(string), typeof(ControlExample),
        new PropertyMetadata(string.Empty, OnHeaderChanged));

    public static readonly DependencyProperty ExampleProperty = DependencyProperty.Register(
        nameof(Example), typeof(object), typeof(ControlExample),
        new PropertyMetadata(null, OnExampleChanged));

    public static readonly DependencyProperty OptionsProperty = DependencyProperty.Register(
        nameof(Options), typeof(object), typeof(ControlExample),
        new PropertyMetadata(null, OnSideChanged));

    public static readonly DependencyProperty OutputProperty = DependencyProperty.Register(
        nameof(Output), typeof(object), typeof(ControlExample),
        new PropertyMetadata(null, OnSideChanged));

    public static readonly DependencyProperty XamlProperty = DependencyProperty.Register(
        nameof(Xaml), typeof(string), typeof(ControlExample),
        new PropertyMetadata(null, OnTemplateChanged));

    public static readonly DependencyProperty CSharpProperty = DependencyProperty.Register(
        nameof(CSharp), typeof(string), typeof(ControlExample),
        new PropertyMetadata(null, OnTemplateChanged));

    public static readonly DependencyProperty XamlSourceProperty = DependencyProperty.Register(
        nameof(XamlSource), typeof(string), typeof(ControlExample),
        new PropertyMetadata(null, OnTemplateChanged));

    public static readonly DependencyProperty CSharpSourceProperty = DependencyProperty.Register(
        nameof(CSharpSource), typeof(string), typeof(ControlExample),
        new PropertyMetadata(null, OnTemplateChanged));

    private readonly List<ControlExampleSubstitution> _substitutions = [];
    private readonly HashSet<ControlExampleSubstitution> _subscribed = [];
    private string? _cachedXamlTemplate;
    private string? _cachedCSharpTemplate;
    private bool _codeDirty = true;
    private int _copyVersion;

    public ControlExample()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public string HeaderText
    {
        get => (string)GetValue(HeaderTextProperty);
        set => SetValue(HeaderTextProperty, value);
    }

    public object? Example
    {
        get => GetValue(ExampleProperty);
        set => SetValue(ExampleProperty, value);
    }

    public object? Options
    {
        get => GetValue(OptionsProperty);
        set => SetValue(OptionsProperty, value);
    }

    public object? Output
    {
        get => GetValue(OutputProperty);
        set => SetValue(OutputProperty, value);
    }

    public string? Xaml
    {
        get => (string?)GetValue(XamlProperty);
        set => SetValue(XamlProperty, value);
    }

    public string? CSharp
    {
        get => (string?)GetValue(CSharpProperty);
        set => SetValue(CSharpProperty, value);
    }

    public string? XamlSource
    {
        get => (string?)GetValue(XamlSourceProperty);
        set => SetValue(XamlSourceProperty, value);
    }

    public string? CSharpSource
    {
        get => (string?)GetValue(CSharpSourceProperty);
        set => SetValue(CSharpSourceProperty, value);
    }

    public IList<ControlExampleSubstitution> Substitutions => _substitutions;

    /// <summary>
    /// Re-evaluates all <c>$(Key)</c> substitutions and refreshes the visible source code view.
    /// </summary>
    public void RefreshCode()
    {
        _codeDirty = true;
        if (SourceExpander.IsExpanded) ApplyActiveCode();
    }

    internal (string Xaml, string CSharp) GetRenderedSources()
    {
        EnsureTemplatesLoaded();
        return (ApplySubstitutions(_cachedXamlTemplate), ApplySubstitutions(_cachedCSharpTemplate));
    }

#if EDITOR_PERF
    internal async Task VerifySourcePanelAsync()
    {
        var (xaml, csharp) = GetRenderedSources();
        if (string.IsNullOrWhiteSpace(xaml) || xaml.Contains("$("))
            throw new InvalidOperationException($"Invalid XAML snippet on '{HeaderText}'.");
        if (string.IsNullOrWhiteSpace(csharp) || csharp.Contains("$("))
            throw new InvalidOperationException($"Invalid C# snippet on '{HeaderText}'.");

        SourceExpander.IsExpanded = true;
        UpdateLayout();
        await Task.Delay(30);
        CodeTabs.SelectedItem = XamlTab;
        UpdateLayout();
        if (CodeViewer.GetText() != xaml)
            throw new InvalidOperationException($"XAML tab did not render expected snippet on '{HeaderText}'.");

        CodeTabs.SelectedItem = CSharpTab;
        UpdateLayout();
        await Task.Delay(20);
        if (CodeViewer.GetText() != csharp)
            throw new InvalidOperationException($"C# tab did not render expected snippet on '{HeaderText}'.");

        SourceExpander.IsExpanded = false;
        UpdateLayout();
    }
#endif

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        foreach (var sub in _substitutions)
        {
            if (_subscribed.Add(sub)) sub.ValueChanged += OnSubstitutionChanged;
        }
        EnsureTemplatesLoaded();
        UpdateSourceChrome();
        if (SourceExpander.IsExpanded) ApplyActiveCode();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        foreach (var sub in _subscribed) sub.ValueChanged -= OnSubstitutionChanged;
        _subscribed.Clear();
    }

    private void OnSubstitutionChanged()
    {
        _codeDirty = true;
        if (SourceExpander.IsExpanded) ApplyActiveCode();
    }

    private void OnSourceExpanding(Expander sender, ExpanderExpandingEventArgs args)
    {
        EnsureTemplatesLoaded();
        UpdateSourceChrome();
        if (_codeDirty || CodeViewer.LineCount <= 1) ApplyActiveCode();
    }

    private void OnCodeTabChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (SourceExpander.IsExpanded) ApplyActiveCode();
    }

    private async void OnCopyClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var package = new DataPackage();
            package.SetText(CodeViewer.GetText());
            Clipboard.SetContent(package);
            int version = ++_copyVersion;
            CopyIcon.Glyph = "\uE73E";
            CopyLabel.Text = "Copied";
            await Task.Delay(1400);
            if (IsLoaded && _copyVersion == version)
            {
                CopyIcon.Glyph = "\uE8C8";
                CopyLabel.Text = "Copy";
            }
        }
        catch
        {
            // Ignore transient clipboard lock errors.
        }
    }

    private void EnsureTemplatesLoaded()
    {
        _cachedXamlTemplate ??= ResolveTemplate(Xaml, XamlSource);
        _cachedCSharpTemplate ??= ResolveTemplate(CSharp, CSharpSource);
    }

    private static string ResolveTemplate(string? inlineText, string? sourcePath)
    {
        if (!string.IsNullOrEmpty(inlineText)) return inlineText.Trim();
        if (string.IsNullOrWhiteSpace(sourcePath)) return string.Empty;
        string normalized = sourcePath.Replace('\\', '/').TrimStart('/');
        string resourceName = normalized.StartsWith("Snippets/", StringComparison.Ordinal)
            ? normalized
            : $"Snippets/{normalized}";
        using var stream = typeof(ControlExample).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Missing embedded snippet '{resourceName}'.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Trim();
    }

    private void UpdateSourceChrome()
    {
        bool hasXaml = !string.IsNullOrWhiteSpace(_cachedXamlTemplate);
        bool hasCSharp = !string.IsNullOrWhiteSpace(_cachedCSharpTemplate);
        SourceExpander.Visibility = hasXaml || hasCSharp ? Visibility.Visible : Visibility.Collapsed;
        XamlTab.Visibility = hasXaml ? Visibility.Visible : Visibility.Collapsed;
        CSharpTab.Visibility = hasCSharp ? Visibility.Visible : Visibility.Collapsed;
        if (CodeTabs.SelectedItem is null ||
            (ReferenceEquals(CodeTabs.SelectedItem, XamlTab) && !hasXaml) ||
            (ReferenceEquals(CodeTabs.SelectedItem, CSharpTab) && !hasCSharp))
        {
            CodeTabs.SelectedItem = hasXaml ? XamlTab : hasCSharp ? CSharpTab : null;
        }
    }

    private void ApplyActiveCode()
    {
        EnsureTemplatesLoaded();
        bool isCSharp = ReferenceEquals(CodeTabs.SelectedItem, CSharpTab);
        string template = isCSharp ? (_cachedCSharpTemplate ?? string.Empty) : (_cachedXamlTemplate ?? string.Empty);
        string rendered = ApplySubstitutions(template);
        CodeViewer.Language = isCSharp ? SyntaxLanguage.CSharp : SyntaxLanguage.Xml;
        CodeViewer.LoadText(rendered);
        int lines = Math.Max(1, CodeViewer.LineCount);
        CodeViewer.Height = Math.Clamp(lines * 20 + 28, 120, 340);
        _codeDirty = false;
    }

    private string ApplySubstitutions(string? template)
    {
        if (string.IsNullOrEmpty(template)) return string.Empty;
        string normalized = template.Replace("\r\n", "\n");
        var lines = normalized.Split('\n');
        var output = new List<string>(lines.Length);
        foreach (string rawLine in lines)
        {
            string line = rawLine;
            bool hadPlaceholder = false;
            bool hadAnyNonEmpty = false;
            foreach (var sub in _substitutions)
            {
                if (string.IsNullOrEmpty(sub.Key)) continue;
                string token = $"$({sub.Key})";
                string lowerToken = $"$({sub.Key}:lower)";
                if (line.Contains(token, StringComparison.Ordinal))
                {
                    hadPlaceholder = true;
                    string value = sub.ValueAsString(lowerCase: false);
                    if (value.Length > 0) hadAnyNonEmpty = true;
                    line = line.Replace(token, value, StringComparison.Ordinal);
                }
                if (line.Contains(lowerToken, StringComparison.Ordinal))
                {
                    hadPlaceholder = true;
                    string value = sub.ValueAsString(lowerCase: true);
                    if (value.Length > 0) hadAnyNonEmpty = true;
                    line = line.Replace(lowerToken, value, StringComparison.Ordinal);
                }
            }

            // Omit lines that existed solely to hold disabled optional attributes/statements.
            if (hadPlaceholder && !hadAnyNonEmpty && string.IsNullOrWhiteSpace(line)) continue;
            output.Add(line);
        }

        return string.Join(Environment.NewLine, output);
    }

    private static void OnHeaderChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (ControlExample)d;
        string text = e.NewValue as string ?? string.Empty;
        control.HeaderBlock.Text = text;
        control.HeaderBlock.Visibility = string.IsNullOrWhiteSpace(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private static void OnExampleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((ControlExample)d).ExamplePresenter.Content = e.NewValue;
    }

    private static void OnSideChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (ControlExample)d;
        control.OptionsPresenter.Content = control.Options;
        control.OptionsPresenter.Visibility = control.Options is not null ? Visibility.Visible : Visibility.Collapsed;
        control.OutputPresenter.Content = control.Output;
        control.OutputSection.Visibility = control.Output is not null ? Visibility.Visible : Visibility.Collapsed;
        control.SidePanel.Visibility = control.Options is not null || control.Output is not null
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private static void OnTemplateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (ControlExample)d;
        control._cachedXamlTemplate = null;
        control._cachedCSharpTemplate = null;
        control._codeDirty = true;
        if (control.IsLoaded)
        {
            control.EnsureTemplatesLoaded();
            control.UpdateSourceChrome();
            if (control.SourceExpander.IsExpanded) control.ApplyActiveCode();
        }
    }
}
