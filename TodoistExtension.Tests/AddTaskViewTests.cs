using Xunit;

namespace TodoistExtension.Tests;

public class AddTaskViewTests
{
    [Theory]
    [InlineData("")]
    [InlineData(" \t\r\n ")]
    public void Items_Whitespace_ShowsHelpNoAdd(string text)
    {
        var rows = AddTaskView.Items(text, true);
        Assert.Equal(3, rows.Count);
        Assert.All(rows, row => Assert.Equal("help", row.Kind));
        Assert.Contains(rows, row => row.Title.Contains("#My\\ Project", System.StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("")]
    [InlineData("buy cable")]
    public void Items_NoToken_ShowsSettings(string text)
    {
        var row = Assert.Single(AddTaskView.Items(text, false));
        Assert.Equal("settings", row.Kind);
        Assert.Equal("Set your Todoist API token", row.Title);
    }

    [Fact]
    public void Items_Text_ShowsAddWithTrimmedText()
    {
        var row = Assert.Single(AddTaskView.Items("  say \"hi\" 🎉 #My\\ Project p1  ", true));
        Assert.Equal("add", row.Kind);
        Assert.Equal("Add: say \"hi\" 🎉 #My\\ Project p1", row.Title);
    }
}
