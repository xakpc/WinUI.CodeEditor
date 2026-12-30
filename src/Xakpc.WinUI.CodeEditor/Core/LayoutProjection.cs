namespace Xakpc.WinUI.CodeEditor.Core;

/// <summary>Specifies whether a View Zone attaches above or below its anchor line.</summary>
public enum ViewZoneAnchor : byte
{
    /// <summary>Render the zone immediately above the anchor line (for file headers and hunk separators).</summary>
    BeforeLine = 0,
    /// <summary>Render the zone immediately below the anchor line (for inline threads, drafts, and composers).</summary>
    AfterLine = 1
}

/// <summary>Pure-C# layout descriptor for one interstitial View Zone.</summary>
/// <param name="Id">Stable positive identifier owned by the host or editor.</param>
/// <param name="Anchor">Placement relative to <paramref name="LineIndex"/>.</param>
/// <param name="LineIndex">Zero-based logical line index this zone attaches to.</param>
/// <param name="Height">Height of the zone in DIPs (non-negative).</param>
/// <param name="Order">Position among zones with the same anchor and line. Equal values keep insertion order.</param>
/// <param name="IsCursorStop">True when the line cursor can stop on the zone.</param>
internal readonly record struct ProjectionZone(
    int Id, ViewZoneAnchor Anchor, int LineIndex, double Height, int Order = 0, bool IsCursorStop = false);

/// <summary>Vertical geometry of one visible View Zone in document coordinates.</summary>
internal readonly record struct VisibleProjectionZone(
    int ZoneId,
    int LineIndex,
    ViewZoneAnchor Anchor,
    double Top,
    double Height);

/// <summary>Vertical hit-test result in document coordinates.</summary>
/// <param name="IsViewZone">True when <c>Y</c> landed inside a View Zone rather than a code row.</param>
/// <param name="LineIndex">Zero-based logical line index owning this vertical slot.</param>
/// <param name="SubRow">Zero-based wrapped sub-row index within <paramref name="LineIndex"/> when not in a View Zone.</param>
/// <param name="ViewZoneId">Identifier of the hit View Zone, or -1 when hitting a code row.</param>
/// <param name="LocalY">Offset from the top of the hit code line or View Zone in DIPs.</param>
internal readonly record struct YHitResult(
    bool IsViewZone,
    int LineIndex,
    int SubRow,
    int ViewZoneId,
    double LocalY);

/// <summary>
/// Pure-C# height projection mapping logical lines, optional wrapped sub-rows, and interstitial
/// View Zones to vertical document coordinates.
/// Uses an O(1) zero-allocation fast path whenever <see cref="WordWrap"/> is <c>false</c> and
/// no View Zones are registered; switches seamlessly to a Fenwick tree otherwise.
/// </summary>
internal sealed class LayoutProjection
{
    private int _lineCount = 1;
    private double _pitch = 20;
    private bool _wordWrap;
    private int _totalZoneCount;

    // Populated lazily only when !IsFastPath.
    private bool _treeMaterialized;
    private int[] _visualRows = [];
    private double[] _beforeHeight = [];
    private double[] _afterHeight = [];
    private double[] _slotHeight = [];
    private double[] _bit = []; // 1-indexed Fenwick tree over _slotHeight
    private int _bitHighBit;
    private double _totalHeight = 20;

    private readonly Dictionary<int, List<ProjectionZone>> _beforeZones = [];
    private readonly Dictionary<int, List<ProjectionZone>> _afterZones = [];
    private readonly Dictionary<int, (ViewZoneAnchor Anchor, int LineIndex)> _zoneIndex = [];

    /// <summary>True when unwrapped and free of View Zones, enabling O(1) fixed-pitch math.</summary>
    public bool IsFastPath => !_wordWrap && _totalZoneCount == 0;

    /// <summary>Number of logical lines tracked by this projection.</summary>
    public int LineCount => _lineCount;

    /// <summary>Height of a single visual code row in DIPs.</summary>
    public double Pitch => _pitch;

    /// <summary>True when wrapped multi-row lines are active.</summary>
    public bool WordWrap => _wordWrap;

    /// <summary>Total number of registered View Zones.</summary>
    public int ViewZoneCount => _totalZoneCount;

    /// <summary>Total vertical document extent in DIPs.</summary>
    public double TotalHeight => IsFastPath ? _lineCount * _pitch : _totalHeight;

