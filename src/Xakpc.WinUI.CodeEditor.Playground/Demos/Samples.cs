using Microsoft.UI.Xaml.Controls;
using Xakpc.WinUI.CodeEditor.Controls;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Xakpc.WinUI.CodeEditor.Playground.Demos;

internal static class Samples
{
    public static string For(SyntaxLanguage language) => language switch
    {
        SyntaxLanguage.CSharp => """
            using System;

            namespace Observatory;

            // Print the brightest stars first.
            public record Star(string Name, double Magnitude);

            public static class Catalog
            {
                public static void Print(IEnumerable<Star> stars)
                {
                    foreach (var star in stars.OrderBy(s => s.Magnitude))
                    {
                        Console.WriteLine($"{star.Name}  {star.Magnitude:F2}");
                    }
                }
            }
            """,
        SyntaxLanguage.JavaScript => "const stars = ['Sirius', 'Vega'];\nfor (const name of stars) {\n  console.log(name.toUpperCase());\n}",
        SyntaxLanguage.Java => "class Star {\n    public static void main(String[] args) {\n        System.out.println(\"Vega\");\n    }\n}",
        SyntaxLanguage.Cpp => "#include <iostream>\n\nint main() {\n    std::cout << \"Sirius\" << std::endl;\n    return 0;\n}",
        SyntaxLanguage.Go => "package main\n\nimport \"fmt\"\n\nfunc main() {\n\tfmt.Println(\"Arcturus\")\n}",
        SyntaxLanguage.Rust => "fn main() {\n    let stars = [\"Vega\", \"Altair\"];\n    for name in stars {\n        println!(\"{name}\");\n    }\n}",
        SyntaxLanguage.Python => "def visible(stars):\n    \"\"\"Return the stars visible\n    to the naked eye.\"\"\"\n    return [s for s in stars if s.magnitude < 6]",
        SyntaxLanguage.Xml => "<!-- Bright stars -->\n<catalog>\n  <star name=\"Vega\" magnitude=\"0.03\" />\n</catalog>",
        SyntaxLanguage.Json => "{\n  \"name\": \"Vega\",\n  \"visible\": true,\n  \"magnitude\": 0.03\n}",
        SyntaxLanguage.Yaml => "# Observing plan\nlocation: Seoul\ntargets:\n  - Vega\n  - Altair",
        SyntaxLanguage.Sql => "-- Bright stars\nSELECT name, magnitude\nFROM catalog\nWHERE magnitude < 6\nORDER BY magnitude;",
        SyntaxLanguage.PowerShell => "param([string] $Catalog)\n\nImport-Csv $Catalog | Where-Object { $_.Magnitude -lt 6 }",
        SyntaxLanguage.Shell => "#!/bin/sh\nfor star in Sirius Vega; do\n  echo \"$star\"\ndone",
        SyntaxLanguage.Markdown => """
            # Observing the Summer Triangle

            Find **Vega** first, then look for *Deneb* and *Altair*.
            See the [star catalog](catalog.md) for a finder chart.

            ## Field notes

            - [x] Align the telescope
            - [ ] Record the sky conditions

            > Give your eyes time to adjust to the dark.

            Save each observation in `stars.json`.

            ```json
            { "name": "Vega", "magnitude": 0.03 }
            ```
            """,
        SyntaxLanguage.Blood => """
            namespace catalog

            struct Star { name: str, mag: f64 }

            fn brighter(a: Star, b: Star) -> str {
                if a.mag <= b.mag {
                    a.name
                } else {
                    b.name
                }
            }

            test "lower magnitude means brighter" {
                let vega = Star { name: "Vega", mag: 0.03 }
                let deneb = Star { name: "Deneb", mag: 1.25 }
                assert brighter(vega, deneb) == "Vega"
            }
            """,
        _ => "Observing notes\n\nSirius     −1.46\nVega        0.03\nAltair      0.76"
    };

    public static void ConnectHud(CodeEditorControl editor, TextBlock label)
    {
        var timer = editor.DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(250);
        string? lastText = null;
        timer.Tick += (_, _) =>
        {
            if (editor.XamlRoot is null) return;
            var m = editor.Metrics;
            string text = $"{editor.LineCount:N0} lines   ·   Open {m.Open:F1} ms   ·   Draw {m.Draw.Last:F2} / p99 {m.Draw.P99:F2} ms   ·   " +
                $"Edit {m.Commit.Last:F2} / p99 {m.Commit.P99:F2} ms   ·   Cache {m.HitRate:F0}%   ·   {editor.XamlRoot.RasterizationScale:P0} DPI";
            if (text == lastText) return;
            lastText = text;
            label.Text = text;
        };
        editor.Loaded += (_, _) => timer.Start();
        editor.Unloaded += (_, _) => timer.Stop();
    }
}
