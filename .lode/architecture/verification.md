# Verification

See [control](editor-control.md), [Release targets](../plans/roadmap.md), and [Playground](../plans/stage-3-playground-and-verification.md).

```powershell
dotnet test tests -c Release
dotnet run -c Release --project benchmarks/Xakpc.WinUI.CodeEditor.Benchmarks -- --filter '*' --job short --artifacts .lode/tmp/bench
dotnet build Xakpc.WinUI.CodeEditor.slnx -p:Platform=x64
dotnet publish src/Xakpc.WinUI.CodeEditor.Playground -c Release -p:Platform=x64 -p:GenerateAppxPackageOnBuild=true -p:AppxPackageSigningEnabled=false
pwsh -NoProfile -File scripts/test-playground.ps1
pwsh -NoProfile -File scripts/test-playground.ps1 -Package
dotnet pack src/Xakpc.WinUI.CodeEditor -c Release -o .lode/tmp/packages
```

```mermaid
flowchart TD
    PortableTests --> Desktop
    Desktop --> NativeAOT
    NativeAOT --> Report
    Report --> DeviceChecks
    Package --> Consumer
```

## Windows platform selection

The native [Playground](playground.md) uses one `project.assets.json` file for all Windows platforms. Its `RuntimeIdentifiers` list includes `win-x86`, `win-x64` and `win-arm64`. The single `RuntimeIdentifier` selects the build output. Keep both properties. If a restore includes only the active platform, a subsequent build for a different platform can fail with `NETSDK1047`.

Use this check to change platforms without a second restore.

```powershell
dotnet restore src/Xakpc.WinUI.CodeEditor.Playground -p:Platform=ARM64
dotnet build src/Xakpc.WinUI.CodeEditor.Playground -c Debug -p:Platform=x64 --no-restore
```

## Test Boundaries

- The xUnit project in `tests/Editor.Tests.csproj` and the BenchmarkDotNet project in `benchmarks/Xakpc.WinUI.CodeEditor.Benchmarks/` compile the same pure-C# core and syntax files as the library. Both are included in `Xakpc.WinUI.CodeEditor.slnx` and need no XAML runtime.
- The [Playground gallery](playground.md) opens on Home. The desktop test checks the default Markdown sample and the `.md` search result. It opens `.blood` and checks the sample text and language before it selects Python. It also checks Back, Workbench history and the source files for each demo.
- Use Workbench for language and theme changes. Use Stress bench for large files. The custom plugin reads HTTP requests. Multiple editors tests separate histories and tab life. Edge cases shows UTF-16 columns and escaped separators.
- Use PowerShell 7.4 or later on Windows for the desktop test. The script publishes an unpackaged Release x64 app with `EditorPerf=true`. The app starts the test only with `--editor-perf`. It writes a private report in a new directory under `.lode/tmp/`. The process must exit with code zero and the report must end with `PASS`.
- The script disables MSIX output. Visual Studio can write `UapAppxPackageBuildMode=StoreOnly` to the `.csproj.user` file, and that mode makes a package during each Release publish.
- `CheckHoverAndGutter` calls `ScheduleHover` directly to test the hover range. It checks the focus property of gutter widgets, but it does not send pointer input. Click a `Run` button in the HTTP runner and type to check focus.
- `CheckSearch` tests the [search](search.md) contracts and undo after replace all. `CheckFindBar` calls the methods of the bar, but it does not send keys. Press Ctrl+F, F3, Shift+F3, Enter and Escape in Workbench to check the shortcuts.
- `MeasureFind` measures the find commands of the Workbench bar on a small sample and on 50,000 lines. It reports the call time and the time to the end of the next draw. It has no limit. Compare the result with the [search](search.md) contracts before you change `Select` or the decoration layers.
- `CheckAutomation` uses the peer in the app process. It does not test the speech of a reader. Use Narrator for that check.
- Single open times vary between approximately 10 and 16 ms on one computer. To compare two builds, alternate at least four runs of each build.
- The test measures five opens after one warm-up. It checks the median time from load to the end of the draw callback. It checks the 99th percentile for cached scroll and edits. Keep the viewport and DPI constant between tests.
- Draw time includes CPU submission. It does not include compositor presentation. Check 120 Hz input, ClearType at 100%, 150%, and 200% DPI, and system contrast on a display. Check retained memory with a profiler. A managed memory sample cannot prove that all native resources are free.
- Keep session reports and package test output in `.lode/tmp/`. Do not publish packages during these checks.

## Performance Measurements

- The xUnit test in `tests/PerformanceBenchmarks.cs` reports the best time for each lexer test. It checks the final document length, caret and history counts. The 99th percentile for each of the insert and history samples must be at most 2 ms. The burst must allocate less memory than one full UTF-16 text export. Use BenchmarkDotNet for throughput and allocation measurements. Use the short job for initial checks.
- The BenchmarkDotNet burst includes the document load and a full syntax state scan. The xUnit burst starts after setup. Both alternate undo and redo of the last change. `DocumentBenchmarks` measures 200 separate undo and redo entries, LF and CRLF loads, wrap counts, offset queries after edits, paste with a zone and a small transaction. `DenseJsonBenchmarks` uses 50,000 and 500,000 numbers.
- The desktop test loads the same 50,000-line string for the release limit. `MainPage.EditorScenarios.cs` also alternates two documents of equal size in LF and CRLF formats. It compares the allocations for a transaction and a change with `FlushTextSync()`. Each small edit must stay below the cost of a second full text export.
- The cached scroll test moves one line at a time for 120 steps. The edit test inserts 256 characters without a draw between edits. The timer stops before `DocumentChanged`, `TextChanged`, the next draw and the delayed `Text` update. The desktop test also measures two distant jumps and the time from a wrapped edit through the next draw.
- The long JSON sample has one key and one long string. The wrapped tests use a line of short numbers. Check for one token pass per visible logical line with a layout miss, bounded row counts during edits and no text layout misses when only highlights change. See the [performance plan](../plans/editor-performance.md).
- `EditorMetrics.Misses` includes adjacent rows prepared by the dispatcher. Use `DrawMisses` to count only the misses during a draw. A scroll jump can cause more adjacent rows to be prepared after the next draw. Use the first sample after `Draw.Reset()` to measure the requested frame.

## NuGet Assets

The package stores the control assembly, resource index, XAML, fonts, and license under one target framework. The index contains compiled XAML. The buildTransitive target copies the index and font files to the host output. A file in the package can be absent from the publish directory. Use `-Package` to build a local test package, replace the project reference for one publish, check asset paths and run the same desktop test.
