using System.Xml.Linq;

namespace WinStats.Tests;

public class AutostartTaskTests
{
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    private static XElement Build(string exe = @"C:\Apps\WinStats.exe", bool elevated = true) =>
        XDocument.Parse(AutostartTask.BuildXml(exe, "S-1-5-21-1-2-3-1001", @"PC\someone", elevated)).Root!;

    [Fact]
    public void Run_command_quotes_the_path()
    {
        Assert.Equal("\"C:\\Program Files\\WinStats\\WinStats.exe\"", AutostartTask.RunCommand(@"C:\Program Files\WinStats\WinStats.exe"));
    }

    [Fact]
    public void Task_starts_the_exe_when_the_user_signs_in()
    {
        XElement task = Build();

        Assert.Equal(@"C:\Apps\WinStats.exe", task.Descendants(Ns + "Command").Single().Value);
        Assert.Equal(@"PC\someone", task.Descendants(Ns + "LogonTrigger").Single().Element(Ns + "UserId")!.Value);
        Assert.Equal("S-1-5-21-1-2-3-1001", task.Descendants(Ns + "Principal").Single().Element(Ns + "UserId")!.Value);
    }

    [Theory]
    [InlineData(true, "HighestAvailable")]
    [InlineData(false, "LeastPrivilege")]
    public void Run_level_follows_the_elevated_flag(bool elevated, string expected)
    {
        Assert.Equal(expected, Build(elevated: elevated).Descendants(Ns + "RunLevel").Single().Value);
    }

    [Fact]
    public void Task_is_not_stopped_after_three_days_or_on_battery()
    {
        XElement settings = Build().Element(Ns + "Settings")!;

        Assert.Equal("PT0S", settings.Element(Ns + "ExecutionTimeLimit")!.Value); // no time limit
        Assert.Equal("false", settings.Element(Ns + "DisallowStartIfOnBatteries")!.Value);
        Assert.Equal("false", settings.Element(Ns + "StopIfGoingOnBatteries")!.Value);
        Assert.Equal("IgnoreNew", settings.Element(Ns + "MultipleInstancesPolicy")!.Value);
    }

    [Fact]
    public void Special_characters_in_the_path_are_escaped()
    {
        XElement task = Build(@"C:\Tom & Jerry <test>\WinStats.exe");
        Assert.Equal(@"C:\Tom & Jerry <test>\WinStats.exe", task.Descendants(Ns + "Command").Single().Value);
    }

    [Fact]
    public void Declares_utf16_as_schtasks_expects()
    {
        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"UTF-16\"?>", AutostartTask.BuildXml("a", "b", "c"));
    }
}
