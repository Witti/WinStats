namespace WinStats.Tests;

public class CounterInstancesTests
{
    [Theory]
    [InlineData("0,0", 0)]
    [InlineData("0,13", 13)]
    [InlineData("1,2", 66)] // processor groups hold up to 64 processors
    public void Processor_instances_map_to_a_global_index(string instance, int expected)
    {
        Assert.True(CounterInstances.TryParseProcessor(instance, out int index));
        Assert.Equal(expected, index);
    }

    [Theory]
    [InlineData("_Total")]
    [InlineData("0,_Total")]
    [InlineData("")]
    [InlineData("0,1,2")]
    [InlineData("-1,3")]
    public void Processor_totals_and_garbage_are_rejected(string instance)
    {
        Assert.False(CounterInstances.TryParseProcessor(instance, out _));
    }

    [Fact]
    public void Disk_instance_with_one_letter()
    {
        Assert.True(CounterInstances.TryParsePhysicalDisk("0 C:", out int disk, out var letters));
        Assert.Equal(0, disk);
        Assert.Equal(["C"], letters);
    }

    [Fact]
    public void Disk_instance_with_several_letters()
    {
        Assert.True(CounterInstances.TryParsePhysicalDisk("1 D: E:", out int disk, out var letters));
        Assert.Equal(1, disk);
        Assert.Equal(["D", "E"], letters);
    }

    [Fact]
    public void Disk_without_a_drive_letter_is_still_a_disk()
    {
        Assert.True(CounterInstances.TryParsePhysicalDisk("2", out int disk, out var letters));
        Assert.Equal(2, disk);
        Assert.Empty(letters);
    }

    [Theory]
    [InlineData("_Total")]
    [InlineData("")]
    public void Disk_total_is_not_a_disk(string instance)
    {
        Assert.False(CounterInstances.TryParsePhysicalDisk(instance, out _, out _));
    }

    [Fact]
    public void Gpu_engine_instance_is_split_into_its_parts()
    {
        Assert.True(CounterInstances.TryParseGpuEngine(
            "pid_31348_luid_0x00000000_0x0000ed57_phys_0_eng_0_engtype_3d", out GpuEngineInstance e));
        Assert.Equal(new GpuEngineInstance(31348, "luid_0x00000000_0x0000ed57", 0, "3d"), e);
    }

    [Fact]
    public void Gpu_engine_type_may_contain_underscores()
    {
        Assert.True(CounterInstances.TryParseGpuEngine(
            "pid_4_luid_0x00000000_0x00012591_phys_0_eng_7_engtype_Security_1", out GpuEngineInstance e));
        Assert.Equal("Security_1", e.Type);
        Assert.Equal(7, e.Engine);
    }

    [Theory]
    [InlineData("luid_0x00000000_0x0000ED57_phys_0")] // a GPU Adapter Memory instance, not an engine
    [InlineData("pid_x_luid_0x0_0x0_phys_0_eng_0_engtype_3D")]
    [InlineData("")]
    public void Other_gpu_instances_are_rejected(string instance)
    {
        Assert.False(CounterInstances.TryParseGpuEngine(instance, out _));
    }

    [Fact]
    public void Gpu_luid_is_formatted_like_the_counter_instances()
    {
        string luid = CounterInstances.GpuLuid(0x0000ED57, 0);
        Assert.Equal("luid_0x00000000_0x0000ED57", luid);
        // Windows reports the instances in lower case; callers compare case-insensitively.
        Assert.Equal("luid_0x00000000_0x0000ed57", luid, ignoreCase: true);
    }
}
