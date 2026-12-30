# Code Editor Playground — Microsoft Store Submission

Copy-ready listing content and a field-by-field submission guide for **Partner Center**
(partner.microsoft.com → Apps and games → Code Editor Playground). Every field below is
filled with final copy; paste it directly. Items that still need a real value before you
submit are flagged **⚠ ACTION**.

---

## 0. Submission checklist (do these in order)

- [ ] Reserve the product name **Code Editor Playground** (Product setup → Product name).
- [ ] **⚠ ACTION** Associate the package with this Store identity in Visual Studio
      (Project → Publish → *Associate App with the Store*). This rewrites
      `src/Xakpc.WinUI.CodeEditor.Playground/Package.appxmanifest` `Identity/Name` +
      `Publisher`. The placeholder identity `XAKPCDevLabs.CodeEditorPlayground` /
      `CN=xakpc` is **not** the Store identity.
- [ ] Build the Release Native AOT MSIX for `x64`, `x86`, and `ARM64` and upload all three.
- [ ] Set pricing to **Free**, all markets, Desktop (Windows 10/11 PC) only.
- [ ] Complete the age-rating questionnaire (expected rating: **Everyone / PEGI 3**).
- [ ] **⚠ ACTION** Publish the privacy policy (§6) at a public URL and paste it in Partner
      Center (optional for offline apps, recommended for completeness).
- [ ] Fill the Store listing: short description, description, features, search terms (§7).
- [ ] Upload the seven wrapped screenshots from `StoreAssets/screenshots/wrapped/` (§8).
- [ ] Upload the trailer, its thumbnail and its title (§8).
- [ ] Upload the Store logos and promotional art: `StoreAssets/AppTileIcon.png` (300×300),
      `StoreAssets/poster-9x16.png` (1440×2160), and `StoreAssets/superhero-16x9.png` (1920×1080).
- [ ] Submit for certification.

---

## 1. Product identity

| Field | Value |
|-------|-------|
| Product name (reserved) | **Code Editor Playground** |
| Publisher display name | **XAKPC Dev Labs** |
| Package Identity Name | *assigned by the Store on association* (placeholder: `XAKPCDevLabs.CodeEditorPlayground`) |
| Version | `1.0.0.0` |
| Default language | English (United States) — `en-us` |

---

## 2. Pricing and availability

| Field | Value |
|-------|-------|
| Base price | **Free** |
| In-app purchases | None |
| Ads | None |
| Markets | All markets |
| Visibility | Public — available to everyone, discoverable in Store and search |
| Schedule | Release as soon as it passes certification |
| Device families | **Desktop** (Windows 10/11 PC) only |

Code Editor Playground is a **free, open-source** interactive developer gallery for the
`Xakpc.WinUI.CodeEditor` NuGet package. No account, no sign-in, no ads, and no telemetry.

---

## 3. Properties

| Field | Value |
|-------|-------|
| Category | **Developer tools** |
| Subcategory | *(none — Developer tools has no subcategories)* |
| Secondary category | — |
| Website | `https://github.com/xakpc/WinUI.CodeEditor` |
| Support contact email | `support@xakpc.dev` |
| Support contact URL | `https://github.com/xakpc/WinUI.CodeEditor/issues` |
| Privacy policy URL | `https://github.com/xakpc/WinUI.CodeEditor` *(or dedicated `/privacy` page)* **⚠ ACTION** |

### Product declarations

- [x] This app depends on **non-Microsoft drivers or NT services**: **No**
- [x] This app has been tested to meet **accessibility** guidelines: **Yes** (Fluent
      controls, full keyboard navigation, High Contrast theme support, and UI Automation
      names and headings across the gallery and editor control).
- [ ] This app allows users to make purchases but does not use the Store commerce: **No**
- [x] Display this app in **Windows 10 S** results: **No** (requires `runFullTrust`).
- [x] Can be **automatically installed/updated** on a domain-joined PC: **Yes**

### System requirements

| | Minimum | Recommended |
|--|---------|-------------|
| OS | Windows 10 version 1809 (build 17763) | Windows 11 |
| Architecture | x64 / x86 / ARM64 | x64 or ARM64 |
| Memory | 4 GB | 8 GB |
| DirectX | Direct2D / DirectWrite (Win2D) | Direct3D 11+ |

