using System;
using Xunit;

namespace TodoistExtension.Tests;

public class SmokeTests
{
    [Fact]
    public void SortOrderHasThreeValues()
    {
        Assert.Equal(3, Enum.GetValues<SortOrder>().Length);
    }
}
