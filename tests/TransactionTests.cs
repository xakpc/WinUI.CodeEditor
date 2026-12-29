using Xunit;
using Xakpc.WinUI.CodeEditor.Core;

namespace Editor.Tests;

public sealed class TransactionTests
{
    [Theory]
    [InlineData("A\r\nBC", "A\r\nXC")]
    [InlineData("A\nBC", "A\nXC")]
    public void TransactionUsesNormalizedOffsets(string source, string expected)
    {
        var doc = new EditorDocument();
        doc.SetText(source);
        doc.Anchor = new(1, 1);
        doc.Caret = new(1, 0);
        var history = new EditHistory();
        var transaction = new EditTransaction(doc);
        doc.Caret = doc.Anchor = transaction.Replace(doc, doc.SelectionStart, doc.SelectionEnd, "X");
        var change = transaction.Commit(doc, history);
        Assert.Equal((1, 1, 0), (change.FirstLine, change.OldEndLine, change.LineDelta));
        Assert.Equal(expected, doc.GetText());
        Assert.Equal(new EditDelta(2, 1, "B", 3, 2), history.Undo());
        Assert.Equal(new EditDelta(2, 1, "X", 3, 3), history.Redo());
    }

    [Fact]
    public void OriginalTextRestoredWithinTransactionDoesNotDiscardRedo()
    {
        var doc = new EditorDocument();
        doc.SetText("a\r\nb");
        var history = new EditHistory();
        history.RecordStandaloneEdit(0, "", "x", 0, 0, 1, 1);
        history.Undo();
        var transaction = new EditTransaction(doc);
        transaction.Replace(doc, new(1, 0), new(1, 1), "xy\nz");
        transaction.Replace(doc, new(1, 0), new(2, 1), "b");
        transaction.Commit(doc, history);
        Assert.False(history.CanUndo);
        Assert.True(history.CanRedo);
    }

    [Fact]
    public void DisjointOverlappingAndMultilineEditsRoundTripAsOneUnit()
    {
        var random = new Random(1583);
        var doc = new EditorDocument();
        string[] replacements = ["", "abc", "\n", "x\ny\nz", "π", "\n\n", "a\tb"];
        for (int run = 0; run < 500; run++)
        {
            doc.SetText("abcd\r\nefgh\r\nijkl\r\nmnop\r\nqrst\r\n");
            var source = doc.GetText();
            var oldLines = doc.Lines.ToArray();
            var history = new EditHistory();
            var transaction = new EditTransaction(doc);
            string model = doc.GetTextNormalized();
            for (int i = 0; i < 12; i++)
            {
                int a = random.Next(model.Length + 1);
                int b = random.Next(a, model.Length + 1);
                string text = replacements[random.Next(replacements.Length)];
                doc.Caret = doc.Anchor = transaction.Replace(doc, doc.PositionAt(a), doc.PositionAt(b), text);
                model = model[..a] + text + model[b..];
            }

            var change = transaction.Commit(doc, history);
            Assert.Equal(model, doc.GetTextNormalized());
            Assert.Equal(doc.LineCount - oldLines.Length, change.LineDelta);
            Assert.Equal(oldLines.Take(change.FirstLine), doc.Lines.Take(change.FirstLine));
            Assert.Equal(oldLines.Skip(change.OldEndLine + 1), doc.Lines.Skip(change.NewEndLine + 1));
            if (doc.GetText() == source)
            {
                Assert.False(history.CanUndo);
                continue;
            }

            Assert.Equal(1, history.UndoCount);
            var undo = history.Undo()!.Value;
            doc.ApplyDelta(undo.Offset, undo.RemoveLength, undo.InsertText);
            Assert.Equal(source, doc.GetText());
            var redo = history.Redo()!.Value;
            doc.ApplyDelta(redo.Offset, redo.RemoveLength, redo.InsertText);
            Assert.Equal(model, doc.GetTextNormalized());
        }
    }

    [Theory]
    [InlineData("a\rb\nc\r\nd\r\r\n")]
    [InlineData("\r\n\r\n\n\r")]
    [InlineData("")]
    [InlineData("\r")]
    public void LoadingMixedSeparatorsMatchesNormalization(string source)
    {
        var doc = new EditorDocument();
        doc.SetText(source);
        Assert.Equal(EditorDocument.Normalize(source), doc.GetTextNormalized());
        Assert.Equal(EditorDocument.DetectLineEnding(source), doc.LineEnding);
        Assert.Equal(doc.Lines.Max(l => l.Length), doc.MaxLineLength);
    }
}
