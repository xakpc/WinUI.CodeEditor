# Store Assets

This file specifies the generated MSIX icons, the NuGet package icon, and the Microsoft Store listing assets for `Code Editor Playground`. See [playground](playground.md), [release](release.md), and [platforms](../plans/playground-platforms.md).

## Asset Flow

```mermaid
flowchart LR
    Source[StoreAssets/CodeEditorIconSource.png] --> WinScript[scripts/generate-windows-assets.ps1]
    WinScript --> Msix[Playground Assets PNG and ICO]
    WinScript --> Tile[StoreAssets/AppTileIcon.png]
    WinScript --> NuGetIcon[src/Xakpc.WinUI.CodeEditor/Assets/icon.png]
    Raw[StoreAssets/screenshots/*.png] --> ArtScript[scripts/generate-store-artwork.ps1]
    Source --> ArtScript
    ArtScript --> Wrapped[StoreAssets/screenshots/wrapped/*.png]
    ArtScript --> Hero[StoreAssets/superhero-16x9.png]
    ArtScript --> Poster[StoreAssets/poster-9x16.png]
```

## Generation Commands

Run these commands from the repository root with ImageMagick 7 (`magick`) on `PATH`:

```powershell
pwsh -File scripts/generate-windows-assets.ps1
pwsh -File scripts/generate-store-artwork.ps1
```

## Contracts and Invariants

- `StoreAssets/CodeEditorIconSource.png` is the 1024x1024 transparent master icon. Keep it outside `src/Xakpc.WinUI.CodeEditor.Playground/Assets/` so MSIX builds do not package the source file.
- `scripts/generate-windows-assets.ps1` produces:
  - Scales `100`, `125`, `150`, `200`, and `400` for `LockScreenLogo`, `Square44x44Logo`, `Square71x71Logo`, `Square150x150Logo`, `Square310x310Logo`, `Wide310x150Logo`, and `SplashScreen`.
  - `Square44x44Logo` target sizes `16` through `256` with default, `_altform-unplated`, and `_altform-lightunplated` forms.
  - `StoreLogo.png` (50x50) and scales `125`, `150`, `200`, and `400`.
  - Multi-size `AppIcon.ico` (`16` to `256`) for the window and taskbar.
  - `StoreAssets/AppTileIcon.png` (300x300) for Partner Center and `src/Xakpc.WinUI.CodeEditor/Assets/icon.png` (128x128) for NuGet `<PackageIcon>`.
- `Xakpc.WinUI.CodeEditor.Playground.csproj` includes generated PNG families by wildcard.
- `scripts/generate-windows-assets.ps1` writes 8-bit PNGs (`-depth 8`) with max compression so Q16 ImageMagick does not inflate splash and tile assets.
- `Xakpc.WinUI.CodeEditor.Playground.csproj` runs `PruneAotMsixPackagingOutputs` and `PruneAotMsixPackagePayload` when `PublishAot=true` to strip unused CoreCLR (`microsoft.netcore.app.runtime`), `Microsoft.Windows.SDK.NET`, and managed projection DLLs from the MSIX payload while keeping native Win2D/WinAppSDK DLLs, PRI files, fonts, and app assets.
- `Package.appxmanifest` declares only `runFullTrust` and maps `Square71x71Logo`, `Square150x150Logo`, `Square310x310Logo`, `Wide310x150Logo`, `Square44x44Logo`, `SplashScreen`, and `StoreLogo`. Associate the app with the Store in Visual Studio before submission so Partner Center identity replaces the placeholder `Identity`.
- `StoreAssets/superhero-16x9.png` (1920x1080) contains no product title text, as required by Microsoft Store guidelines.
- `StoreAssets/STORE-LISTING.md` holds the Partner Center listing copy, screenshot captions, privacy policy text, and certification notes.
- `README.md` shows the official Microsoft Store badge in the header. The badge links to `https://apps.microsoft.com/detail/9NPD3JP6PJDM`. Load the image from `get.microsoft.com` and do not change it. Use the light badge on the dark GitHub theme and the dark badge on the light theme. The Playground section has a text link to the same page.

## Rationale

One master icon drives MSIX tiles, taskbar target sizes, Partner Center artwork, and the NuGet package icon. Wildcard asset includes prevent missing scale variants on Windows 10 and Windows 11.
