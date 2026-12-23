using TeklaMcpServer.Api.Drawing;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class DrawingPropertyFilterParserTests
{
    [Fact]
    public void Parse_DefaultsOperatorToEquals()
    {
        var filters = DrawingPropertyFilterParser.Parse("[{\"property\":\"status\",\"value\":\"UpToDate\"}]");

        var filter = Assert.Single(filters);
        Assert.Equal("status", filter.Property);
        Assert.Equal("equals", filter.Operator);
        Assert.Equal("UpToDate", filter.Value);
    }

    [Fact]
    public void Parse_ReadsOperatorAlias()
    {
        var filters = DrawingPropertyFilterParser.Parse("[{\"property\":\"type\",\"op\":\"contains\",\"value\":\"Part\"}]");

        var filter = Assert.Single(filters);
        Assert.Equal("type", filter.Property);
        Assert.Equal("contains", filter.Operator);
        Assert.Equal("Part", filter.Value);
    }

    [Fact]
    public void Parse_ReadsNonStringValuesWithoutDroppingFilters()
    {
        var filters = DrawingPropertyFilterParser.Parse(
            "[{\"property\":\"type\",\"value\":\"AssemblyDrawing\"},{\"property\":\"sourceModelObjectId\",\"value\":123},{\"property\":\"isLocked\",\"value\":true}]");

        Assert.Equal(3, filters.Count);
        Assert.Equal("123", filters[1].Value);
        Assert.Equal("True", filters[2].Value, ignoreCase: true);
    }

    [Fact]
    public void Parse_ReturnsNothingForMalformedJson()
        => Assert.Empty(DrawingPropertyFilterParser.Parse("[{\"property\":\"type\",\"value\":\"A\"},"));
}
