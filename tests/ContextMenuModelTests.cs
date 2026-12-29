using Xakpc.WinUI.CodeEditor.Core;
using Xunit;

namespace Xakpc.WinUI.CodeEditor.Tests;

public sealed class ContextMenuModelTests
{
    private sealed class FakeItem(string label, bool visible = true, bool isSeparator = false)
    {
        public string Label { get; set; } = label;
        public bool Visible { get; set; } = visible;
        public bool IsSeparator { get; } = isSeparator;
    }

    private static List<string> BuildLabels(ContextMenuModel<FakeItem> model)
    {
        var output = new List<FakeItem>();
        model.Populate(
            output,
            static () => new FakeItem("---", isSeparator: true),
            static item => item.Visible,
            static item => item.IsSeparator);
        return output.ConvertAll(static item => item.Label);
    }

    [Fact]
    public void Populate_SortsGroupsAndInsertsSingleSeparators()
    {
        var model = new ContextMenuModel<FakeItem>();
        model.Add(500, new FakeItem("Select All"), "editor.selectAll");
        model.Add(300, new FakeItem("Undo"), "editor.undo");
        model.Add(400, new FakeItem("Cut"), "editor.cut");
        model.Add(300, new FakeItem("Redo"), "editor.redo");
        model.Add(400, new FakeItem("Copy"), "editor.copy");
        model.Add(200, new FakeItem("Send Request"));
        model.Add(400, new FakeItem("Paste"), "editor.paste");
        model.Add(200, new FakeItem("Copy as cURL"));

        var labels = BuildLabels(model);

        Assert.Equal(
            [
                "Send Request",
                "Copy as cURL",
                "---",
                "Undo",
                "Redo",
                "---",
                "Cut",
                "Copy",
                "Paste",
                "---",
                "Select All"
            ],
            labels);
    }

    [Fact]
    public void FindRemoveAndRemoveGroup_UpdateModelCleanly()
    {
        var model = new ContextMenuModel<FakeItem>();
        model.Add(300, new FakeItem("Undo"), "editor.undo");
        model.Add(300, new FakeItem("Redo"), "editor.redo");
        model.Add(400, new FakeItem("Cut"), "editor.cut");
        model.Add(400, new FakeItem("Copy"), "editor.copy");
        model.Add(500, new FakeItem("Select All"), "editor.selectAll");

        var copy = model.Find("editor.copy");
        Assert.NotNull(copy);
        copy!.Label = "Copy Selection";

        Assert.True(model.Remove("editor.cut"));
        Assert.False(model.Remove("missing"));
        Assert.Equal(2, model.RemoveGroup(300));

        var labels = BuildLabels(model);
        Assert.Equal(["Copy Selection", "---", "Select All"], labels);
    }

    [Fact]
    public void Populate_SkipsCollapsedItemsAndCollapsesRedundantSeparators()
    {
        var model = new ContextMenuModel<FakeItem>();
        model.Add(100, new FakeItem("---", isSeparator: true));
        model.Add(100, new FakeItem("HiddenTop", visible: false));
        model.Add(200, new FakeItem("Alpha"));
        model.Add(200, new FakeItem("---", isSeparator: true));
        model.Add(200, new FakeItem("---", isSeparator: true));
        model.Add(200, new FakeItem("Beta"));
        model.Add(300, new FakeItem("HiddenMiddle", visible: false));
        model.Add(400, new FakeItem("Gamma"));
        model.Add(500, new FakeItem("---", isSeparator: true));
        model.Add(600, new FakeItem("HiddenBottom", visible: false));

        var labels = BuildLabels(model);

        Assert.Equal(["Alpha", "---", "Beta", "---", "Gamma"], labels);
    }

    [Fact]
    public void Populate_WhenEmptyOrCleared_EmitsNothing()
    {
        var model = new ContextMenuModel<FakeItem>();
        Assert.Empty(BuildLabels(model));

        model.Add(400, new FakeItem("Copy"), "editor.copy");
        model.Clear();
        Assert.Equal(0, model.Count);
        Assert.Empty(BuildLabels(model));
    }

    [Fact]
    public void Populate_HostCanAppendInsideBuiltInGroupWithoutExtraSeparator()
    {
        var model = new ContextMenuModel<FakeItem>();
        model.Add(400, new FakeItem("Cut"), "editor.cut");
        model.Add(400, new FakeItem("Copy"), "editor.copy");
        model.Add(400, new FakeItem("Paste"), "editor.paste");
        model.Add(400, new FakeItem("Copy as cURL"));
        model.Add(500, new FakeItem("Select All"), "editor.selectAll");

        var labels = BuildLabels(model);

        Assert.Equal(["Cut", "Copy", "Paste", "Copy as cURL", "---", "Select All"], labels);
    }
}
