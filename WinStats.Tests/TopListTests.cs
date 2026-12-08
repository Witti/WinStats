namespace WinStats.Tests;

public class TopListTests
{
    [Fact]
    public void Processes_with_the_same_name_become_one_row()
    {
        var top = TopList.GroupByName([
            new NamedValue("chrome", 10, 100),
            new NamedValue("chrome", 11, 300),
            new NamedValue("chrome", 12, 50),
        ], max: 8);

        NamedValue row = Assert.Single(top);
        Assert.Equal("chrome", row.Name);
        Assert.Equal(450, row.Value);
        Assert.Equal(11, row.Pid); // the biggest process supplies the icon
    }

    [Fact]
    public void Rows_are_ordered_by_value_and_limited()
    {
        var top = TopList.GroupByName([
            new NamedValue("a", 1, 10),
            new NamedValue("b", 2, 30),
            new NamedValue("c", 3, 20),
        ], max: 2);

        Assert.Equal(["b", "c"], top.Select(r => r.Name));
    }

    [Fact]
    public void Equal_values_are_ordered_by_name_so_rows_do_not_jump()
    {
        var top = TopList.GroupByName([
            new NamedValue("zeta", 1, 5),
            new NamedValue("Alpha", 2, 5),
        ], max: 8);

        Assert.Equal(["Alpha", "zeta"], top.Select(r => r.Name));
    }

    [Fact]
    public void Groups_below_the_minimum_are_left_out()
    {
        var top = TopList.GroupByName([
            new NamedValue("busy", 1, 0.5),
            new NamedValue("idle", 2, 0.0005),
        ], max: 8, minimum: 0.001);

        Assert.Equal(["busy"], top.Select(r => r.Name));
    }

    [Fact]
    public void Several_small_processes_can_together_pass_the_minimum()
    {
        var top = TopList.GroupByName([
            new NamedValue("helper", 1, 0.0006),
            new NamedValue("helper", 2, 0.0006),
        ], max: 8, minimum: 0.001);

        Assert.Single(top);
    }

    [Fact]
    public void Nothing_in_nothing_out()
    {
        Assert.Empty(TopList.GroupByName([], max: 8));
    }
}
