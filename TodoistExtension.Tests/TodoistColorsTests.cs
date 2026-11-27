using Xunit;

namespace TodoistExtension.Tests;

public class TodoistColorsTests
{
    [Theory]
    [InlineData("berry_red", "#B8255F")]
    [InlineData("red", "#DC4C3E")]
    [InlineData("orange", "#C77100")]
    [InlineData("yellow", "#B29104")]
    [InlineData("olive_green", "#949C31")]
    [InlineData("lime_green", "#65A33A")]
    [InlineData("green", "#369307")]
    [InlineData("mint_green", "#42A393")]
    [InlineData("teal", "#148FAD")]
    [InlineData("sky_blue", "#319DC0")]
    [InlineData("light_blue", "#6988A4")]
    [InlineData("blue", "#4180FF")]
    [InlineData("grape", "#692EC2")]
    [InlineData("violet", "#CA3FEE")]
    [InlineData("lavender", "#A4698C")]
    [InlineData("magenta", "#E05095")]
    [InlineData("salmon", "#C9766F")]
    [InlineData("charcoal", "#808080")]
    [InlineData("grey", "#999999")]
    [InlineData("taupe", "#8F7A69")]
    [InlineData("unknown", "#999999")]
    [InlineData(null, "#999999")]
    public void KnownColors_MapToHex_UnknownToGrey(string? name, string expected) => Assert.Equal(expected, TodoistColors.Hex(name));
}
