# Changelog

Release tags use [Semantic Versioning](https://semver.org). The release workflow copies the section for the tag into the GitHub release.

## 1.0.0

First public release.

- Virtualized Win2D editor control for WinUI 3 with Native AOT support and no WebView2 dependency.
- Undo and redo, edit transactions, LF and CRLF detection, and Unicode-aware caret movement.
- Built-in highlighting for 15 languages, plus `ISyntaxHighlighter` for custom languages.
- Line and range decorations, composable gutter lanes, word wrap, and XAML view zones.
- Text search with case and whole word options, range selection, and named decoration layers for a host find bar.
- A line cursor for review views that can stop on lines and view zones.
- Screen reader support: text, caret, selection, wrapped rows and view zones through UI Automation.
- Key, hover, pointer, paste, and context menu extension points, plus scroll position and offset helpers.
- Light, dark, and high contrast themes with the bundled Hack font.
