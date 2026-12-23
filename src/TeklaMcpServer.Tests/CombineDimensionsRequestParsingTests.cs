using TeklaMcpServer.Api.Drawing;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class CombineDimensionsRequestParsingTests
{
    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("12,0")]
    public void AnIdThatIsNotPositiveIsRefusedInsteadOfCombiningEverything(string ids) =>
        Assert.False(DrawingCommandParsers.ParseCombineDimensionsRequest(["combine_dimensions", "7", ids]).IsValid);

    [Fact]
    public void PositiveIdsAreKeptAndNoIdsMeanNoFilter()
    {
        Assert.Equal(new[] { 12, 15 }, DrawingCommandParsers.ParseCombineDimensionsRequest(["combine_dimensions", "7", "12,15"]).Request.DimensionIds);
        Assert.Empty(DrawingCommandParsers.ParseCombineDimensionsRequest(["combine_dimensions", "7", ""]).Request.DimensionIds);
    }
}