---

## 4. Age ratings

Run the Partner Center questionnaire. Code Editor Playground is an offline developer
control showcase with **no** user-generated public content, ads, purchases, gambling, or
mature themes. Expected outcome:

- ESRB **Everyone**, PEGI **3**, USK **0**, generic **3+**.

Questionnaire answers: no violence, no sexual content, no profanity, no controlled
substances; the app does **not** collect or share personal data, does **not** allow users
to interact online, and only opens external GitHub / NuGet documentation links in the
user's default browser when explicitly clicked.

---

## 5. Packages

Upload Release Native AOT MSIX packages for every architecture you ship:

| Architecture | RID | Notes |
|--------------|-----|-------|
| x64 | `win-x64` | Primary |
| x86 | `win-x86` | 32-bit PCs |
| ARM64 | `win-arm64` | Surface Pro X, Snapdragon laptops |

Build command per platform:

```powershell
dotnet publish src/Xakpc.WinUI.CodeEditor.Playground -c Release -p:Platform=x64 -p:GenerateAppxPackageOnBuild=true
dotnet publish src/Xakpc.WinUI.CodeEditor.Playground -c Release -p:Platform=x86 -p:GenerateAppxPackageOnBuild=true
dotnet publish src/Xakpc.WinUI.CodeEditor.Playground -c Release -p:Platform=ARM64 -p:GenerateAppxPackageOnBuild=true
```

Build settings configured in the project: single-project MSIX, `PublishAot=true` and
`Optimize=true` in Release, targeting `net11.0-windows10.0.26100.0` with
`TargetPlatformMinVersion` `10.0.17763.0` and `MaxVersionTested` `10.0.26226.0`.

Declared capability: **`runFullTrust`** (required by WinUI 3 / Windows App SDK desktop
applications). No other capabilities are declared.

---

## 6. Privacy policy content (paste into your hosted page or repo)

**Code Editor Playground Privacy Policy**

Code Editor Playground is an offline, open-source WinUI 3 developer gallery demonstrating
the `Xakpc.WinUI.CodeEditor` library.

**No data collection.** Code Editor Playground does not collect, store, or transmit any
personal information, usage analytics, crash reports, or text you type in the editor. All
code samples, edits, stress benchmarks, and theme preferences run strictly on your device
and are kept only in memory for your active session.

**External links.** Clicking a GitHub or NuGet link in the app header or Settings opens
that public URL in your default web browser. The app makes no background network requests.

**Open source.** The complete source code is publicly available at
https://github.com/xakpc/WinUI.CodeEditor under the MIT license.

Contact: https://github.com/xakpc/WinUI.CodeEditor/issues

---

## 7. Store listing — text (English, en-us)

### Short title
`Code Editor Playground`

### Short description (≤ 270 chars)

Explore Xakpc.WinUI.CodeEditor — a native WinUI 3 code editor rendered directly on Win2D
with zero WebView2 and full Native AOT support. Test 15 languages, diff views, gutter
lanes, XAML view zones, 50,000-line stress tests, and copyable XAML/C# source.

### Description (full)

**See what a native WinUI 3 code editor feels like — without WebView2 or a browser
process.**

Code Editor Playground is the interactive gallery for **Xakpc.WinUI.CodeEditor**, an
open-source, Native AOT-ready code editor control for Windows App SDK and WinUI 3 built
directly on Win2D. Test every capability live on your machine, benchmark 50,000-line
documents, and copy working XAML and C# snippets straight into your own Windows apps.

**Free. Open source (MIT). Offline. Compiled with Native AOT.**

💠 **15 built-in languages + plain text**
Try live syntax highlighting across C#, JavaScript, Java, C++, Go, Rust, Python, XML,
JSON, YAML, SQL, PowerShell, Shell, Markdown, and Blood — or build a custom tokenizer
and theme-aware color palette with `ISyntaxHighlighter` and `ISyntaxStylePalette`.

💠 **Interactive feature labs with live XAML & C# code**
Experiment with word wrap, line and range decorations (highlights, underlines, wavy
diagnostic squiggles), composable gutter lanes, inline XAML view zones, keyboard hooks,
hover cards, Ctrl+Click navigation, paste transforms, and extensible context menus. Toggle
any option and copy the updated snippet immediately.

