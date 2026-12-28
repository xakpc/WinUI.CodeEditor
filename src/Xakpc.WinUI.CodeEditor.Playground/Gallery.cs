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
    private readonly string _terms;

    internal GalleryItem(string title, string description, string icon, uint rgb, string terms, Func<Page>? create = null)
    {
        Title = title;
        Description = description;
        Icon = icon;
        Tint = Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        _terms = terms;
        CreatePage = create;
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
    internal static readonly GalleryItem Home = new("Home", "", "\uE80F", 0, "gallery");
    internal static readonly GalleryItem Settings = new("Settings", "", "\uE713", 0, "appearance app theme light dark system");
    internal static readonly GalleryItem Workbench = new("Workbench",
        "Edit a language sample and change how the editor looks.", "\uE943", 0x0067C0,
        "syntax highlighting font theme undo redo", () => new WorkbenchPage());
    internal static readonly GalleryItem Plugin = new("Custom plugin",
        "Highlight HTTP requests with a custom tokenizer.", "\uE774", 0x7645BB,
        "ISyntaxHighlighter headers", () => new CustomPluginPage());
    internal static readonly GalleryItem Multiple = new("Multiple editors",
        "Compare split views and switch between tabs.", "\uE8A9", 0x007C80,
        "TabView instances history", () => new MultiInstancePage());
    internal static readonly GalleryItem Stress = new("Stress bench",
        "Measure edits and scrolling in large files.", "\uEC4A", 0xC24E13,
        "performance benchmark latency 50k 100k", () => new StressBenchPage());
    internal static readonly GalleryItem Edges = new("Edge cases",
        "Try Unicode, indentation and different line endings.", "\uE8D2", 0xB1296B,
        "emoji grapheme CRLF LF tabs spaces", () => new EdgeCasesPage());

    internal static readonly GalleryItem[] Demos = [Workbench, Plugin, Multiple, Stress, Edges];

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
        new(SyntaxLanguage.Plain, "Plain text", "notes.txt", "Aa", 0x536079)
    ];

    private static readonly GalleryItem[] All = [Home, .. Demos, .. Languages, Settings];

    internal static IEnumerable<GalleryItem> Search(string query) => All.Where(item => item.Matches(query))
        .OrderByDescending(item => item.Title.Equals(query, StringComparison.OrdinalIgnoreCase))
        .ThenByDescending(item => item.Title.StartsWith(query, StringComparison.OrdinalIgnoreCase));
}
