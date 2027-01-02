# Release

This file describes the CI and the NuGet release. See [verification](verification.md) for the local tests and [platforms](../plans/playground-platforms.md) for the scope of the package.

## Flow

```mermaid
flowchart LR
    Push[Push or pull request] --> CI[ci.yml]
    Tag[Tag v*] --> CI2[ci.yml as a gate]
    CI2 --> Pack --> NuGet --> GitHubRelease
```

| Workflow | Work |
|---|---|
| `.github/workflows/ci.yml` | Run the portable tests. Build the solution for x64, x86 and ARM64. Pack the library and publish a Native AOT app that uses the package. |
| `.github/workflows/release.yml` | Run CI. Read the version from the tag. Pack, publish to NuGet and create the GitHub release. |

## Contracts

- The tag sets the version. `v1.0.0` gives package version `1.0.0`. A local pack gives `1.0.0-dev`.
- `CHANGELOG.md` must have a `## <version>` section for the tag. `scripts/get-release-notes.ps1` stops the release if the section is absent.
- A version with a hyphen becomes a GitHub prerelease.
- NuGet uses Trusted Publishing. The policy on nuget.org must name the repository, the workflow file `release.yml` and the environment `nuget`. The policy permits only the package `Xakpc.WinUI.CodeEditor`. The variable `NUGET_USER` of the GitHub environment `nuget` contains the nuget.org profile name `xakpc`. Do not store an API key.
- `global.json` selects a stable .NET 11 SDK. The tests also need the .NET 10 runtime.
- `README.md` is the GitHub page. `src/Xakpc.WinUI.CodeEditor/PACKAGE.md` is the NuGet page. NuGet does not show HTML, thus keep `PACKAGE.md` in plain Markdown with absolute links.
- `src/Xakpc.WinUI.CodeEditor/Assets/icon.png` is the 128x128 NuGet package icon. WinUI adds images as `Content`. The library project removes the icon from `Content` and packs it at the package root. See [store-assets](store-assets.md).
- The code uses the MIT license. The Hack font license is in the package.
- Release builds embed the PDB. Do not make a separate symbol package.

## Limits of CI

Shared runners do not give stable timings. CI reports the `PerformanceBenchmarks` limits but does not fail on them. CI does not start the Playground. Run these checks on a desktop before you make a tag.

```powershell
dotnet test tests -c Release
pwsh -File scripts/test-playground.ps1
pwsh -File scripts/test-playground.ps1 -Package
```
