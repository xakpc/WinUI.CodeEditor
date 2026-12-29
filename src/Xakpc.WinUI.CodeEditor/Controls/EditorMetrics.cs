namespace Xakpc.WinUI.CodeEditor.Controls;

internal sealed class EditorMetrics
{
    internal sealed class Samples
    {
        private readonly double[] _values = new double[512];
        private readonly double[] _sorted = new double[512];
        private int _index, _count;
        public double First { get; private set; }
        public long FirstTimestamp { get; private set; }
        public double Last { get; private set; }

        public void Add(double value)
        {
            if (_count == 0)
            {
                First = value;
                FirstTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();
            }
            Last = value;
            _values[_index] = value;
            _index = (_index + 1) % _values.Length;
            _count = Math.Min(_count + 1, _values.Length);
        }

        public double P99
        {
            get
            {
                if (_count == 0) return 0;
                Array.Copy(_values, _sorted, _count);
                Array.Sort(_sorted, 0, _count);
                return _sorted[(int)Math.Ceiling(_count * 0.99) - 1];
            }
        }

        public void Reset() => _index = _count = 0;
    }

    public Samples Draw { get; } = new();
    public Samples Commit { get; } = new();
    public long Frames, Hits, Misses, DrawMisses, Tokenizations;
    public double Open;
    public double HitRate => 100.0 * Hits / Math.Max(1, Hits + Misses);
}
