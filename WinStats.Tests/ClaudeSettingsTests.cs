using System.Text.Json.Nodes;

namespace WinStats.Tests;

public class ClaudeSettingsTests
{
    private const string Ours = "C:/Apps/WinStats.exe --claude-statusline";

    [Fact]
    public void Command_uses_forward_slashes_for_git_bash()
    {
        Assert.Equal("C:/Users/me/AppData/Local/Programs/WinStats/WinStats.exe --claude-statusline",
            ClaudeSettings.CommandFor(@"C:\Users\me\AppData\Local\Programs\WinStats\WinStats.exe"));
    }

    [Fact]
    public void Command_quotes_a_path_with_spaces()
    {
        Assert.Equal("\"C:/Program Files/WinStats/WinStats.exe\" --claude-statusline",
            ClaudeSettings.CommandFor(@"C:\Program Files\WinStats\WinStats.exe"));
    }

    [Fact]
    public void Enable_adds_the_status_line_and_keeps_everything_else()
    {
        ClaudeSettings.Edit? edit = ClaudeSettings.Enable("""{ "theme": "dark", "modelSettings": { "a": [1, 2] } }""", Ours);

        Assert.NotNull(edit);
        Assert.Null(edit.PreviousCommand);
        JsonNode root = JsonNode.Parse(edit.Json)!;
        Assert.Equal("dark", (string?)root["theme"]);
        Assert.Equal(2, (int?)root["modelSettings"]!["a"]![1]);
        Assert.Equal("command", (string?)root["statusLine"]!["type"]);
        Assert.Equal(Ours, (string?)root["statusLine"]!["command"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Enable_creates_the_file_content_when_there_is_none(string? json)
    {
        Assert.Equal(Ours, ClaudeSettings.CurrentCommand(ClaudeSettings.Enable(json, Ours)!.Json));
    }

    [Fact]
    public void Enable_remembers_someone_elses_status_line()
    {
        ClaudeSettings.Edit? edit = ClaudeSettings.Enable("""{ "statusLine": { "type": "command", "command": "~/.claude/statusline.sh" } }""", Ours);

        Assert.Equal("~/.claude/statusline.sh", edit!.PreviousCommand);
        Assert.Equal(Ours, ClaudeSettings.CurrentCommand(edit.Json));
    }

    [Fact]
    public void Enable_twice_does_not_remember_itself()
    {
        string once = ClaudeSettings.Enable("{}", Ours)!.Json;
        ClaudeSettings.Edit? twice = ClaudeSettings.Enable(once, "D:/Other/WinStats.exe --claude-statusline");

        Assert.Null(twice!.PreviousCommand);
        Assert.Equal("D:/Other/WinStats.exe --claude-statusline", ClaudeSettings.CurrentCommand(twice.Json));
    }

    [Theory]
    [InlineData("[1, 2]")]
    [InlineData("{ broken")]
    public void A_file_that_is_not_a_json_object_is_left_alone(string json)
    {
        Assert.Null(ClaudeSettings.Enable(json, Ours));
        Assert.Null(ClaudeSettings.Disable(json, null));
    }

    [Fact]
    public void Comments_and_trailing_commas_do_not_stop_the_edit()
    {
        ClaudeSettings.Edit? edit = ClaudeSettings.Enable("{ // note\n \"theme\": \"dark\", }", Ours);
        Assert.Equal(Ours, ClaudeSettings.CurrentCommand(edit!.Json));
    }

    [Fact]
    public void Disable_removes_our_status_line()
    {
        string enabled = ClaudeSettings.Enable("""{ "theme": "dark" }""", Ours)!.Json;

        string disabled = ClaudeSettings.Disable(enabled, null)!.Json;

        Assert.Null(JsonNode.Parse(disabled)!["statusLine"]);
        Assert.Equal("dark", (string?)JsonNode.Parse(disabled)!["theme"]);
    }

    [Fact]
    public void Disable_puts_the_earlier_status_line_back()
    {
        string enabled = ClaudeSettings.Enable("{}", Ours)!.Json;
        Assert.Equal("~/.claude/statusline.sh", ClaudeSettings.CurrentCommand(ClaudeSettings.Disable(enabled, "~/.claude/statusline.sh")!.Json));
    }

    [Fact]
    public void Disable_does_not_touch_a_status_line_the_user_set_meanwhile()
    {
        const string theirs = """{ "statusLine": { "type": "command", "command": "my-own-line" } }""";
        Assert.Equal(theirs, ClaudeSettings.Disable(theirs, null)!.Json);
    }

    [Theory]
    [InlineData("C:/x/WinStats.exe --claude-statusline", true)]
    [InlineData("my-own-line", false)]
    [InlineData(null, false)]
    public void Our_command_is_recognised_by_its_argument(string? command, bool expected)
    {
        Assert.Equal(expected, ClaudeSettings.IsOurs(command));
    }
}
