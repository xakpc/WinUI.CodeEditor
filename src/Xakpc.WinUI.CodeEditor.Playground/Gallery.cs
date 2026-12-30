using Microsoft.UI.Xaml.Controls;
using Windows.UI;
using Xakpc.WinUI.CodeEditor.Playground.Demos;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Xakpc.WinUI.CodeEditor.Playground;

// Only metadata is shared. Each window owns its navigation history and live editors.
public sealed partial class GalleryItem
{
    public string Title { get; }
    public string Description { get; }
    public string Icon { get; }
    public Color Tint { get; }
    internal SyntaxLanguage? Language { get; }
    internal Func<Page>? CreatePage { get; }
    internal bool IsScrollableGallery { get; }
    private readonly string _terms;

    internal GalleryItem(
        string title,
        string description,
        string icon,
        uint rgb,
        string terms,
        Func<Page>? create = null,
        bool isScrollableGallery = false)
    {
        Title = title;
        Description = description;
        Icon = icon;
        Tint = Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        _terms = terms;
        CreatePage = create;
        IsScrollableGallery = isScrollableGallery;
    }

    internal GalleryItem(SyntaxLanguage language, string title, string filename, string icon, uint rgb)
        : this(title, filename, icon, rgb, language.ToString())
    {
        Language = language;
    }

    internal bool Matches(string query) =>
        Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        Description.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        _terms.Contains(query, StringComparison.OrdinalIgnoreCase);
}

internal static class Gallery
{
    internal const string RepositoryUrl = "https://github.com/xakpc/WinUI.CodeEditor";

    /// <summary>Returns the files in the Demos folder that belong to a page.</summary>
    internal static List<string> SourceFiles(Page page)
    {
        string name = page.GetType().Name;
        List<string> files = [$"{name}.xaml", $"{name}.xaml.cs"];
        if (page is WorkbenchPage or StressBenchPage or MultiInstancePage or SyntaxPage) files.Add("Samples.cs");
        if (page is WorkbenchPage) files.AddRange(new[] { "FindBar.xaml", "FindBar.xaml.cs" });
        return files;
    }

    internal static Uri GitHubUri(string file) =>
        new($"{RepositoryUrl}/blob/master/src/Xakpc.WinUI.CodeEditor.Playground/Demos/{file}");

    internal static readonly GalleryItem Home = new("Home", "", "\uE80F", 0, "gallery");
    internal static readonly GalleryItem Settings = new("Settings", "", "\uE713", 0, "appearance app theme light dark system");

    // Fundamentals
    internal static readonly GalleryItem Workbench = new("Workbench",
        "Edit any built-in language sample, toggle wrap or line cursor, and find text.", "\uE943", 0x0067C0,
        "syntax highlighting font theme undo redo word wrap find search highlight findall", () => new WorkbenchPage());
    internal static readonly GalleryItem WordWrap = new("Word wrap & selection",
        "Configure WordWrap, TabSize, read-only layout, and Caret vs LineCursor selection mode.", "\uE8AB", 0x0369A1,
        "word wrap tabsize readonly fontsize linecursor selection mode layout", () => new WordWrapPage(), isScrollableGallery: true);
    internal static readonly GalleryItem Syntax = new("Syntax & palettes",
        "Switch built-in languages and themes or build a custom highlighter with TokenStyle and ISyntaxStylePalette.", "\uE790", 0x6D28D9,
        "syntax highlighter tokenstyle bold italic underline palette custom language theme", () => new SyntaxPage(), isScrollableGallery: true);

    // Feature examples (WinUI-Gallery style ControlExample pages)
    internal static readonly GalleryItem Decorations = new("Decorations",
        "Line tints, gutter-only tints, accent bars, and inline Highlight, Squiggle, Underline, and Foreground ranges.", "\uE7E6", 0xD97706,
        "linedecoration rangedecoration squiggle underline highlight foreground tint accent", () => new DecorationsPage(), isScrollableGallery: true);
    internal static readonly GalleryItem GutterLanes = new("Gutter lanes",
        "Compose dual/relative line numbers, clickable glyph markers, and pooled or hover-only XAML widgets.", "\uE8FD", 0x0D9488,
        "gutter lane linenumber provider marker breakpoint widget button hover overlay", () => new GutterLanesPage(), isScrollableGallery: true);
    internal static readonly GalleryItem ViewZones = new("View zones",
        "Embed BeforeLine/AfterLine XAML blocks and KeepAlive interactive composers inside the document flow.", "\uE8A1", 0x4F46E5,
        "viewzone interstitial inline xaml composer keepalive scrolltoviewzone aligntocode", () => new ViewZonesPage(), isScrollableGallery: true);
    internal static readonly GalleryItem Navigation = new("Keys & navigation",
        "Stop the line cursor on cards, replace editor keys, keep the scroll position across a reload, and find and replace text.", "\uE765", 0x15803D,
        "keyboard shortcut previeweditorkeydown passthrough linecursor cursor stop order activeviewzone scroll offset verticaloffset reveal reload find replace search findall select", () => new NavigationPage(), isScrollableGallery: true);
    internal static readonly GalleryItem Interactions = new("Hover, pointer & paste",
        "Show hover cards, override Ctrl+Click links and cursor shapes, intercept paste, group edit transactions, and extend the context menu.", "\uE8B0", 0xBE185D,
        "hover card delay pointer ctrl click cursor beforepaste transaction undo documentchanged context menu right click flyout breakpoint", () => new InteractionsPage(), isScrollableGallery: true);