    /// <summary>Resets line count, pitch, and wrap mode. Existing View Zones are cleared.</summary>
    public void Reset(int lineCount, double pitch, bool wordWrap)
    {
        _lineCount = Math.Max(1, lineCount);
        _pitch = Math.Max(1, pitch);
        _wordWrap = wordWrap;
        _beforeZones.Clear();
        _afterZones.Clear();
        _zoneIndex.Clear();
        _totalZoneCount = 0;

        if (IsFastPath)
        {
            _treeMaterialized = false;
            _totalHeight = _lineCount * _pitch;
        }
        else
        {
            MaterializeTree();
        }
    }

    /// <summary>Updates row pitch without discarding View Zones.</summary>
    public void SetPitch(double pitch)
    {
        pitch = Math.Max(1, pitch);
        if (Math.Abs(_pitch - pitch) < 1e-6) return;
        _pitch = pitch;
        if (IsFastPath)
        {
            _totalHeight = _lineCount * _pitch;
            return;
        }

        if (_treeMaterialized)
        {
            RebuildHeightsAndTree();
        }
    }

    /// <summary>Enables or disables word wrap without discarding View Zones.</summary>
    public void SetWordWrap(bool wordWrap)
    {
        if (_wordWrap == wordWrap) return;
        _wordWrap = wordWrap;
        if (IsFastPath)
        {
            _treeMaterialized = false;
            _totalHeight = _lineCount * _pitch;
            return;
        }

        if (!_treeMaterialized)
        {
            MaterializeTree();
        }
        else if (!wordWrap)
        {
            Array.Fill(_visualRows, 1, 0, _lineCount);
            RebuildHeightsAndTree();
        }
    }

    /// <summary>Returns the number of wrapped visual sub-rows for <paramref name="lineIndex"/>.</summary>
    public int GetVisualRowCount(int lineIndex)
    {
        if (IsFastPath || !_treeMaterialized) return 1;
        return _visualRows[Math.Clamp(lineIndex, 0, _lineCount - 1)];
    }

    /// <summary>Sets the wrapped visual sub-row count for one logical line in O(log N).</summary>
    public void SetVisualRowCount(int lineIndex, int rowCount)
    {
        if (lineIndex < 0 || lineIndex >= _lineCount) return;
        rowCount = Math.Max(1, rowCount);
        if (IsFastPath)
        {
            if (rowCount == 1) return;
            _wordWrap = true;
            MaterializeTree();
        }
        else if (!_treeMaterialized)
        {
            MaterializeTree();
        }

        if (_visualRows[lineIndex] == rowCount) return;
        _visualRows[lineIndex] = rowCount;
        UpdateSlotHeight(lineIndex);
    }

    /// <summary>Replaces visual row counts for all lines in one linear rebuild.</summary>
    public void SetAllVisualRowCounts(ReadOnlySpan<int> counts)
    {
        if (IsFastPath) return;
        if (!_treeMaterialized) MaterializeTree();
        int n = Math.Min(_lineCount, counts.Length);
        for (int i = 0; i < n; i++) _visualRows[i] = Math.Max(1, counts[i]);
        for (int i = n; i < _lineCount; i++) _visualRows[i] = 1;
        RebuildHeightsAndTree();
    }

    /// <summary>Adds a View Zone anchored to a line and updates the projection in O(log N).</summary>
    public void AddZone(ProjectionZone zone)
    {
        if (_zoneIndex.ContainsKey(zone.Id))
            throw new ArgumentException($"ViewZone id {zone.Id} is already registered.", nameof(zone));

        int line = Math.Clamp(zone.LineIndex, 0, _lineCount - 1);
        double height = Math.Max(0, zone.Height);
        var normalized = zone with { LineIndex = line, Height = height };

        bool wasFast = IsFastPath;
        _totalZoneCount++;
        if (wasFast || !_treeMaterialized) MaterializeTree();

        var dict = normalized.Anchor == ViewZoneAnchor.BeforeLine ? _beforeZones : _afterZones;
        if (!dict.TryGetValue(line, out var list))
        {
            list = [];
            dict[line] = list;
        }
        InsertOrdered(list, normalized);
        _zoneIndex[normalized.Id] = (normalized.Anchor, line);

        if (normalized.Anchor == ViewZoneAnchor.BeforeLine)
            _beforeHeight[line] += height;
        else
            _afterHeight[line] += height;

        UpdateSlotHeight(line);
    }

