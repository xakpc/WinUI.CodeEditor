using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;

namespace Xakpc.WinUI.CodeEditor.Controls;

public sealed partial class CodeEditorControl
{
    private MenuFlyout? _contextFlyout;

    private void ConnectContextMenu()
    {
        ContextRequested += OnContextRequested;
    }

    private void CloseContextMenu()
    {
        if (_contextFlyout is not { } flyout) return;
        _contextFlyout = null;
        flyout.Hide();
    }

    private void OnContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        if (!IsLoaded || !IsEnabled || !IsContextMenuEnabled || IsInputLocked || ContextFlyout is not null)
            return;

        if (IsInChildOverlayOrScrollBar(args.OriginalSource as DependencyObject))
            return;

        bool isKeyboardInvoked = !args.TryGetPosition(Overlay, out Point anchorPoint);
        bool isInGutter = false;
        TextPosition targetPos;

        if (isKeyboardInvoked)
        {
            if (IsFocusInsideChildOverlay())
                return;

            targetPos = _doc.Caret;
            var bounds = GetPositionBounds(targetPos);
            anchorPoint = new Point(
                Math.Clamp(bounds.X, 0, Math.Max(0, Overlay.ActualWidth)),
                Math.Clamp(bounds.Y + bounds.Height, 0, Math.Max(0, Overlay.ActualHeight)));
        }
        else
        {
            if (anchorPoint.X < 0 || anchorPoint.Y < 0 ||
                anchorPoint.X > Overlay.ActualWidth || anchorPoint.Y > Overlay.ActualHeight)
            {
                return;
            }

            var yHit = _projection.HitTestY(anchorPoint.Y + Vertical.Value);
            if (yHit.IsViewZone)
                return;

            isInGutter = anchorPoint.X < _gutter;
            if (isInGutter)
            {
                targetPos = new TextPosition(yHit.LineIndex, 0);
            }
            else
            {
                Focus(FocusState.Pointer);
                targetPos = Hit(anchorPoint);
                bool insideSelection = HasSelection && targetPos >= SelectionStart && targetPos <= SelectionEnd;
                if (!insideSelection)
                {
                    if (SelectionMode == EditorSelectionMode.LineCursor)
                        Move(new TextPosition(targetPos.Line, 0), false);
                    else
                        Move(targetPos, false);
                }
            }
        }

        DismissHover();
        StopDrag();

        var model = new ContextMenuModel<MenuFlyoutItemBase>();
        if (!isInGutter)
            PopulateBuiltInContextMenuItems(model);

        string lineText = targetPos.Line >= 0 && targetPos.Line < LineCount ? _doc.Lines[targetPos.Line] : string.Empty;
        var eventArgs = new EditorContextMenuEventArgs(
            model,
            targetPos,
            anchorPoint,
            lineText,
            isInGutter,
            isKeyboardInvoked,
            HasSelection,
            SelectionStart,
            SelectionEnd);

        ContextMenuOpening?.Invoke(this, eventArgs);
        if (eventArgs.Cancel)
        {
            args.Handled = true;
            return;
        }

        if (!IsLoaded || IsInputLocked || model.Count == 0)
            return;

        var flyout = new MenuFlyout();

        model.Populate(
            flyout.Items,
            static () => new MenuFlyoutSeparator(),
            static item => item.Visibility == Visibility.Visible,
            static item => item is MenuFlyoutSeparator);

        if (flyout.Items.Count == 0)
            return;

        CloseContextMenu();
        _contextFlyout = flyout;
        flyout.Closed += (_, _) =>
        {
            if (ReferenceEquals(_contextFlyout, flyout))
                _contextFlyout = null;
        };

        args.Handled = true;
        flyout.ShowAt(Overlay, new FlyoutShowOptions { Position = anchorPoint });
    }

    private void PopulateBuiltInContextMenuItems(ContextMenuModel<MenuFlyoutItemBase> model)
    {
        if (!IsReadOnly)
        {
            model.Add(
                EditorContextMenuGroups.History,
                CreateMenuItem("Undo", Symbol.Undo, "Ctrl+Z", CanUndo, Undo),
                EditorContextMenuIds.Undo);

            model.Add(
                EditorContextMenuGroups.History,
                CreateMenuItem("Redo", Symbol.Redo, "Ctrl+Y", CanRedo, Redo),
                EditorContextMenuIds.Redo);

            model.Add(
                EditorContextMenuGroups.Clipboard,
                CreateMenuItem("Cut", Symbol.Cut, "Ctrl+X", CanCut, Cut),
                EditorContextMenuIds.Cut);

            model.Add(
                EditorContextMenuGroups.Clipboard,
                CreateMenuItem("Copy", Symbol.Copy, "Ctrl+C", CanCopy, Copy),
                EditorContextMenuIds.Copy);

            model.Add(
                EditorContextMenuGroups.Clipboard,
                CreateMenuItem("Paste", Symbol.Paste, "Ctrl+V", CanPaste, Paste),
                EditorContextMenuIds.Paste);
        }
        else
        {
            model.Add(
                EditorContextMenuGroups.Clipboard,
                CreateMenuItem("Copy", Symbol.Copy, "Ctrl+C", CanCopy, Copy),
                EditorContextMenuIds.Copy);
        }

        model.Add(
            EditorContextMenuGroups.Selection,
            CreateMenuItem("Select All", Symbol.SelectAll, "Ctrl+A", !IsInputLocked, SelectAll),
            EditorContextMenuIds.SelectAll);
    }

    private static MenuFlyoutItem CreateMenuItem(
        string text,
        Symbol symbol,
        string shortcutText,
        bool isEnabled,
        Action action)
    {
        var item = new MenuFlyoutItem
        {
            Text = text,
            Icon = new SymbolIcon(symbol),
            KeyboardAcceleratorTextOverride = shortcutText,
            IsEnabled = isEnabled
        };
        item.Click += (_, _) => action();
        return item;
    }

    private bool IsInChildOverlayOrScrollBar(DependencyObject? source)
    {
        var current = source;
        while (current is not null && !ReferenceEquals(current, this))
        {
            if (ReferenceEquals(current, ViewZoneLayer) ||
                ReferenceEquals(current, GutterWidgetLayer) ||
                ReferenceEquals(current, Vertical) ||
                ReferenceEquals(current, Horizontal))
            {
                return true;
            }
            current = VisualTreeHelper.GetParent(current);
        }
        return false;
    }
}
