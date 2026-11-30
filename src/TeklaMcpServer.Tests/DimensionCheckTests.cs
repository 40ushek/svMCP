using System.Text.Json;
using TeklaMcpServer.Api.Drawing;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class DimensionCheckTests
{
    [Fact]
    public void EmptySheetFailsWithEveryAllowedChainMissing()
    {
        var harness = new Harness();
        var allowed = AllowedKeys(harness.Context);

        var result = harness.Provider.CheckDrawing([(7, "FrontView")]);

        Assert.Equal(DimensionDrawingCheck.Fail, result.Verdict);
        var view = Assert.Single(result.Views);
        Assert.Equal("fail", view.Status);
        Assert.Equal(0, view.Placed);
        Assert.Equal(allowed, view.Missing.Select(item => item.Key).OrderBy(key => key, StringComparer.Ordinal));
        Assert.Equal("FrontView", view.ViewType);
        Assert.Empty(harness.Writes);
    }

    [Fact]
    public void PlacedSelectionPassesAndTheCheckWritesNothing()
    {
        var harness = new Harness();
        var allowed = AllowedKeys(harness.Context);
        var plan = harness.Context.Query("chain,repeats", ruleSet: "steel",
            readSheet: () => Array.Empty<DimensionChainRepeats.Placed>()).GetProperty("previewPlanId").GetString();
        harness.Provider.CreateBatch(new CreateDimensionsBatchRequest {
            ViewId = 7, ContextId = harness.Context.ContextId, RuleSet = "steel", ChainView = "chain", PreviewPlanId = plan,
            Chains = allowed.Select(key => new BatchDimensionChain { Preview = key }).ToList()
        });
        var written = harness.Writes.Count;

        var result = harness.Provider.CheckDrawing([(7, "FrontView")]);

        Assert.Equal(DimensionDrawingCheck.Pass, result.Verdict);
        var view = Assert.Single(result.Views);
        Assert.Equal(allowed.Length, view.Placed);
        // Top repeats Bottom on this view; the overalls across the member are spanned by its location chains.
        Assert.Equal(2, view.Repeats);
        Assert.Equal(2, view.Covered);
        Assert.Empty(view.Missing);
        Assert.Empty(view.Open);
        Assert.Equal(written, harness.Writes.Count);
    }

    [Fact]
    public void OneChainLeftOutIsNamedAsMissing()
    {
        var harness = new Harness();
        var allowed = AllowedKeys(harness.Context);
        Assert.True(allowed.Length > 1);
        var plan = harness.Context.Query("chain,repeats", ruleSet: "steel",
            readSheet: () => Array.Empty<DimensionChainRepeats.Placed>()).GetProperty("previewPlanId").GetString();
        harness.Provider.CreateBatch(new CreateDimensionsBatchRequest {
            ViewId = 7, ContextId = harness.Context.ContextId, RuleSet = "steel", ChainView = "chain", PreviewPlanId = plan,
            Chains = allowed.Skip(1).Select(key => new BatchDimensionChain { Preview = key }).ToList()
        });

        var view = harness.Provider.CheckView(7);

        Assert.Equal("fail", view.Status);
        Assert.Equal(allowed[0], Assert.Single(view.Missing).Key);
        Assert.Equal(allowed.Length - 1, view.Placed);
    }

    [Theory]
    [InlineData("steel", "steel")]
    [InlineData("timber", "panel")]
    public void RuleSetFollowsTheMainPartMaterial(string material, string ruleSet) =>
        Assert.Equal(ruleSet, DimensionDrawingCheck.RuleSetFor(material));

    [Theory]
    [InlineData("concrete")]
    [InlineData("unknown")]
    [InlineData(null)]
    public void MaterialWithoutRulesIsRefusedNotGuessed(string? material) =>
        Assert.Throws<ArgumentException>(() => DimensionDrawingCheck.RuleSetFor(material));

    [Fact]
    public void AnswerNamesTheRuleSetAndTheMaterialItCameFrom()
    {
        var result = new Harness().Provider.CheckDrawing([(7, "FrontView")], "steel", "steel");
        Assert.Equal("steel", result.RuleSet);
        Assert.Equal("steel", result.Material);
    }

    [Fact]
    public void AViewThatCannotBeReadIsAnOpenItemNotAPass()
    {
        var harness = new Harness();
        harness.Drawing = null;

        var result = harness.Provider.CheckDrawing([(7, "FrontView")]);

        Assert.Equal(DimensionDrawingCheck.PassWithOpenItems, result.Verdict);
        var item = Assert.Single(Assert.Single(result.Views).Open);
        Assert.Equal("notChecked", item.Reason);
    }

    // The keys a placement run selects: every chain the model-facing answer allows, repeats marked
    // (an empty sheet: only the same-view repeats apply).
    private static string[] AllowedKeys(ViewDimensionContext context) =>
        DimensionAnswerProjection.Compact(context.Query("chain,repeats", ruleSet: "steel",
                readSheet: () => Array.Empty<DimensionChainRepeats.Placed>())).GetProperty("chainPreview")
            .EnumerateArray().SelectMany(row => row.GetProperty("chains").EnumerateArray())
            .Select(chain => chain.GetProperty("key").GetString()!).OrderBy(key => key, StringComparer.Ordinal).ToArray();

    private sealed class Harness
    {
        public string? Drawing = "drawing-a";
        public ViewDimensionContext Context { get; } = DimensionChainPreviewTests.Context(68);
        public List<(CreateDimensionRequest Request, double Distance)> Writes = [];
        public ViewDimensionContextProvider Provider { get; }
        private readonly GetDimensionsResult _dimensions = new();

        public Harness()
        {
            Provider = new ViewDimensionContextProvider(() => Drawing, (_, _) => Context, () => { }, Write,
                readDimensions: _ => _dimensions, validateAttributes: _ => { });
            Provider.Get(7);
        }

        private CreateDimensionResult Write(CreateDimensionRequest request, double distance)
        {
            Writes.Add((request, distance));
            var id = 100 + Writes.Count;
            // A local chain names its side as a vector, not as a word.
            var vector = DimensionCreatePlacementHelper.ResolveDirection(request.Direction);
            var horizontal = Math.Abs(vector.X) < 1e-9;
            var positive = horizontal ? vector.Y > 0 : vector.X > 0;
            var points = Enumerable.Range(0, request.Points.Length / 3).Select(i => new DrawingPointInfo {
                X = request.Points[3 * i], Y = request.Points[3 * i + 1], Order = i
            }).ToList();
            var across = points.Select(point => horizontal ? point.Y : point.X);
            var line = positive ? across.Max() + distance : across.Min() - distance;
            // The view's own id: a repeat is only ever found against another view.
            _dimensions.Groups.Add(new DimensionGroupInfo {
                ViewId = 7, DimensionType = horizontal ? "Horizontal" : "Vertical",
                TopDirection = horizontal ? (positive ? 1 : -1) : (positive ? -1 : 1),
                Items = [new DimensionItemInfo {
                    Id = id, Distance = distance, PointList = points,
                    TeklaDimensionType = request.DimensionType ?? "Relative",
                    ReferenceLine = new DrawingLineInfo { StartX = horizontal ? 0 : line, StartY = horizontal ? line : 0 },
                    LengthList = points.Zip(points.Skip(1), (a, b) => Math.Abs(horizontal ? b.X - a.X : b.Y - a.Y)).ToList()
                }]
            });
            return new CreateDimensionResult { Created = true, DimensionId = id };
        }
    }
}
