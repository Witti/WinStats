namespace WinStats.Tests;

public class GpuLoadTests
{
    [Fact]
    public void No_samples_means_an_idle_gpu()
    {
        GpuLoadResult r = GpuLoad.Aggregate([]);
        Assert.Equal(0, r.Overall);
        Assert.Empty(r.ByType);
        Assert.Empty(r.ByPid);
    }

    [Fact]
    public void Processes_on_the_same_engine_add_up()
    {
        GpuLoadResult r = GpuLoad.Aggregate([
            new EngineSample(Pid: 1, Engine: 0, Type: "3D", Usage: 0.30),
            new EngineSample(Pid: 2, Engine: 0, Type: "3D", Usage: 0.25),
        ]);
        Assert.Equal(0.55, r.ByType["3D"], precision: 6);
        Assert.Equal(0.55, r.Overall, precision: 6);
    }

    [Fact]
    public void An_engine_is_capped_at_full_load()
    {
        GpuLoadResult r = GpuLoad.Aggregate([
            new EngineSample(1, 0, "3D", 0.8),
            new EngineSample(2, 0, "3D", 0.7),
        ]);
        Assert.Equal(1.0, r.Overall);
    }

    [Fact]
    public void Engines_of_one_type_count_the_busiest_not_the_sum()
    {
        GpuLoadResult r = GpuLoad.Aggregate([
            new EngineSample(1, Engine: 5, Type: "Copy", Usage: 0.2),
            new EngineSample(1, Engine: 6, Type: "Copy", Usage: 0.4),
        ]);
        Assert.Equal(0.4, r.ByType["Copy"], precision: 6);
    }

    [Fact]
    public void Overall_is_the_busiest_engine_type()
    {
        GpuLoadResult r = GpuLoad.Aggregate([
            new EngineSample(1, 0, "3D", 0.81),
            new EngineSample(4, 10, "Copy", 0.03),
        ]);
        Assert.Equal(0.81, r.Overall, precision: 6);
    }

    [Fact]
    public void Engine_types_are_matched_case_insensitively()
    {
        // Windows reports "engtype_3d"; the panel asks for "3D".
        GpuLoadResult r = GpuLoad.Aggregate([new EngineSample(1, 0, "3d", 0.5)]);
        Assert.Equal(0.5, r.ByType["3D"], precision: 6);
    }

    [Fact]
    public void A_process_counts_with_its_busiest_engine()
    {
        GpuLoadResult r = GpuLoad.Aggregate([
            new EngineSample(7, 0, "3D", 0.6),
            new EngineSample(7, 3, "VideoDecode", 0.1),
        ]);
        Assert.Equal(0.6, r.ByPid[7], precision: 6);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-0.1)]
    [InlineData(double.NaN)]
    public void Empty_or_invalid_samples_are_ignored(double usage)
    {
        GpuLoadResult r = GpuLoad.Aggregate([new EngineSample(1, 0, "3D", usage)]);
        Assert.Equal(0, r.Overall);
        Assert.Empty(r.ByPid);
    }
}
