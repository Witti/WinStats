namespace WinStats.Core;

/// <summary>
/// Turns ever-growing counters (CPU time, bytes read) into per-round differences, per key.
/// Call <see cref="Record"/> for every key of a round, then <see cref="EndRound"/>.
/// Keys not recorded in a round are forgotten, so exited processes do not pile up.
/// </summary>
public sealed class CounterDeltas<TKey> where TKey : notnull
{
    private Dictionary<TKey, long> _previous = new();
    private Dictionary<TKey, long> _current = new();

    /// <summary>True once a round has ended, i.e. differences can be computed.</summary>
    public bool HasBaseline { get; private set; }

    /// <summary>
    /// Stores the value and returns how much it grew since the previous round;
    /// null for a key seen for the first time, or when the counter went backwards (e.g. a reused id).
    /// </summary>
    public long? Record(TKey key, long value)
    {
        _current[key] = value;
        if (!_previous.TryGetValue(key, out long before) || value < before) return null;
        return value - before;
    }

    public void EndRound()
    {
        _previous = _current;
        _current = new Dictionary<TKey, long>(_previous.Count);
        HasBaseline = true;
    }
}