    /// <summary>Removes a View Zone by id and updates the projection in O(log N).</summary>
    public bool RemoveZone(int zoneId)
    {
        if (!_zoneIndex.Remove(zoneId, out var loc)) return false;

        var dict = loc.Anchor == ViewZoneAnchor.BeforeLine ? _beforeZones : _afterZones;
        if (dict.TryGetValue(loc.LineIndex, out var list))
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Id != zoneId) continue;
                double removed = list[i].Height;
                list.RemoveAt(i);
                if (list.Count == 0) dict.Remove(loc.LineIndex);

                _totalZoneCount--;
                if (IsFastPath)
                {
                    _treeMaterialized = false;
                    _totalHeight = _lineCount * _pitch;
                    return true;
                }

                if (loc.Anchor == ViewZoneAnchor.BeforeLine)
                    _beforeHeight[loc.LineIndex] = Math.Max(0, _beforeHeight[loc.LineIndex] - removed);
                else
                    _afterHeight[loc.LineIndex] = Math.Max(0, _afterHeight[loc.LineIndex] - removed);

                UpdateSlotHeight(loc.LineIndex);
                return true;
            }
        }

        return false;
    }

    /// <summary>Removes all registered View Zones.</summary>
    public void ClearZones()
    {
        if (_totalZoneCount == 0) return;
        _beforeZones.Clear();
        _afterZones.Clear();
        _zoneIndex.Clear();
        _totalZoneCount = 0;

        if (IsFastPath)
        {
            _treeMaterialized = false;
            _totalHeight = _lineCount * _pitch;
            return;
        }

        if (_treeMaterialized)
        {
            Array.Clear(_beforeHeight, 0, _lineCount);
            Array.Clear(_afterHeight, 0, _lineCount);
            RebuildHeightsAndTree();
        }
    }

    /// <summary>Updates the measured height of a registered View Zone in O(log N).</summary>
    public double UpdateZoneHeight(int zoneId, double newHeight)
    {
        newHeight = Math.Max(0, newHeight);
        if (!_zoneIndex.TryGetValue(zoneId, out var loc)) return 0;

        var dict = loc.Anchor == ViewZoneAnchor.BeforeLine ? _beforeZones : _afterZones;
        if (!dict.TryGetValue(loc.LineIndex, out var list)) return 0;

        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].Id != zoneId) continue;
            double delta = newHeight - list[i].Height;
            if (Math.Abs(delta) < 1e-6) return 0;

            list[i] = list[i] with { Height = newHeight };
            if (loc.Anchor == ViewZoneAnchor.BeforeLine)
                _beforeHeight[loc.LineIndex] = Math.Max(0, _beforeHeight[loc.LineIndex] + delta);
            else
                _afterHeight[loc.LineIndex] = Math.Max(0, _afterHeight[loc.LineIndex] + delta);

            UpdateSlotHeight(loc.LineIndex);
            return delta;
        }

        return 0;
    }

    /// <summary>
    /// Adjusts line counts and View Zone anchors after a document edit spanning
    /// <c>[firstLine..oldEndLine]</c> with net line change <paramref name="lineDelta"/>.
    /// </summary>
    public void ApplyLineDelta(int firstLine, int oldEndLine, int lineDelta)
    {
        int newLineCount = Math.Max(1, _lineCount + lineDelta);
        if (IsFastPath)
        {
            _lineCount = newLineCount;
            _totalHeight = _lineCount * _pitch;
            return;
        }

        if (!_treeMaterialized) MaterializeTree();
        if (lineDelta == 0) return;

        int oldLineCount = _lineCount;
        _lineCount = newLineCount;
        EnsureCapacity(_lineCount);

        if (lineDelta > 0)
        {
            int tailStart = Math.Min(oldLineCount, oldEndLine + 1);
            int tailCount = oldLineCount - tailStart;
            if (tailCount > 0)
            {
                Array.Copy(_visualRows, tailStart, _visualRows, tailStart + lineDelta, tailCount);
            }
            int fillEnd = Math.Min(_lineCount, oldEndLine + lineDelta + 1);
            for (int i = firstLine; i < fillEnd; i++) _visualRows[i] = 1;
        }
        else
        {
            int tailStart = Math.Min(oldLineCount, oldEndLine + 1);
            int tailCount = oldLineCount - tailStart;
            int dest = Math.Max(0, tailStart + lineDelta);
            if (tailCount > 0)
            {
                Array.Copy(_visualRows, tailStart, _visualRows, dest, Math.Min(tailCount, _lineCount - dest));
            }
            if (firstLine < _lineCount) _visualRows[firstLine] = 1;
        }

        ShiftZones(oldEndLine, lineDelta);
        RebuildZoneHeightsFromMaps();
        RebuildHeightsAndTree();
    }

    /// <summary>Top Y of the logical line slot (including any <see cref="ViewZoneAnchor.BeforeLine"/> zones).</summary>
    public double GetSlotTop(int lineIndex)
    {
        lineIndex = Math.Clamp(lineIndex, 0, _lineCount - 1);
        if (IsFastPath) return lineIndex * _pitch;
        return PrefixSum(lineIndex);
    }

    /// <summary>Top Y of the first visual code row of <paramref name="lineIndex"/>.</summary>
    public double GetLineTop(int lineIndex)
    {
        lineIndex = Math.Clamp(lineIndex, 0, _lineCount - 1);
        if (IsFastPath) return lineIndex * _pitch;
        return PrefixSum(lineIndex) + _beforeHeight[lineIndex];
    }

    /// <summary>Height in DIPs of the code rows of <paramref name="lineIndex"/> (excluding View Zones).</summary>
    public double GetLineCodeHeight(int lineIndex)
    {
        if (IsFastPath) return _pitch;
        lineIndex = Math.Clamp(lineIndex, 0, _lineCount - 1);
        return _visualRows[lineIndex] * _pitch;
    }

    /// <summary>Total height in DIPs of <paramref name="lineIndex"/> including its Before/After View Zones.</summary>
    public double GetSlotHeight(int lineIndex)
    {
        if (IsFastPath) return _pitch;
        lineIndex = Math.Clamp(lineIndex, 0, _lineCount - 1);
        return _slotHeight[lineIndex];
    }

    /// <summary>Top Y of a specific View Zone, or <c>false</c> if not found.</summary>
    public bool TryGetZoneBounds(int zoneId, out double top, out double height, out int lineIndex)
    {
        if (!_zoneIndex.TryGetValue(zoneId, out var loc))
        {
            top = height = 0;
            lineIndex = -1;
            return false;
        }

        lineIndex = loc.LineIndex;
        double y = loc.Anchor == ViewZoneAnchor.BeforeLine
            ? GetSlotTop(lineIndex)
            : GetLineTop(lineIndex) + GetLineCodeHeight(lineIndex);

        var dict = loc.Anchor == ViewZoneAnchor.BeforeLine ? _beforeZones : _afterZones;
        if (dict.TryGetValue(lineIndex, out var list))
        {
            foreach (var z in list)
            {
                if (z.Id == zoneId)
                {
                    top = y;
                    height = z.Height;
                    return true;
                }
                y += z.Height;
            }
        }

        top = height = 0;
        return false;
    }

    /// <summary>Returns the first logical line whose slot intersects or follows <paramref name="y"/>.</summary>
    public int GetFirstLineAtOrAfterY(double y)
    {
        if (y <= 0 || _lineCount <= 1) return 0;
        if (IsFastPath) return Math.Clamp((int)Math.Floor(y / _pitch), 0, _lineCount - 1);
        if (y >= _totalHeight) return _lineCount - 1;
        return LowerBoundLine(y);
    }

    /// <summary>Returns the last logical line whose slot starts at or before <paramref name="y"/>.</summary>
    public int GetLastLineAtOrBeforeY(double y)
    {
        if (y <= 0 || _lineCount <= 1) return 0;
        if (IsFastPath) return Math.Clamp((int)Math.Floor(y / _pitch), 0, _lineCount - 1);
        if (y >= _totalHeight) return _lineCount - 1;
        return LowerBoundLine(y);
    }

    /// <summary>Resolves a document Y coordinate to a code sub-row or View Zone.</summary>
    public YHitResult HitTestY(double y)
    {
        if (IsFastPath)
        {
            double clamped = Math.Max(0, y);
            int line = Math.Clamp((int)Math.Floor(clamped / _pitch), 0, _lineCount - 1);
            return new YHitResult(false, line, 0, -1, Math.Max(0, clamped - line * _pitch));
        }

        double target = Math.Clamp(y, 0, Math.Max(0, _totalHeight - 1e-6));
        int lineIdx = LowerBoundLine(target);
        double slotTop = PrefixSum(lineIdx);
        double offset = target - slotTop;

        double beforeH = _beforeHeight[lineIdx];
        if (offset < beforeH && _beforeZones.TryGetValue(lineIdx, out var beforeList))
        {
            double acc = 0;
            foreach (var z in beforeList)
            {
                if (offset < acc + z.Height)
                    return new YHitResult(true, lineIdx, 0, z.Id, offset - acc);
                acc += z.Height;
            }
        }

        double codeOffset = offset - beforeH;
        double codeH = _visualRows[lineIdx] * _pitch;
        if (codeOffset < codeH || _afterHeight[lineIdx] <= 0)
        {
            int subRow = Math.Clamp((int)Math.Floor(Math.Max(0, codeOffset) / _pitch), 0, _visualRows[lineIdx] - 1);
            return new YHitResult(false, lineIdx, subRow, -1, Math.Max(0, codeOffset - subRow * _pitch));
        }

        double afterOffset = codeOffset - codeH;
        if (_afterZones.TryGetValue(lineIdx, out var afterList))
        {
            double acc = 0;
            foreach (var z in afterList)
            {
                if (afterOffset < acc + z.Height)
                    return new YHitResult(true, lineIdx, _visualRows[lineIdx] - 1, z.Id, afterOffset - acc);
                acc += z.Height;
            }
            if (afterList.Count > 0)
            {
                var last = afterList[^1];
                return new YHitResult(true, lineIdx, _visualRows[lineIdx] - 1, last.Id, last.Height);
            }
        }

        return new YHitResult(false, lineIdx, _visualRows[lineIdx] - 1, -1, _pitch);
    }

    /// <summary>Collects all View Zones intersecting <c>[viewTop..viewBottom]</c>.</summary>
    public void GetVisibleZones(double viewTop, double viewBottom, List<VisibleProjectionZone> output)
    {
        output.Clear();
        if (_totalZoneCount == 0 || viewBottom < viewTop) return;

        int first = GetFirstLineAtOrAfterY(Math.Max(0, viewTop));
        int last = GetLastLineAtOrBeforeY(Math.Max(0, viewBottom));

        for (int line = first; line <= last; line++)
        {
            if (_beforeZones.TryGetValue(line, out var beforeList))
            {
                double y = GetSlotTop(line);
                foreach (var z in beforeList)
                {
                    if (y + z.Height >= viewTop && y <= viewBottom)
                        output.Add(new VisibleProjectionZone(z.Id, line, ViewZoneAnchor.BeforeLine, y, z.Height));
                    y += z.Height;
                }
            }

            if (_afterZones.TryGetValue(line, out var afterList))
            {
                double y = GetLineTop(line) + GetLineCodeHeight(line);
                foreach (var z in afterList)
                {
                    if (y + z.Height >= viewTop && y <= viewBottom)
                        output.Add(new VisibleProjectionZone(z.Id, line, ViewZoneAnchor.AfterLine, y, z.Height));
                    y += z.Height;
                }
            }
        }
    }

    /// <summary>
    /// Moves a line cursor one stop up or down through code lines and cursor-stop zones in display order.
    /// A zone id of -1 means the code line. Returns the same stop at either end of the document.
    /// </summary>
    public (int LineIndex, int ZoneId) MoveCursor(int lineIndex, int zoneId, int direction)
    {
        int step = direction < 0 ? -1 : 1;
        int line = Math.Clamp(lineIndex, 0, _lineCount - 1);
        if (_zoneIndex.TryGetValue(zoneId, out var location)) line = location.LineIndex;
        else zoneId = -1;

        var stops = new List<int>();
        CollectCursorStops(line, zoneId, stops);
        int next = stops.IndexOf(zoneId) + step;
        if (next >= 0 && next < stops.Count) return (line, stops[next]);
        if (line + step < 0 || line + step >= _lineCount) return (line, zoneId);

        line += step;
        CollectCursorStops(line, zoneId, stops);
        return (line, step > 0 ? stops[0] : stops[^1]);
    }

    private void CollectCursorStops(int line, int current, List<int> stops)
    {
        stops.Clear();
        Collect(_beforeZones);
        stops.Add(-1);
        Collect(_afterZones);

        void Collect(Dictionary<int, List<ProjectionZone>> map)
        {
            if (!map.TryGetValue(line, out var list)) return;
            foreach (var zone in list)
                if (zone.IsCursorStop || zone.Id == current) stops.Add(zone.Id);
        }
    }

    private static void InsertOrdered(List<ProjectionZone> list, ProjectionZone zone)
    {
        int index = list.Count;
        while (index > 0 && list[index - 1].Order > zone.Order) index--;
        list.Insert(index, zone);
    }

    private void MaterializeTree()
    {
        EnsureCapacity(_lineCount);
        Array.Fill(_visualRows, 1, 0, _lineCount);
        RebuildZoneHeightsFromMaps();
        RebuildHeightsAndTree();
        _treeMaterialized = true;
    }

    private void EnsureCapacity(int required)
    {
        if (_visualRows.Length >= required) return;
        int cap = Math.Max(required, Math.Max(16, _visualRows.Length * 2));
        Array.Resize(ref _visualRows, cap);
        Array.Resize(ref _beforeHeight, cap);
        Array.Resize(ref _afterHeight, cap);
        Array.Resize(ref _slotHeight, cap);
        Array.Resize(ref _bit, cap + 1);
    }

    private void ShiftZones(int oldEndLine, int lineDelta)
    {
        if (_totalZoneCount == 0) return;

        ShiftMap(_beforeZones, ViewZoneAnchor.BeforeLine, oldEndLine, lineDelta);
        ShiftMap(_afterZones, ViewZoneAnchor.AfterLine, oldEndLine, lineDelta);
    }

    private void ShiftMap(Dictionary<int, List<ProjectionZone>> map, ViewZoneAnchor anchor, int oldEndLine, int lineDelta)
    {
        if (map.Count == 0) return;
        var moved = new List<(int NewLine, ProjectionZone Zone)>();
        var keys = new List<int>(map.Keys);
        foreach (int line in keys)
        {
            if (line <= oldEndLine && line < _lineCount) continue;
            var list = map[line];
            map.Remove(line);
            int targetLine = line > oldEndLine
                ? Math.Clamp(line + lineDelta, 0, _lineCount - 1)
                : _lineCount - 1;
            foreach (var z in list)
            {
                var updated = z with { LineIndex = targetLine };
                moved.Add((targetLine, updated));
                _zoneIndex[updated.Id] = (anchor, targetLine);
            }
        }

        foreach (var (targetLine, z) in moved)
        {
            if (!map.TryGetValue(targetLine, out var dest))
            {
                dest = [];
                map[targetLine] = dest;
            }
            InsertOrdered(dest, z);
        }
    }

    private void RebuildZoneHeightsFromMaps()
    {
        Array.Clear(_beforeHeight, 0, _lineCount);
        Array.Clear(_afterHeight, 0, _lineCount);
        foreach (var (line, list) in _beforeZones)
        {
            if (line >= 0 && line < _lineCount)
            {
                double sum = 0;
                foreach (var z in list) sum += z.Height;
                _beforeHeight[line] = sum;
            }
        }
        foreach (var (line, list) in _afterZones)
        {
            if (line >= 0 && line < _lineCount)
            {
                double sum = 0;
                foreach (var z in list) sum += z.Height;
                _afterHeight[line] = sum;
            }
        }
    }

    private void RebuildHeightsAndTree()
    {
        Array.Clear(_bit, 0, _lineCount + 1);
        double total = 0;
        for (int i = 0; i < _lineCount; i++)
        {
            double h = _beforeHeight[i] + _visualRows[i] * _pitch + _afterHeight[i];
            _slotHeight[i] = h;
            total += h;
            int idx = i + 1;
            _bit[idx] += h;
            int parent = idx + (idx & -idx);
            if (parent <= _lineCount) _bit[parent] += _bit[idx];
        }
        _totalHeight = total;

        int high = 1;
        while ((high << 1) <= _lineCount) high <<= 1;
        _bitHighBit = high;
    }

    private void UpdateSlotHeight(int lineIndex)
    {
        double next = _beforeHeight[lineIndex] + _visualRows[lineIndex] * _pitch + _afterHeight[lineIndex];
        double delta = next - _slotHeight[lineIndex];
        if (Math.Abs(delta) < 1e-9) return;

        _slotHeight[lineIndex] = next;
        _totalHeight += delta;
        for (int idx = lineIndex + 1; idx <= _lineCount; idx += idx & -idx)
            _bit[idx] += delta;
    }

    private double PrefixSum(int count)
    {
        double sum = 0;
        for (int idx = count; idx > 0; idx -= idx & -idx)
            sum += _bit[idx];
        return sum;
    }

    // Smallest line index whose slot end (> PrefixSum(line + 1)) exceeds target y.
    private int LowerBoundLine(double y)
    {
        int pos = 0;
        double acc = 0;
        for (int step = _bitHighBit; step > 0; step >>= 1)
        {
            int next = pos + step;
            if (next <= _lineCount && acc + _bit[next] <= y)
            {
                acc += _bit[next];
                pos = next;
            }
        }
        return Math.Min(pos, _lineCount - 1);
    }
}
