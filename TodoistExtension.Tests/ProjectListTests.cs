using System.Linq;
using Xunit;

namespace TodoistExtension.Tests;

public class ProjectListTests
{
    [Fact]
    public void Projects_InboxFirst()
    {
        var projects = new[] { new TodoistProject("b", "Zebra"), new TodoistProject("in", "Localized inbox", true), new TodoistProject("a", "Alpha") };
        Assert.Equal(new[] { "in", "b", "a" }, ProjectList.Order(projects).Select(p => p.Id));
    }
}
