namespace WinStats.Core;

/// <summary>Fixed-length series of the last samples, oldest first. Thread-safe.</summary>
public sealed class History(int length = 120)
{
    private readonly object _gate = new();
    private readonly double[] _values = new double[length];

    public void Add(double value)
    {
        lock (_gate)
        {
            Array.Copy(_values, 1, _values, 0, _values.Length - 1);
            _values[^1] = value;
        }
    }

    public double[] ToArray()
    {
        lock (_gate) return (double[])_values.Clone();
    }
}