    // Real-world Recipes
    internal static readonly GalleryItem Extensions = new("Extensions & IDE",
        "Combined IDE recipe: breakpoints, squiggles, hover docs, Peek Definition, and inline AI View Zones.", "\uEA86", 0x2563EB,
        "ide recipe breakpoints squiggle hover peek definition ai viewzone gutter decoration", () => new ExtensionsShowcasePage());
    internal static readonly GalleryItem HttpRunner = new("HTTP runner",
        "Karve recipe: pooled Run buttons, secret hover card, Ctrl+Click URLs, and cURL paste conversion.", "\uE768", 0x0B7A75,
        "karve recipe http run button gutter hover curl transaction", () => new HttpRunnerPage());
    internal static readonly GalleryItem CodeReview = new("Code review diff",
        "Verdict recipe: dual line numbers, word wrap, markers, and inline review thread View Zones.", "\uE8BD", 0x8E3B9A,
        "verdict recipe diff review viewzone word wrap gutter marker composer", () => new CodeReviewPage());
    internal static readonly GalleryItem Plugin = new("Custom plugin",
        "Standalone custom HTTP tokenizer plugin demo.", "\uE774", 0x7645BB,
        "ISyntaxHighlighter headers custom plugin recipe", () => new CustomPluginPage());

    // Testing
    internal static readonly GalleryItem Multiple = new("Multiple editors",
        "Compare split views and switch between tabs.", "\uE8A9", 0x007C80,
        "TabView instances history", () => new MultiInstancePage());
    internal static readonly GalleryItem Stress = new("Stress bench",
        "Measure edits and scrolling in large files.", "\uEC4A", 0xC24E13,
        "performance benchmark latency 50k 100k", () => new StressBenchPage());
    internal static readonly GalleryItem Edges = new("Edge cases",
        "Try Unicode, indentation and different line endings.", "\uE8D2", 0xB1296B,
        "emoji grapheme CRLF LF tabs spaces", () => new EdgeCasesPage());

    internal static readonly GalleryItem[] Fundamentals = [Workbench, WordWrap, Syntax];
    internal static readonly GalleryItem[] Features = [Decorations, GutterLanes, ViewZones, Navigation, Interactions];
    internal static readonly GalleryItem[] Recipes = [Extensions, HttpRunner, CodeReview, Plugin];
    internal static readonly GalleryItem[] Testing = [Multiple, Stress, Edges];
    internal static readonly GalleryItem[] FeaturedStrip = [Workbench, WordWrap, Syntax, Decorations, GutterLanes, ViewZones, Navigation, Interactions];
    internal static readonly GalleryItem[] RecipesAndTesting = [Extensions, HttpRunner, CodeReview, Plugin, Multiple, Stress, Edges];

    internal static readonly GalleryItem[] Languages =
    [
        new(SyntaxLanguage.CSharp, "C#", "Catalog.cs", "C#", 0x7137B9),
        new(SyntaxLanguage.JavaScript, "JavaScript", "stars.js", "JS", 0xA15B00),
        new(SyntaxLanguage.Python, "Python", "visible.py", "Py", 0x2165A9),
        new(SyntaxLanguage.Cpp, "C++", "stars.cpp", "C++", 0x0054A9),
        new(SyntaxLanguage.Java, "Java", "Star.java", "J", 0xBA421B),
        new(SyntaxLanguage.Go, "Go", "main.go", "Go", 0x017D90),
        new(SyntaxLanguage.Rust, "Rust", "main.rs", "Rs", 0xA2431D),
        new(SyntaxLanguage.Json, "JSON", "star.json", "{ }", 0x16774A),
        new(SyntaxLanguage.Xml, "XML", "catalog.xml", "</>", 0xBE4E00),
        new(SyntaxLanguage.Yaml, "YAML", "plan.yaml", "Y", 0xAC2E60),
        new(SyntaxLanguage.Sql, "SQL", "bright.sql", "SQL", 0x126FA3),
        new(SyntaxLanguage.PowerShell, "PowerShell", "Import.ps1", ">_", 0x295CB8),
        new(SyntaxLanguage.Shell, "Shell", "print.sh", "$", 0x09715D),
        new(SyntaxLanguage.Markdown, "Markdown", "README.md", "MD", 0x265D91),
        new(SyntaxLanguage.Blood, "Blood", "catalog.blood", "B", 0xB00828),
        new(SyntaxLanguage.Plain, "Plain text", "notes.txt", "Aa", 0x536079)
    ];

    private static readonly GalleryItem[] All = [Home, .. Fundamentals, .. Features, .. Recipes, .. Testing, .. Languages, Settings];

    internal static IEnumerable<GalleryItem> Search(string query) => All.Where(item => item.Matches(query))
        .OrderByDescending(item => item.Title.Equals(query, StringComparison.OrdinalIgnoreCase))
        .ThenByDescending(item => item.Title.StartsWith(query, StringComparison.OrdinalIgnoreCase));
}
