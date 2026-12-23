using System.Globalization;
using TeklaMcpServer.Api.Drawing;
using TeklaMcpServer.Tools;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class BridgeResponseFormattingTests
{
    [Fact]
    public void FormatBridgeResponse_KeepsCyrillicReadable()
    {
        var output = ModelTools.FormatBridgeResponse("{\"mark\":\"\\u0411-1\"}");

        Assert.Contains("Б-1", output);
    }

    [Fact]
    public void FormatBridgeResponse_ReturnsPlainErrorWithoutDetails()
        => Assert.Equal("Error: boom", ModelTools.FormatBridgeResponse("{\"error\":\"boom\"}"));

    [Fact]
    public void FormatBridgeResponse_KeepsErrorDetails()
    {
        var output = ModelTools.FormatBridgeResponse("{\"error\":\"no fit\",\"conflicts\":[{\"viewId\":7}]}");

        Assert.StartsWith("Error: no fit", output);
        Assert.Contains("\"viewId\": 7", output);
    }

    [Fact]
    public void FormatBridgeResponse_OmitsStackTraceOfUnhandledBridgeException()
        => Assert.Equal(
            "Error: boom",
            ModelTools.FormatBridgeResponse("{\"error\":\"boom\",\"type\":\"X\",\"stack\":\"at Y\"}"));

    [Theory]
    [InlineData("{\"error\":null,\"count\":1}")]
    [InlineData("{\"error\":\"\",\"count\":1}")]
    public void FormatBridgeResponse_IgnoresEmptyError(string json)
        => Assert.Contains("\"count\": 1", ModelTools.FormatBridgeResponse(json));

    [Fact]
    public void FormatBridgeResponse_ReportsUnreadablePayload()
    {
        Assert.Equal("Bridge error: not json", ModelTools.FormatBridgeResponse("not json"));
        Assert.Equal("Bridge error: {}", ModelTools.FormatBridgeResponse("{}", root => root.GetProperty("count").ToString()));
    }

    [Fact]
    public void FormatBridgeResponse_UsesEmptyArrayMessage()
        => Assert.Equal("none", ModelTools.FormatBridgeResponse("[]", emptyArrayMessage: "none"));

    [Fact]
    public void NumericArguments_AreParsedIndependentlyOfWindowsLocale()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");

            var mark = DrawingCommandParsers.ParseSetMarkContentRequest("1", "", "", "", "3.5");
            Assert.True(mark.IsValid);
            Assert.Equal(3.5, mark.Request.FontHeight, 6);

            var direction = DimensionCreatePlacementHelper.TryParseVector("0.5,-0.25,0");
            Assert.NotNull(direction);
            Assert.Equal(0.5, direction!.X, 6);
            Assert.Equal(-0.25, direction.Y, 6);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
