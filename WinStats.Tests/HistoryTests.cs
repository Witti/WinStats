namespace WinStats.Tests;

public class HistoryTests
{
    [Fact]
    public void Starts_as_zeros_of_the_given_length()
    {
        var history = new History(5);
        Assert.Equal(new double[5], history.ToArray());
    }

    [Fact]
    public void Keeps_the_newest_values_with_the_oldest_first()
    {
        var history = new History(3);
        foreach (double v in new[] { 1.0, 2, 3, 4 }) history.Add(v);
        Assert.Equal([2.0, 3, 4], history.ToArray());
    }

    [Fact]
    public void ToArray_returns_a_copy()
    {
        var history = new History(2);
        history.Add(1);
        double[] copy = history.ToArray();
        copy[1] = 99;
        Assert.Equal([0.0, 1], history.ToArray());
    }

    [Fact]
    public void Defaults_to_two_minutes_of_one_second_samples()
    {
        Assert.Equal(120, new History().ToArray().Length);
    }
}
