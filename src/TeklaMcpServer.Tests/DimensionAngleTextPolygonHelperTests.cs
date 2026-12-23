using TeklaMcpServer.Api.Drawing;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class DimensionAngleTextPolygonHelperTests
{
    [Theory]
    [InlineData("45°", true)]
    [InlineData("45", true)]
    [InlineData("4", false)]
    [InlineData("A-4", false)]
    public void IsExpectedAngleText_RejectsPartialNumbers(string candidate, bool expected)
        => Assert.Equal(expected, DimensionAngleTextPolygonHelper.IsExpectedAngleText(candidate, "45°"));
}
