using System.Text.Json;
using TeklaMcpServer.Api.Drawing;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class DimensionBatchReplaceTests
{
    [Fact]
    public void ReplaceDeletesTheOldDimensionsAndWritesAsOnAnEmptyView()
    {
        var harness = new Harness();
        harness.Place("Top-location");
        var old = harness.Sheet.Groups.SelectMany(group => group.Items).Select(item => item.Id).ToArray();

        var result = harness.Place("Top-location", replace: true);

        Assert.Equal(old, result.ReplacedDimensionIds);
        Assert.Equal("created", Assert.Single(result.Chains).Status);
        Assert.DoesNotContain(harness.Sheet.Groups.SelectMany(group => group.Items), item => old.Contains(item.Id));
    }

    [Fact]
    public void AChainThatFailsItsCheckDeletesNothing()
    {
        var harness = new Harness();
        harness.Place("Top-location");
        var count = harness.Sheet.Groups.Count;

        Assert.ThrowsAny<Exception>(() => harness.Place("No-such-chain", replace: true));

        Assert.Equal(count, harness.Sheet.Groups.Count);
        Assert.Empty(harness.Deleted);
    }

    [Fact]
    public void ADimensionThatCannotBeDeletedStopsBeforeAnyWrite()
    {
        var harness = new Harness { RefuseDelete = true };
        harness.Place("Top-location");
        var writes = harness.Writes;

        var error = Assert.Throws<InvalidOperationException>(() => harness.Place("Top-location", replace: true));

        Assert.Contains("nothing was written", error.Message);
        Assert.Equal(writes, harness.Writes);
    }

    private sealed class Harness
    {
        public ViewDimensionContext Context { get; } = DimensionChainPreviewTests.Context(68);
        public GetDimensionsResult Sheet { get; } = new();
        public List<int> Deleted { get; } = [];
        public int Writes { get; private set; }
        public bool RefuseDelete { get; set; }
        private readonly ViewDimensionContextProvider _provider;

        public Harness()
        {
            _provider = new ViewDimensionContextProvider(() => "drawing-a", (_, _) => Context, () => { }, Write,
                readDimensions: _ => Sheet, validateAttributes: _ => { }, deleteDimensions: Delete);
            _provider.Get(7);
        }

        public CreateDimensionsBatchResult Place(string key, bool replace = false)
        {
            var plan = Context.Query("chain", ruleSet: "steel").GetProperty("previewPlanId").GetString();
            return _provider.CreateBatch(new CreateDimensionsBatchRequest {
                ViewId = 7, ContextId = Context.ContextId, RuleSet = "steel", ChainView = "chain", PreviewPlanId = plan,
                Replace = replace, Chains = [new BatchDimensionChain { Preview = key }]
            });
        }

        private IReadOnlyList<int> Delete(IReadOnlyList<int> ids)
        {
            if (RefuseDelete) return [];
            Deleted.AddRange(ids);
            Sheet.Groups.RemoveAll(group => group.Items.Any(item => ids.Contains(item.Id)));
            return ids;
        }

        private CreateDimensionResult Write(CreateDimensionRequest request, double distance)
        {
            var id = 100 + ++Writes;
            var vector = DimensionCreatePlacementHelper.ResolveDirection(request.Direction);
            var horizontal = Math.Abs(vector.X) < 1e-9;
            var positive = horizontal ? vector.Y > 0 : vector.X > 0;
            var points = Enumerable.Range(0, request.Points.Length / 3).Select(i => new DrawingPointInfo {
                X = request.Points[3 * i], Y = request.Points[3 * i + 1], Order = i
            }).ToList();
            var across = points.Select(point => horizontal ? point.Y : point.X);
            var line = positive ? across.Max() + distance : across.Min() - distance;
            Sheet.Groups.Add(new DimensionGroupInfo {
                ViewId = 7, DimensionType = horizontal ? "Horizontal" : "Vertical",
                TopDirection = horizontal ? (positive ? 1 : -1) : (positive ? -1 : 1),
                Items = [new DimensionItemInfo {
                    Id = id, Distance = distance, PointList = points, TeklaDimensionType = "Relative",
                    ReferenceLine = new DrawingLineInfo { StartX = horizontal ? 0 : line, StartY = horizontal ? line : 0 },
                    LengthList = points.Zip(points.Skip(1), (a, b) => Math.Abs(horizontal ? b.X - a.X : b.Y - a.Y)).ToList()
                }]
            });
            return new CreateDimensionResult { Created = true, DimensionId = id };
        }
    }
}
