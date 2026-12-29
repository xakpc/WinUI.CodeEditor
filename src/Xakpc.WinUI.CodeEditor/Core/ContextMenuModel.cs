namespace Xakpc.WinUI.CodeEditor.Core;

/// <summary>
/// Pure-C# ordered group builder for editor context menu items.
/// Handles stable group sorting, ID lookup/removal, and separator collapsing.
/// </summary>
internal sealed class ContextMenuModel<TItem> where TItem : class
{
    private readonly struct Entry(int groupOrder, int sequence, string? id, TItem item)
    {
        public int GroupOrder { get; } = groupOrder;
        public int Sequence { get; } = sequence;
        public string? Id { get; } = id;
        public TItem Item { get; } = item;
    }

    private readonly List<Entry> _entries = new(8);
    private int _nextSequence;

    public int Count => _entries.Count;

    public void Add(int groupOrder, TItem item, string? id = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        _entries.Add(new Entry(groupOrder, _nextSequence++, id, item));
    }

    public TItem? Find(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        for (int i = 0; i < _entries.Count; i++)
        {
            if (string.Equals(_entries[i].Id, id, StringComparison.Ordinal))
                return _entries[i].Item;
        }
        return null;
    }

    public bool Remove(string id)
    {
        if (string.IsNullOrEmpty(id)) return false;
        bool removed = false;
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            if (string.Equals(_entries[i].Id, id, StringComparison.Ordinal))
            {
                _entries.RemoveAt(i);
                removed = true;
            }
        }
        return removed;
    }

    public int RemoveGroup(int groupOrder)
    {
        int removed = 0;
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            if (_entries[i].GroupOrder == groupOrder)
            {
                _entries.RemoveAt(i);
                removed++;
            }
        }
        return removed;
    }

    public void Clear() => _entries.Clear();

    public void Populate(
        IList<TItem> target,
        Func<TItem> createSeparator,
        Func<TItem, bool>? isVisible = null,
        Func<TItem, bool>? isSeparator = null)
    {
        if (_entries.Count == 0) return;

        _entries.Sort(static (a, b) =>
        {
            int cmp = a.GroupOrder.CompareTo(b.GroupOrder);
            return cmp != 0 ? cmp : a.Sequence.CompareTo(b.Sequence);
        });

        int? lastGroup = null;
        bool pendingSeparator = false;
        bool hasAnyItem = false;

        for (int i = 0; i < _entries.Count; i++)
        {
            var entry = _entries[i];
            if (isVisible is not null && !isVisible(entry.Item))
                continue;

            bool itemIsSep = isSeparator is not null && isSeparator(entry.Item);
            if (itemIsSep)
            {
                if (hasAnyItem) pendingSeparator = true;
                continue;
            }

            if (hasAnyItem && (pendingSeparator || (lastGroup is int prev && prev != entry.GroupOrder)))
            {
                target.Add(createSeparator());
            }

            target.Add(entry.Item);
            lastGroup = entry.GroupOrder;
            pendingSeparator = false;
            hasAnyItem = true;
        }
    }
}