💠 **Real-world recipes**
- **Code review diff** — dual line-number columns, diff row tints, hover `+` gutter
  buttons, `LineCursor` navigation, and inline XAML review comment cards.
- **HTTP runner** — custom `.http` syntax palette, pooled per-request `Run` buttons in
  the gutter, secret hover cards, Ctrl+Click URLs, and cURL paste conversion.
- **Extensions & IDE** — breakpoints, diagnostic squiggles, symbol hover cards, and an
  inline Peek Definition view zone.
- **Custom plugin** — standalone `ISyntaxHighlighter` with cross-line state.

💠 **Built-in stress bench & edge-case lab**
Load a 50,000-line C# file or a 100,000-character minified JSON line, inspect real-time
open/scroll/edit timings in the performance HUD, run 1,000-edit + 500 undo/redo bursts,
and test Unicode graphemes, emoji ZWJ clusters, tabs, and CRLF/LF preservation.

💠 **Native Fluent Design**
Follows Windows Light, Dark, and High Contrast themes automatically with Mica chrome,
bundled Hack monospace fonts, and crisp DirectWrite ClearType text across x64, x86, and
ARM64.

### Product features (short bullets, ≤ 200 chars each — up to 20)

1. Interactive WinUI 3 gallery for the open-source Xakpc.WinUI.CodeEditor NuGet library
2. Direct Win2D rendering — no WebView2, no Electron, and Native AOT compiled
3. Live Workbench covering 15 built-in languages plus plain text and file detection
4. Copyable XAML and C# source code for every feature example and recipe
5. Line and range decorations: diff tints, accent stripes, highlights, underlines, and squiggles
6. Composable gutter lanes: dual line numbers, clickable GPU markers, and pooled XAML widgets
7. Inline XAML View Zones anchored above or below lines with scroll anchoring and KeepAlive state
8. Complete Code Review Diff, HTTP Runner, Extensions & IDE, and Custom Plugin recipes
9. Built-in Stress Bench: 50,000-line files, 100,000-char lines, and live draw/edit HUD
10. Edge Cases lab for Unicode/ZWJ graphemes, mixed tabs, CRLF/LF endings, and multi-editor tabs
11. Instant search (Ctrl+F) across features, recipes, languages, and file extensions
12. Native Light, Dark, and High Contrast themes with Mica chrome and bundled Hack font

### Search terms (≤ 7, ≤ 30 chars each)

1. `winui 3`
2. `code editor`
3. `win2d`
4. `syntax highlighting`
5. `developer tools`
6. `windows app sdk`
7. `native aot`

### What's new in this version (release notes)

**Version 1.0.0 — first release**
- Interactive WinUI 3 gallery showcasing every capability of `Xakpc.WinUI.CodeEditor`.
- Fundamentals: Workbench (15 languages + plain text), Word wrap & selection, Syntax & palettes.
- Feature examples with live options and copyable XAML/C# snippets: Decorations, Gutter
  lanes, View zones, Keys & navigation, Hover, pointer & paste.
- Full-page recipes: Code review diff, HTTP runner, Extensions & IDE, and Custom plugin.
- Testing tools: Multiple editors (split view and TabView lifecycle), Stress bench
  (50,000 lines and 100,000-char JSON), and Edge cases (Unicode, CRLF/LF, tabs).
- Ctrl+F global search, View source dialog, direct GitHub source links, and Light/Dark/High
  Contrast themes.

### Additional license terms
`MIT License — https://github.com/xakpc/WinUI.CodeEditor/blob/master/LICENSE`

### Copyright and trademark info
`© 2027 XAKPC Dev Labs. Licensed under the MIT License.`

### Developed by
`XAKPC Dev Labs`

---

## 8. Screenshots

Two sets exist:

- **`StoreAssets/screenshots/wrapped/`** — **the images to upload.** Each is **1920 × 1320
  PNG**: the app capture framed on a branded navy gradient with a Consolas headline and
  benefit subline baked in. Lead image first.
- **`StoreAssets/screenshots/`** — the raw, unframed high-DPI captures (sources for the
  wrapped set; usable on their own if you prefer plain screenshots).

Both exceed the Store minimum of 1366 × 768. Paste the captions below into each
screenshot's **Description** field in Partner Center for accessibility and search.

