using System.Text.Json;
using TeklaMcpServer.Api.Drawing;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class ViewShorteningTests
{
    // M.190 front view 2167: five visible stretches along Y, kept gap 5 paper mm at 1:10.
    private static readonly double[][] M190Boxes = [
        [-80.665092, -25.660119, 80.664356, 549.998031],
        [-80.665092, 1775.000558, 80.664356, 2265.000458],
        [-80.665092, 2689.998131, 80.664356, 3049.998031],
        [-80.665092, 3474.999413, 80.664356, 3964.999313],
        [-80.665092, 5189.998131, 80.664356, 5765.659881]
    ];

    private static ViewShortening Read(object capture) =>
        ViewShortening.Read(JsonSerializer.SerializeToElement(new { viewType = "FrontView", shortening = capture }));

    [Fact]
    public void ALineAcrossACutIsGivenToTeklaAsTheDistanceOnTheSheet()
    {
        // The agent's 80 / 80 chain: bolts at y 1980, its model line at y 220 below the cut 550..1775.
        // Tekla draws the line at the first point's drawn place (805) plus the distance it is given
        // (measured, ROADMAP_SHORTENING step 0): the model distance 1760 drew it at -955, below the
        // member. On the sheet the model line 220 is at 220, so Tekla must be given 585.
        var shortening = Read(ViewShortening.Capture(true, false, 50, M190Boxes));
        Assert.Equal(ViewShortening.Captured, shortening.State);
        double[] points = [80, 1980, 0, 0, 1980, 0, -80, 1980, 0];
        var sheet = shortening.ToSheet(points, "0,-1,0", 1760);
        Assert.Equal(585, sheet, 2);
        Assert.Equal(1760, shortening.ToModel(points, "0,-1,0", sheet), 3);
    }

    [Fact]
    public void WithinOneVisibleStretchTheDistanceIsUnchanged()
    {
        // The user's 80 / 80 beside the group: bolts at 1980, line at 1876, both in 1775..2265.
        var shortening = Read(ViewShortening.Capture(true, false, 50, M190Boxes));
        double[] points = [80, 1980, 0, -80, 1980, 0];
        Assert.Equal(104, shortening.ToSheet(points, "0,-1,0", 104), 6);
        // Across the shortened axis (a chain along Y offset in X) nothing is cut.
        double[] along = [-80, 16, 0, -80, 5724, 0];
        Assert.Equal(160, shortening.ToSheet(along, "-1,0,0", 160), 6);
    }

    // A batch of the top chains of the test beam (x 0..1000, y -76..76, end plate to y 170).
    private static (CreateDimensionsBatchResult? Result, Exception? Error, List<double> Writes) TopBatch(object shortening)
    {
        var context = DimensionChainPreviewTests.Context(76, shortening: shortening);
        var keys = context.Query("chain").GetProperty("chainPreview").EnumerateArray()
            .Where(row => row.GetProperty("side").GetString() == "Top")
            .SelectMany(row => row.GetProperty("chains").EnumerateArray())
            .Where(chain => !chain.GetProperty("incomplete").GetBoolean())
            .Select(chain => chain.GetProperty("key").GetString()!).ToArray();
        Assert.NotEmpty(keys);
        var writes = new List<double>();
        var provider = new ViewDimensionContextProvider(() => "drawing-a", (_, _) => context, () => { },
            (_, distance) => { writes.Add(distance); return new() { Created = true, DimensionId = 100 + writes.Count }; },
            readDimensions: _ => new GetDimensionsResult(), validateAttributes: _ => { });
        provider.Get(7);
        try
        {
            return (provider.CreateBatch(new CreateDimensionsBatchRequest { ViewId = 7, ContextId = context.ContextId,
                RuleSet = "steel", Chains = keys.Select(key => new BatchDimensionChain { Preview = key }).ToList() }), null, writes);
        }
        catch (ArgumentException error) { return (null, error, writes); }
    }

    [Fact]
    public void SkewedCutsWriteNothingAndNameTheChains()
    {
        var (result, error, writes) = TopBatch(ViewShortening.Capture(true, true, 50, null));
        Assert.Null(result);
        Assert.Contains("skewed cuts", error!.Message);
        Assert.Empty(writes);
    }

    [Fact]
    public void AnUnreadShorteningWritesAsBeforeAndSaysTheLinesAreNotChecked()
    {
        var (result, error, writes) = TopBatch(ViewShortening.Capture(true, false, 50, null));
        Assert.Null(error);
        Assert.NotEmpty(writes);
        Assert.Contains("not checked", result!.ShorteningWarning);
        var answer = System.Text.Json.JsonSerializer.SerializeToElement(BatchAnswerProjection.Short(result));
        Assert.Contains("not checked", answer.GetProperty("shorteningWarning").GetString());
    }

    [Fact]
    public void ALineThatLandsInACutRefusesTheWholeBatchBeforeAnyWrite()
    {
        // The end plate reaches y 170, so the top row stands at y 250. Visible y -200..200 and
        // 400..500, kept gap 10: the row lies in the cut, beyond its points at y up to 170; on the
        // sheet it would be drawn below them. Nothing is written.
        var (result, error, writes) = TopBatch(ViewShortening.Capture(true, false, 10, new[] {
            new double[] { -50, -200, 1100, 200 }, new double[] { -50, 400, 1100, 500 } }));
        Assert.Null(result);
        Assert.Contains("after the shortening conversion the offset is not valid", error!.Message);
        Assert.Contains("nothing was written", error.Message);
        Assert.Empty(writes);
    }

    [Theory]
    [InlineData(false, false, "off")]
    [InlineData(true, true, "unsupported")]
    public void OnlyACapturedShorteningConverts(bool cut, bool skew, string state)
    {
        var shortening = Read(ViewShortening.Capture(cut, skew, 50, M190Boxes));
        Assert.Equal(state, shortening.State);
        Assert.Null(shortening.Mapper);
        Assert.Equal(1760, shortening.ToSheet([80, 1980, 0, -80, 1980, 0], "0,-1,0", 1760));
    }

    [Fact]
    public void AShortenedViewWithoutItsStretchesIsMissingAndAnOldCaseUnrecordedNeverOff()
    {
        var missing = Read(ViewShortening.Capture(true, false, 50, null));
        Assert.Equal(ViewShortening.Missing, missing.State);
        Assert.Contains("not checked", missing.Warning);
        var old = ViewShortening.Read(JsonSerializer.SerializeToElement(new { viewType = "FrontView" }));
        Assert.Equal(ViewShortening.Unrecorded, old.State);
        Assert.Null(old.Warning);
        Assert.Null(Read(ViewShortening.Capture(false, false, 50, null)).Warning);
    }

    [Fact]
    public void ALineChosenInsideACutGivesAnInvalidSheetOffsetNotATurnedOne()
    {
        // Visible Y 0-50 and 200-340, kept gap 10; a point at y 0 and a line 100 up lands in the cut
        // 50..200: on the sheet it would stand below the point (-40). The value is returned as it
        // is, so the batch can refuse it instead of drawing it on the other side.
        var shortening = Read(ViewShortening.Capture(true, false, 10, new[] {
            new double[] { -10, 0, 10, 50 }, new double[] { -10, 200, 10, 340 } }));
        Assert.Equal(-40, shortening.ToSheet([0, 0, 0, 5, 0, 0], "0,1,0", 100), 6);
    }
}
