namespace WinStats.Tests;

public class CounterDeltasTests
{
    [Fact]
    public void First_round_has_no_differences()
    {
        var deltas = new CounterDeltas<int>();
        Assert.False(deltas.HasBaseline);
        Assert.Null(deltas.Record(1, 100));
    }

    [Fact]
    public void Second_round_returns_the_growth()
    {
        var deltas = new CounterDeltas<int>();
        deltas.Record(1, 100);
        deltas.EndRound();

        Assert.True(deltas.HasBaseline);
        Assert.Equal(50, deltas.Record(1, 150));
    }

    [Fact]
    public void A_new_key_has_no_difference_yet()
    {
        var deltas = new CounterDeltas<int>();
        deltas.Record(1, 100);
        deltas.EndRound();

        Assert.Null(deltas.Record(2, 500));
    }

    [Fact]
    public void A_counter_going_backwards_gives_no_difference()
    {
        var deltas = new CounterDeltas<int>();
        deltas.Record(1, 100);
        deltas.EndRound();

        Assert.Null(deltas.Record(1, 40));
    }

    [Fact]
    public void Keys_missing_from_a_round_are_forgotten()
    {
        var deltas = new CounterDeltas<int>();
        deltas.Record(1, 100);
        deltas.EndRound();
        deltas.EndRound(); // key 1 not recorded: the process exited

        Assert.Null(deltas.Record(1, 200));
    }

    [Fact]
    public void Composite_keys_separate_a_reused_process_id()
    {
        var deltas = new CounterDeltas<(int Pid, long Created)>();
        deltas.Record((42, 1000), 500);
        deltas.EndRound();

        // Same pid, different start time: a new process, not 500 bytes less.
        Assert.Null(deltas.Record((42, 2000), 10));
    }
}