| # | File | Caption (baked into image; paste into Partner Center) |
|---|------|-------------------------------------------------------|
| 1 | `01-code-review.png` | **Build rich diff views and inline reviews.** Dual line numbers, added/deleted line tints, hover gutter actions, and live inline XAML comment cards anchored between lines. |
| 2 | `02-workbench.png` | **Native Win2D code editing for WinUI 3.** Interactive Workbench with 15 built-in languages, bundled Hack font, live performance HUD, CRLF/LF switcher, and zero WebView2. |
| 3 | `03-http-runner.png` | **Extend the gutter and syntax palette.** Custom `.http` syntax palette with bold methods and underlined URLs, pooled per-request Run buttons in the gutter, hover cards, and cURL paste conversion. |
| 4 | `04-ide-extensions.png` | **Breakpoints, squiggles, and Peek Definition.** Combine clickable gutter markers, current-line highlights, wavy diagnostic squiggles, and an inline Peek Definition XAML View Zone. |
| 5 | `05-stress-bench.png` | **50,000 lines. Sub-millisecond frames.** Direct Win2D virtualization and Native AOT keep 50,000-line scrolling, jumping to line 50,000, and mid-file typing instant. |
| 6 | `06-light-theme.png` | **Fluent Light, Dark, and High Contrast.** Follows Windows themes automatically with Mica chrome, crisp DirectWrite ClearType rendering, and full syntax palette adaptation. |
| 7 | `07-gallery.png` | **Interactive samples with copyable source.** Browse Fundamentals, Feature examples, Recipes, Testing labs, and all 15 language samples with instant Ctrl+F search and live XAML/C# snippets. |

### Trailer

Upload one trailer. The Store shows it at the top of the page only when the 16:9 super hero
art is also uploaded.

| Field | Value |
|-------|-------|
| Video | `demo/out/codeeditor-store-trailer.mp4` (1920 × 1080, 60 fps, 48 s; not in Git, build it with `npm run store` in `demo/`) |
| Thumbnail | `StoreAssets/trailer-thumbnail.png` (1920 × 1080) |
| Title | `Code Editor Playground: a native WinUI 3 code editor, hands on` |
| Closed captions | None. The trailer has music and on-screen text, but no speech. |

### Store logos and promotional images

| Asset | Size | File |
|-------|------|------|
| 1:1 app tile icon | 300 × 300 | `StoreAssets/AppTileIcon.png` |
| 9:16 poster art | 1440 × 2160 | `StoreAssets/poster-9x16.png` |
| 16:9 super hero art | 1920 × 1080 | `StoreAssets/superhero-16x9.png` *(deliberately contains no product title, per Store rules)* |
| Master app icon source | 1024 × 1024 | `StoreAssets/CodeEditorIconSource.png` |
| NuGet package icon | 128 × 128 | `src/Xakpc.WinUI.CodeEditor/Assets/icon.png` |

---

## 9. Notes for the certification team (Partner Center → "Notes for certification")

Code Editor Playground is a free, open-source developer sample gallery that demonstrates
the `Xakpc.WinUI.CodeEditor` WinUI 3 / Win2D code editor library. It declares
`runFullTrust` solely because it is a packaged WinUI 3 / Windows App SDK desktop
application.

The app works completely offline, requires no sign-in or account, makes no background
network calls, and collects no telemetry or personal data. External links in the page
header ("GitHub") and Settings ("Source code on GitHub", "Report an issue", "NuGet
package") open the corresponding public web pages in the user's default browser only when
clicked.

To exercise the app:
1. Launch the app — it opens on the **Home** gallery.
2. Click any card (for example **Workbench**, **Code review diff**, **HTTP runner**, or
   **Stress bench**) or use the left navigation pane or `Ctrl+F` search box.
3. Click **View source** on recipe pages or expand **Source code** on feature cards to
   inspect the XAML and C# implementation.
4. Open **Settings** to switch between System, Light, and Dark themes.

---

## 10. Related project docs

- Windows asset generator: `scripts/generate-windows-assets.ps1`
- Store promotional artwork generator: `scripts/generate-store-artwork.ps1`
- Playground architecture: `.lode/architecture/playground.md`
- Release & packaging contracts: `.lode/architecture/release.md`
- Platform distribution plan: `.lode/plans/playground-platforms.md`
