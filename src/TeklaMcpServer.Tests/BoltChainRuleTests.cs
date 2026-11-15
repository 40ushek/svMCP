using System.Text.Json;
using TeklaMcpServer.Api.Drawing;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class BoltChainRuleTests
{
    [Fact]
    public void AllCreatesThePartChainAndOffersNoSeparateSteps()
    {
        var results = Decide(new BoltChainSettings(), Part(), Steps());
        var part = Assert.Single(results);
        Assert.Equal("bolt-part-10-groups-42-Bottom", part.Key);
        Assert.True(part.Create);
    }

    [Fact]
    public void InternalCreatesTheStepsAndOffersNoPartChain()
    {
        var results = Decide(new BoltChainSettings(mainPartInternal: BoltInternalDimensions.Internal), Part(), Steps());
        var steps = Assert.Single(results);
        Assert.Equal("bolt-42-X-0", steps.Key);
        Assert.True(steps.Create);
    }

    [Fact]
    public void NoneOffersNothingForThatPartRoleOnly()
    {
        var settings = new BoltChainSettings(mainPartInternal: BoltInternalDimensions.None);
        Assert.Empty(Decide(settings, Part(), Steps()));
        var secondary = Assert.Single(Decide(settings, Part(main: false), Steps(main: false)));
        Assert.True(secondary.Create);
    }

    [Fact]
    public void NecessaryIsListedButNotCreated()
    {
        var settings = new BoltChainSettings(secondaryPartInternal: BoltInternalDimensions.Necessary);
        var result = Assert.Single(Decide(settings, Part(main: false), Steps(main: false)));
        Assert.False(result.Create);
        Assert.Contains("Necessary", result.Reason);
    }

    [Theory]
    [InlineData("Plan", "Side")]
    [InlineData("Side", "Plan")]
    public void AClassSwitchedOffIsListedWithItsReason(string projections, string viewClass)
    {
        var result = Assert.Single(Decide(new BoltChainSettings(dimensionedProjections:
                (BoltDimensionedProjections)Enum.Parse(typeof(BoltDimensionedProjections), projections)),
            Part(viewClass: (BoltGroupViewClass)Enum.Parse(typeof(BoltGroupViewClass), viewClass))));
        Assert.False(result.Create);
        Assert.Contains("switched off", result.Reason);
    }

    [Fact]
    public void AnUnconfirmedEdgeRefusesThePartChainAndPlacesNoStepsUnderAll()
    {
        var result = Assert.Single(Decide(new BoltChainSettings(), Part(edges: false), Steps(edges: false)));
        Assert.False(result.Create);
        Assert.Contains("not confirmed", result.Reason);
    }

    [Fact]
    public void ARefusedEdgeChainPlacesNoStepsUnderAll()
    {
        var result = Assert.Single(Decide(new BoltChainSettings(),
            Part(refusal: "axis ray aligns with a contour vertex"), Steps()));
        Assert.Equal("axis ray aligns with a contour vertex", result.Reason);
    }

    [Fact]
    public void AGroupOnSeveralSecondaryPartsGetsAnEdgeChainOnEachAndItsStepsOnce()
    {
        var group = Group(42, 20);
        group.PartToBeBoltedId = 10;
        group.PartToBoltToId = 20;
        group.OtherPartIds = [30];
        var contours = new Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> {
            [10] = Contours()[10], [20] = Contours()[10], [30] = Contours()[10]
        };
        var candidates = BoltChainCandidates.Build(Snapshot(group), [10, 20, 30], [10], contours, (_, _, _) => true, new BoltChainSettings());
        var parts = candidates.Where(c => c.Kind == BoltChainCandidate.PartKind && c.Axis == 0).Select(c => c.PartId).ToArray();
        Assert.Equal(new int?[] { 20, 30 }, parts);
        Assert.Single(candidates, c => c.Kind == BoltChainCandidate.InternalKind && c.Axis == 0);
        Assert.Equal(candidates.Count, candidates.Select(c => c.Key).Distinct().Count());
    }

    [Fact]
    public void OverlappingChainsOfTwoGroupsStandOnSeparateRows()
    {
        var context = DimensionChainPreviewTests.Context(76, bolts: SnapshotOf(Group(42, 20, -40), Sized(Group(43, 300, -40), 20)));
        var bolt = context.Query("chain").GetProperty("chainPreview").EnumerateArray()
            .Single(row => row.GetProperty("side").GetString() == "Bolt").GetProperty("chains").EnumerateArray()
            .Where(chain => chain.GetProperty("direction").GetString() == "0,-1,0" && !chain.GetProperty("incomplete").GetBoolean())
            .ToDictionary(chain => chain.GetProperty("key").GetString()!, chain => chain.GetProperty("distance").GetDouble());
        Assert.Equal(80, bolt["bolt-part-10-groups-42-Bottom"], 6);
        // The second line is at least one gap beyond the first (and off the Bottom side rows, see below).
        Assert.True(bolt["bolt-part-10-groups-43-Bottom"] - bolt["bolt-part-10-groups-42-Bottom"] >= 80 - 1e-9);
    }

    [Theory]
    [InlineData("local")]
    [InlineData("side")]
    public void BoltLinesStayOffLocalLinesAndSideRows(string mode)
    {
        // local: two bolts on the plate 500..510 that has its own Local chain beside it;
        // side: two bolts near the beam end, whose edge chain stands next to the Right rows.
        var group = mode == "local"
            ? new BoltGroupGeometry { ModelId = 42, Shape = "BoltArray", FirstPosition = [505, 40, 0], SecondPosition = [505, 100, 0],
                Axis = [0, 0, 1], PartToBeBoltedId = 16,
                Positions = [new() { Index = 0, Point = [505, 40, 0] }, new() { Index = 1, Point = [505, 100, 0] }] }
            : Group(42, 900, -40);
        var snapshot = ViewBoltGeometrySnapshot.Capture(7, [16, 10], id => new() {
            Success = true, ViewId = 7, PartId = id, BoltGroups = id == group.PartToBeBoltedId ? [group] : []
        }, new DepthBox(-2000, -2000, -2000, 2000, 2000, 2000), point => point, true);
        var context = DimensionChainPreviewTests.Context(76, upperPlate: true, bolts: snapshot);
        var rows = context.Query("chain").GetProperty("chainPreview").EnumerateArray().ToArray();
        var gap = 8 * 10;
        var taken = new List<(double Nx, double Ny, double Line, double From, double To)>();
        foreach (var chain in rows.Where(row => row.GetProperty("side").GetString() is "Local" or "Inclined")
                     .SelectMany(row => row.GetProperty("chains").EnumerateArray()))
            taken.Add(Line(chain));
        var extent = (MinX: -20d, MaxX: 1010d, MinY: -170d, MaxY: 170d);
        foreach (var row in rows.Where(row => row.GetProperty("side").GetString() is "Top" or "Bottom" or "Left" or "Right"))
        {
            var count = row.GetProperty("chains").EnumerateArray().Count(chain => !chain.GetProperty("incomplete").GetBoolean());
            for (var r = 1; r <= count; r++)
                taken.Add(row.GetProperty("side").GetString() switch {
                    "Top" => (0, 1, extent.MaxY + r * gap, double.MinValue, double.MaxValue),
                    "Bottom" => (0, -1, -extent.MinY + r * gap, double.MinValue, double.MaxValue),
                    "Left" => (-1, 0, -extent.MinX + r * gap, double.MinValue, double.MaxValue),
                    _ => (1, 0, extent.MaxX + r * gap, double.MinValue, double.MaxValue)
                });
        }
        var bolts = rows.Single(row => row.GetProperty("side").GetString() == "Bolt").GetProperty("chains").EnumerateArray()
            .Where(chain => !chain.GetProperty("incomplete").GetBoolean()).Select(Line).ToArray();
        Assert.NotEmpty(bolts);
        foreach (var bolt in bolts)
            Assert.DoesNotContain(taken, other => other.Nx == bolt.Nx && other.Ny == bolt.Ny
                && Math.Abs(other.Line - bolt.Line) < gap && other.From <= bolt.To && bolt.From <= other.To);
    }

    private static (double Nx, double Ny, double Line, double From, double To) Line(JsonElement chain)
    {
        var n = chain.GetProperty("direction").GetString()!.Split(',').Select(value =>
            double.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        var points = chain.GetProperty("points").EnumerateArray().Select(p => (X: p[0].GetDouble(), Y: p[1].GetDouble())).ToArray();
        var along = points.Select(p => p.X * -n[1] + p.Y * n[0]).ToArray();
        return (n[0], n[1], points[0].X * n[0] + points[0].Y * n[1] + chain.GetProperty("distance").GetDouble(), along.Min(), along.Max());
    }

    [Fact]
    public void OnASectionAnEdgeTheSectionChainUsesIsConfirmed()
    {
        // Bolts on the end plate -130..130; the section chain locates the plate by both edges.
        var group = new BoltGroupGeometry { ModelId = 42, Shape = "BoltArray", FirstPosition = [-100, 150, 0],
            SecondPosition = [100, 150, 0], Axis = [0, 0, 1], PartToBeBoltedId = 11,
            Positions = [new() { Index = 0, Point = [-100, 150, 0] }, new() { Index = 1, Point = [100, 150, 0] }] };
        var snapshot = ViewBoltGeometrySnapshot.Capture(7, [11], id => new() {
            Success = true, ViewId = 7, PartId = id, BoltGroups = [group]
        }, new DepthBox(-2000, -2000, -2000, 2000, 2000, 2000), point => point, true);
        var answer = DimensionChainPreviewTests.ISectionContext(endPlate: true, bolts: snapshot).Query("chain");
        var bolt = answer.GetProperty("chainPreview").EnumerateArray()
            .Single(row => row.GetProperty("side").GetString() == "Bolt").GetProperty("chains").EnumerateArray().ToArray();
        var edge = bolt.Single(chain => chain.GetProperty("key").GetString() == "bolt-part-11-groups-42-Top");
        Assert.False(edge.GetProperty("incomplete").GetBoolean(), answer.GetRawText());
        Assert.Equal(new[] { 30d, 200d, 30d }, edge.GetProperty("segments").EnumerateArray().Select(v => v.GetDouble()));
        Assert.DoesNotContain(bolt, chain => chain.GetProperty("key").GetString() == "bolt-42-X-0");
    }

    [Fact]
    public void OnASectionAnEdgeNoPartChainUsesGivesNoBoltDimension()
    {
        var group = Group(42, 20, -40);
        var candidates = BoltChainCandidates.Build(Snapshot(group), [10], [10], Contours(),
            (partId, axis, points) => false, new BoltChainSettings());
        Assert.All(candidates.Where(c => c.Kind != BoltChainCandidate.GroupKind), c => Assert.False(c.EdgeConfirmed));
        var results = new BoltChainRule(new BoltChainSettings()).Evaluate(candidates);
        Assert.DoesNotContain(results, r => r.PolicyRefusal == null);
        Assert.Contains(results, r => r.Candidate.Key.StartsWith("bolt-part-10-groups-42-"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SectionEdgeDecisionDoesNotDependOnAnswerDetailOrQueryOrder(bool detailedFirst)
    {
        // The compact section omits the web thickness points; the underlying profile still checks them.
        var group = Group(42, -2, 0);
        group.SecondPosition = [2, 0, 0];
        group.Positions[1].Point = [2, 0, 0];
        var context = DimensionChainPreviewTests.ISectionContext(bolts: SnapshotOf(group));
        var questions = detailedFirst ? new[] { "chainDetails", "chain" } : new[] { "chain", "chainDetails" };
        foreach (var question in questions)
        {
            var chain = BoltChain(context.Query(question), "bolt-part-10-groups-42-Top");
            Assert.False(chain.GetProperty("incomplete").GetBoolean());
            Assert.Equal(new[] { 8d, 4d, 8d }, chain.GetProperty("segments").EnumerateArray().Select(value => value.GetDouble()));
        }
    }

    [Fact]
    public void SectionEdgesOfAnotherPartCannotConfirmAnInsetPlate()
    {
        // The plate and the main profile both span -80..80, but the plate is located by the
        // profile and contributes no X-edge supports of its own to the section's chains.
        var group = Group(42, -40, 0);
        group.PartToBeBoltedId = 15;
        group.SecondPosition = [40, 0, 0];
        group.Positions[1].Point = [40, 0, 0];
        var context = DimensionChainPreviewTests.ISectionContext(insetPlateDepth: -100, bolts: SnapshotOf(group));
        foreach (var question in new[] { "chain", "chainDetails" })
        {
            var chain = BoltChain(context.Query(question), "bolt-part-15-groups-42-Top");
            Assert.True(chain.GetProperty("incomplete").GetBoolean());
            Assert.Equal("no part edge is confirmed on this view", chain.GetProperty("incompleteReason").GetString());
        }
    }

    [Fact]
    public void ASlantedEdgeAtTheBoltGivesWayToTheCornerOfTheFacingEdge()
    {
        // A fin plate: top edge -20..130 at y 296, right edge square at x 130, slanted edge down to
        // the tip at (-130, 130). Two bolts one above the other at x 90.
        var group = new BoltGroupGeometry { ModelId = 42, Shape = "BoltArray", FirstPosition = [90, 171, 0],
            SecondPosition = [90, 261, 0], Axis = [0, 0, 1], PartToBeBoltedId = 11,
            Positions = [new() { Index = 0, Point = [90, 171, 0] }, new() { Index = 1, Point = [90, 261, 0] }] };
        var contours = new Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> {
            [11] = [new OutlineTreeNodeResult { Polygon = [[-130, 130], [130, 130], [130, 296], [-20, 296]] }]
        };
        var snapshot = ViewBoltGeometrySnapshot.Capture(7, [11], id => new() {
            Success = true, ViewId = 7, PartId = id, BoltGroups = [group]
        }, new DepthBox(-1000, -1000, -1000, 1000, 1000, 1000), point => point, true).Answer;
        var candidates = BoltChainCandidates.Build(snapshot, [11], [10], contours, (_, _, _) => true, new BoltChainSettings());
        var top = candidates.Single(c => c.Key == "bolt-part-11-groups-42-Top");
        Assert.Null(top.BuiltRefusal);
        Assert.Equal(new[] { 110d, 40d }, top.Segments);
        Assert.Equal(new[] { -20d, 296d }, new[] { top.Points[0].X, top.Points[0].Y });

        // An end the view does not confirm is dropped: bolts - edge.
        var oneEnd = BoltChainCandidates.Build(snapshot, [11], [10], contours,
            (_, _, end) => end[0] > 0, new BoltChainSettings()).Single(c => c.Key == "bolt-part-11-groups-42-Top");
        Assert.Equal(new[] { 40d }, oneEnd.Segments);
    }

    [Fact]
    public void OnASectionASecondaryPartStandingOutOfTheMainPartIsLocatedFromTheMainPart()
    {
        // M.116 section: a channel (web on the right, x 34..40) and a fin plate inside it whose
        // tongue, y -80..-20, runs out of the channel to x -160 with two bolts at x -140 and -90.
        var group = new BoltGroupGeometry { ModelId = 42, Shape = "BoltArray", FirstPosition = [-140, -50, 0],
            SecondPosition = [-90, -50, 0], Axis = [0, 0, 1], PartToBeBoltedId = 11,
            Positions = [new() { Index = 0, Point = [-140, -50, 0] }, new() { Index = 1, Point = [-90, -50, 0] }] };
        var contours = new Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> {
            [10] = [new OutlineTreeNodeResult { Polygon = [[-40, -100], [40, -100], [40, 100], [-40, 100], [-40, 89], [34, 89], [34, -89], [-40, -89]] }],
            [11] = [new OutlineTreeNodeResult { Polygon = [[-40, -88], [21, -88], [34, -75], [34, 76], [21, 88], [-40, 88],
                [-40, -20], [-160, -20], [-160, -80], [-40, -80]] }]
        };
        var snapshot = ViewBoltGeometrySnapshot.Capture(7, [10, 11], id => new() {
            Success = true, ViewId = 7, PartId = id, BoltGroups = id == 11 ? [group] : []
        }, new DepthBox(-1000, -1000, -1000, 1000, 1000, 1000), point => point, true).Answer;

        // No position chain runs on a section; Position bolts to: Main part still locates the plate's
        // bolts from the channel: the chain ends on the web's outer face, not on the plate's edge.
        var candidates = BoltChainCandidates.Build(snapshot, [10, 11], [10], contours, (_, _, _) => true, new BoltChainSettings(),
            section: true);
        var own = candidates.Single(c => c.Key == "bolt-part-11-groups-42-Bottom");
        Assert.Equal(new[] { 20d, 50d, 124d }, own.Segments);
        var fromMain = candidates.Single(c => c.Key == own.OverMainPartChain);
        Assert.Equal("bolt-part-10-groups-42-Bottom", fromMain.Key);
        Assert.True(fromMain.MainPart);
        Assert.Null(fromMain.BuiltRefusal);
        Assert.Equal(new[] { 20d, 50d, 130d }, fromMain.Segments);
        Assert.Equal(new[] { -160d, 40d }, new[] { fromMain.Points[0].X, fromMain.Points[fromMain.Points.Count - 1].X });
        // Across the tongue the bolts stand within the channel's height: located from its flanges,
        // 50 / 150 between the flanges' outer faces (the sum its height), instead of the plate's 30 / 30.
        var ownAcross = candidates.Single(c => c.Key == "bolt-part-11-groups-42-Left");
        Assert.Equal(new[] { 30d, 30d }, ownAcross.Segments);
        var across = candidates.Single(c => c.Key == ownAcross.OverMainPartChain);
        Assert.Equal("bolt-part-10-groups-42-Left", across.Key);
        Assert.Equal(new[] { 50d, 150d }, across.Segments);
        Assert.Equal(new[] { -100d, 100d }, new[] { across.Points[0].Y, across.Points[across.Points.Count - 1].Y });

        // Selection places the chain from the main part and leaves the plate's own one out.
        var decisions = BoltChainSelectionPlanner.Select(new BoltChainRule(new BoltChainSettings()).Evaluate(candidates), null, _ => false);
        Assert.True(decisions.Single(d => d.Candidate.Key == fromMain.Key).Create);
        Assert.False(decisions.Single(d => d.Candidate.Key == own.Key).Create);
        Assert.True(decisions.Single(d => d.Candidate.Key == across.Key).Create);
        Assert.False(decisions.Single(d => d.Candidate.Key == ownAcross.Key).Create);

        // Position bolts to: None keeps the plate's own chain alone.
        var none = BoltChainCandidates.Build(snapshot, [10, 11], [10], contours, (_, _, _) => true,
            new BoltChainSettings(positionBoltsTo: BoltPositionTo.None), section: true);
        Assert.DoesNotContain(none, c => c.Key == "bolt-part-10-groups-42-Bottom");
        Assert.Null(none.Single(c => c.Key == "bolt-part-11-groups-42-Bottom").OverMainPartChain);
        Assert.Null(none.Single(c => c.Key == "bolt-part-11-groups-42-Left").OverMainPartChain);
    }

    [Fact]
    public void AChainFromTheMainPartKeepsItsEndsOnTheMainPartWhenTheLineMovesBesideTheBolts()
    {
        // The main part 0..100 x 0..100; a secondary part 0..100 x -100..300 reaching far past its
        // bolts at y 150 on both sides, so the line would move beside them and take the ends along
        // the secondary part's edges to y 150, off the main part.
        var group = new BoltGroupGeometry { ModelId = 42, Shape = "BoltArray", FirstPosition = [30, 150, 0],
            SecondPosition = [70, 150, 0], Axis = [0, 0, 1], PartToBeBoltedId = 11,
            Positions = [new() { Index = 0, Point = [30, 150, 0] }, new() { Index = 1, Point = [70, 150, 0] }] };
        var contours = new Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> {
            [10] = [new OutlineTreeNodeResult { Polygon = [[0, 0], [100, 0], [100, 100], [0, 100]] }],
            [11] = [new OutlineTreeNodeResult { Polygon = [[0, -100], [100, -100], [100, 300], [0, 300]] }]
        };
        var snapshot = ViewBoltGeometrySnapshot.Capture(7, [10, 11], id => new() {
            Success = true, ViewId = 7, PartId = id, BoltGroups = id == 11 ? [group] : []
        }, new DepthBox(-1000, -1000, -1000, 1000, 1000, 1000), point => point, true).Answer;
        var candidates = BoltChainCandidates.Build(snapshot, [10, 11], [10], contours, (_, _, _) => true,
            new BoltChainSettings(), lineGap: 80, section: true);
        var fromMain = candidates.Where(c => c.MainPart && c.Kind == BoltChainCandidate.PartKind && c.Axis == 0).ToArray();
        Assert.NotEmpty(fromMain);
        foreach (var chain in fromMain)
            foreach (var end in new[] { chain.Points[0], chain.Points[chain.Points.Count - 1] })
            {
                Assert.InRange(end.X, 0, 100);
                Assert.InRange(end.Y, 0, 100);
            }
    }

    [Theory]
    [InlineData("outside", "outside")]
    [InlineData("split", "different outer contours")]
    [InlineData("rows", "outside")]
    public void BoltsMustStandInsideOneContourWhateverEndsAreFound(string mode, string reason)
    {
        // outside: a part 0..260 and a bolt at x -20; split: two contours 0..100 and 200..300, one bolt
        // on each; rows: a part 0..100 x 0..100 with bolts at x 20, 80 and y 10, 20, 110 - the row at
        // y 110 lies outside, and merging the projection must not hide it on either axis.
        var (xs, ys) = mode switch {
            "outside" => (new[] { -20d, 80 }, new[] { 50d }),
            "split" => (new[] { 20d, 280 }, new[] { 50d }),
            _ => (new[] { 20d, 80 }, new[] { 10d, 20, 110 })
        };
        var positions = ys.SelectMany(y => xs.Select(x => new[] { x, y, 0d }))
            .Select((point, index) => new BoltPointGeometry { Index = index, Point = point }).ToList();
        var group = new BoltGroupGeometry { ModelId = 42, Shape = "BoltArray", FirstPosition = positions[0].Point.ToArray(),
            SecondPosition = positions[1].Point.ToArray(), Axis = [0, 0, 1], PartToBeBoltedId = 10, Positions = positions };
        IReadOnlyList<OutlineTreeNodeResult> outline = mode switch {
            "outside" => [new OutlineTreeNodeResult { Polygon = [[0, 0], [260, 0], [260, 100], [0, 100]] }],
            "split" => [new OutlineTreeNodeResult { Polygon = [[0, 0], [100, 0], [100, 100], [0, 100]] },
                new OutlineTreeNodeResult { Polygon = [[200, 0], [300, 0], [300, 100], [200, 100]] }],
            _ => [new OutlineTreeNodeResult { Polygon = [[0, 0], [100, 0], [100, 100], [0, 100]] }]
        };
        var candidates = BoltChainCandidates.Build(Snapshot(group), [10], [10],
            new Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> { [10] = outline }, (_, _, _) => true, new BoltChainSettings());
        var chains = candidates.Where(c => c.Kind == BoltChainCandidate.PartKind).ToArray();
        Assert.Equal(2, chains.Length);
        Assert.All(chains, chain => {
            Assert.Contains(reason, chain.BuiltRefusal);
            Assert.Empty(chain.Points);
        });
    }

    [Fact]
    public void TheEdgeCornerComesFromTheContourTheBoltsStandIn()
    {
        // Bolts in the contour 0..100; a neighbour contour -10..-0.05 runs from y -200 to 200, within
        // the tolerance of the edge x 0. The corner must be (0, 100) of the bolts' own contour.
        var group = new BoltGroupGeometry { ModelId = 42, Shape = "BoltArray", FirstPosition = [20, 50, 0],
            SecondPosition = [80, 50, 0], Axis = [0, 0, 1], PartToBeBoltedId = 10,
            Positions = [new() { Index = 0, Point = [20, 50, 0] }, new() { Index = 1, Point = [80, 50, 0] }] };
        IReadOnlyList<OutlineTreeNodeResult> outline = [
            new OutlineTreeNodeResult { Polygon = [[0, 0], [100, 0], [100, 100], [0, 100]] },
            new OutlineTreeNodeResult { Polygon = [[-10, -200], [-0.05, -200], [-0.05, 200], [-10, 200]] }];
        var candidates = BoltChainCandidates.Build(Snapshot(group), [10], [10],
            new Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> { [10] = outline }, (_, _, _) => true,
            new BoltChainSettings(), new DimensionCoordinateSettings(0.1));
        var top = candidates.Single(c => c.Kind == BoltChainCandidate.PartKind && c.Axis == 0);
        Assert.Null(top.BuiltRefusal);
        Assert.Equal(new[] { 0d, 100d }, new[] { top.Points[0].X, top.Points[0].Y });
        Assert.Equal(new[] { 100d, 100d }, new[] { top.Points[top.Points.Count - 1].X, top.Points[top.Points.Count - 1].Y });
    }

    [Fact]
    public void AVertexAtTheBoltsHeightDoesNotLendTheFacingCorner()
    {
        // A plate 100 x 100 with both top corners cut from (0, 80) and (100, 80); bolts at the height
        // where the cuts start. The edge search ends ambiguous, not on a slanted edge: the ends of the
        // top edge (x 20 and 80) must not be taken, they would give 10 - 40 - 10.
        var group = Group(42, 30, 80);
        group.SecondPosition = [70, 80, 0];
        group.Positions = [new() { Index = 0, Point = [30, 80, 0] }, new() { Index = 1, Point = [70, 80, 0] }];
        IReadOnlyList<OutlineTreeNodeResult> outline = [new OutlineTreeNodeResult {
            Polygon = [[0, 0], [100, 0], [100, 80], [80, 100], [20, 100], [0, 80]] }];
        var top = BoltChainCandidates.Build(Snapshot(group), [10], [10],
            new Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> { [10] = outline }, (_, _, _) => true, new BoltChainSettings())
            .Single(c => c.Key == "bolt-part-10-groups-42-Top");
        Assert.Empty(top.Points);
        Assert.Contains("no part edge is confirmed", top.BuiltRefusal);
        Assert.Contains("aligns with a contour vertex", top.BuiltRefusal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.000001)]
    [InlineData(-0.000001)]
    [InlineData(100)]
    [InlineData(100.000001)]
    public void ASideGroupOnThePartFaceIsMeasuredAlongThatEdgeWhicheverSideRoundingFalls(double y)
    {
        // Seen from the side the centers lie in the face of the part, drawn as its edge y 0 or y 100.
        var group = Group(42, 20, y);
        group.Axis = [0, 1, 0];
        IReadOnlyList<OutlineTreeNodeResult> outline = [new OutlineTreeNodeResult { Polygon = [[0, 0], [100, 0], [100, 100], [0, 100]] }];
        var chain = BoltChainCandidates.Build(Snapshot(group), [10], [10],
            new Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> { [10] = outline }, (_, _, _) => true, new BoltChainSettings())
            .Single(c => c.Kind == BoltChainCandidate.PartKind);
        Assert.Null(chain.BuiltRefusal);
        Assert.Equal(new[] { 20d, 60d, 20d }, chain.Segments);
        Assert.Equal(new[] { 0d, 20, 80, 100 }, chain.Points.Select(point => point.X));
    }

    [Fact]
    public void ASideGroupWithCentersOnBothSidesOfTheEdgeLineIsMeasuredAlongIt()
    {
        // Tolerance 0.1; centers 0.09 below and 0.09 above the edge y 0: each lies on the edge,
        // though they stand 0.18 apart from one another.
        var group = Group(42, 20, -0.09);
        group.Axis = [0, 1, 0];
        group.Positions = [new() { Index = 0, Point = [20, -0.09, 0] }, new() { Index = 1, Point = [80, -0.09, 0] },
            new() { Index = 2, Point = [20, 0.09, 40] }, new() { Index = 3, Point = [80, 0.09, 40] }];
        IReadOnlyList<OutlineTreeNodeResult> outline = [new OutlineTreeNodeResult { Polygon = [[0, 0], [100, 0], [100, 100], [0, 100]] }];
        var chain = BoltChainCandidates.Build(Snapshot(group), [10], [10],
            new Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> { [10] = outline }, (_, _, _) => true,
            new BoltChainSettings(), new DimensionCoordinateSettings(0.1))
            .Single(c => c.Kind == BoltChainCandidate.PartKind);
        Assert.Null(chain.BuiltRefusal);
        Assert.Equal(new[] { 20d, 60d, 20d }, chain.Segments);
        Assert.Equal(new[] { 0d, 0d }, new[] { chain.Points[0].X, chain.Points[0].Y });
        Assert.Equal(new[] { 100d, 0d }, new[] { chain.Points[3].X, chain.Points[3].Y });
    }

    [Fact]
    public void ASideGroupOnANearlyLevelEdgeIsJudgedByItsDistanceToThatEdge()
    {
        // Tolerance 0.1; the edge runs (0, 0)..(100, 0.09). Both centers lie within 0.1 of the
        // segment, though 0.125 from a level line through the middle of it.
        var group = Group(42, 10, -0.08);
        group.Axis = [0, 1, 0];
        group.SecondPosition = [20, -0.08, 0];
        group.Positions = [new() { Index = 0, Point = [10, -0.08, 0] }, new() { Index = 1, Point = [20, -0.08, 0] }];
        IReadOnlyList<OutlineTreeNodeResult> outline = [new OutlineTreeNodeResult { Polygon = [[0, 0], [100, 0.09], [100, 100], [0, 100]] }];
        var chain = BoltChainCandidates.Build(Snapshot(group), [10], [10],
            new Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> { [10] = outline }, (_, _, _) => true,
            new BoltChainSettings(), new DimensionCoordinateSettings(0.1))
            .Single(c => c.Kind == BoltChainCandidate.PartKind);
        Assert.Null(chain.BuiltRefusal);
        Assert.Equal(new[] { 10d, 10d, 80d }, chain.Segments);
        Assert.Equal(new[] { 0d, 0d }, new[] { chain.Points[0].X, chain.Points[0].Y });
        Assert.Equal(new[] { 100d, 0.09 }, new[] { chain.Points[3].X, chain.Points[3].Y });
    }

    [Fact]
    public void APlanGroupOnThePartEdgeIsRefused()
    {
        IReadOnlyList<OutlineTreeNodeResult> outline = [new OutlineTreeNodeResult { Polygon = [[0, 0], [100, 0], [100, 100], [0, 100]] }];
        var chains = BoltChainCandidates.Build(Snapshot(Group(42, 20, 0.000001)), [10], [10],
            new Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> { [10] = outline }, (_, _, _) => true, new BoltChainSettings())
            .Where(c => c.Kind == BoltChainCandidate.PartKind).ToArray();
        Assert.Equal(2, chains.Length);
        Assert.All(chains, chain => {
            Assert.Contains("lies on the projected part edge", chain.BuiltRefusal);
            Assert.Empty(chain.Points);
        });
    }

    [Fact]
    public void TwoGroupsInTheSameHolesOfOnePartAreDimensionedOnce()
    {
        // Bolts and a hole group in the same two holes of part 10: one chain per side, not two.
        var bolts = Group(21, 20, 50);
        var holes = Group(22, 20, 50);
        holes.PartToBoltToId = 10;
        var candidates = BoltChainCandidates.Build(Snapshot(bolts, holes), [10], [10],
            new Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> { [10] = [new OutlineTreeNodeResult {
                Polygon = [[0, 0], [100, 0], [100, 100], [0, 100]] }] }, (_, _, _) => true, new BoltChainSettings());
        Assert.DoesNotContain(candidates, c => c.GroupId == 22 && c.Kind != BoltChainCandidate.GroupKind);
        Assert.Contains("as bolt group 21", candidates.Single(c => c.GroupId == 22).BuiltRefusal);
        Assert.Contains(candidates, c => c.GroupId == 21 && c.Kind == BoltChainCandidate.PartKind && c.BuiltRefusal == null);
    }

    private static JsonElement BoltChain(JsonElement answer, string key) => answer.GetProperty("chainPreview").EnumerateArray()
        .Single(row => row.GetProperty("side").GetString() == "Bolt").GetProperty("chains").EnumerateArray()
        .Single(chain => chain.GetProperty("key").GetString() == key);

    [Fact]
    public void AnIncompleteReadOfNoGroupAtAllStillShowsTheBoltRow()
    {
        var snapshot = ViewBoltGeometrySnapshot.Capture(7, [10], id =>
            new() { ViewId = 7, PartId = id, Error = "read failed" },
            new DepthBox(-1000, -1000, -1000, 1000, 1000, 1000), point => point, true);
        var row = DimensionChainPreviewTests.Context(76, bolts: snapshot).Query("chain").GetProperty("chainPreview")
            .EnumerateArray().Single(item => item.GetProperty("side").GetString() == "Bolt");
        Assert.Contains("unread parts 10", row.GetProperty("readIncomplete").GetString());
        Assert.Empty(row.GetProperty("chains").EnumerateArray());
    }

    [Fact]
    public void AnIncompleteBoltReadCreatesNoBoltChainAndSaysWhy()
    {
        var snapshot = ViewBoltGeometrySnapshot.Capture(7, [10, 11], id => id == 11
            ? new() { ViewId = 7, PartId = 11, Error = "read failed" }
            : new() { Success = true, ViewId = 7, PartId = id, BoltGroups = [Group(42, 20, -40)] },
            new DepthBox(-1000, -1000, -1000, 1000, 1000, 1000), point => point, true);
        var context = DimensionChainPreviewTests.Context(76, bolts: snapshot);
        var row = context.Query("chain").GetProperty("chainPreview").EnumerateArray()
            .Single(item => item.GetProperty("side").GetString() == "Bolt");
        Assert.Contains("unread parts 11", row.GetProperty("readIncomplete").GetString());
        Assert.All(row.GetProperty("chains").EnumerateArray(), chain => {
            Assert.True(chain.GetProperty("incomplete").GetBoolean());
            Assert.Contains("read incompletely", chain.GetProperty("incompleteReason").GetString());
        });
        var writes = new List<CreateDimensionRequest>();
        Assert.Throws<ArgumentException>(() => Provider(context, writes).CreateBatch(new CreateDimensionsBatchRequest {
            ViewId = 7, ContextId = context.ContextId, RuleSet = "steel",
            Chains = [new() { Preview = "bolt-part-10-groups-42-Bottom" }]
        }));
        Assert.Empty(writes);
    }

    [Fact]
    public void ARefusedGroupIsAlwaysListed()
    {
        var group = new BoltChainCandidate("bolt-42", BoltChainCandidate.GroupKind, 42, 10, true, BoltGroupViewClass.Skewed,
            0, [], [], "bolt group is skewed to the view; no chain is built for it yet", true, new DimensionDirection(0, -1), 0, BoltChainSources.Empty);
        var result = Assert.Single(Decide(new BoltChainSettings(), group));
        Assert.False(result.Create);
        Assert.Contains("skewed", result.Reason);
    }

    [Fact]
    public void BuiltChainsFromTwoGroupsOnOnePartStaySeparateAndKeepTheirKeys()
    {
        // Different bolts: the groups are not merged.
        var snapshot = Snapshot(Group(21, 20), Sized(Group(22, 120), 20));
        var forward = Keys(BoltChainCandidates.Build(snapshot, [10], [10], Contours(), (_, _, _) => true, new BoltChainSettings()));
        var reversed = Keys(BoltChainCandidates.Build(Snapshot(Sized(Group(22, 120), 20), Group(21, 20)), [10], [10], Contours(), (_, _, _) => true, new BoltChainSettings()));
        Assert.Equal(forward, reversed);
        Assert.Contains("bolt-part-10-groups-21-Bottom", forward);
        Assert.Contains("bolt-part-10-groups-22-Bottom", forward);
        var candidates = BoltChainCandidates.Build(snapshot, [10], [10], Contours(), (_, _, _) => true, new BoltChainSettings());
        var first = candidates.Single(c => c.Key == "bolt-part-10-groups-21-Bottom");
        // Edge - two bolts of group 21 - edge: no bolt of group 22 and no span between the groups.
        Assert.Equal(new[] { 20d, 60d, 180d }, first.Segments);
        // The first point is the edge corner nearest the line, so the line stands one gap from it.
        Assert.Equal(0, first.BaseOffset, 6);
        Assert.Equal(new[] { 0d, 0d }, new[] { first.Points[0].X, first.Points[0].Y });
    }

    [Fact]
    public void ASideGroupIsMeasuredOnlyAcrossItsBoltAxis()
    {
        var group = Group(42, 20);
        group.Axis = [0, 1, 0];
        group.SecondPosition = [20, 10, 40];
        group.Positions = [new() { Index = 0, Point = [20, 10, 0] }, new() { Index = 1, Point = [20, 10, 40] },
            new() { Index = 2, Point = [80, 10, 0] }, new() { Index = 3, Point = [80, 10, 40] }];
        var candidates = BoltChainCandidates.Build(Snapshot(group), [10], [10], Contours(), (_, _, _) => false, new BoltChainSettings());
        Assert.All(candidates, candidate => Assert.Equal(0, candidate.Axis));
        var steps = candidates.Single(c => c.Kind == BoltChainCandidate.InternalKind);
        Assert.Equal(new[] { 60d }, steps.Segments);
        Assert.All(candidates, candidate => Assert.Equal(BoltGroupViewClass.Side, candidate.ViewClass));
    }

    [Fact]
    public void ContextOffersABoltRowAndTheBatchWritesItsChain()
    {
        var context = DimensionChainPreviewTests.Context(76, bolts: SnapshotOf(Group(42, 20, -40)));
        var rows = context.Query("chain").GetProperty("chainPreview").EnumerateArray().ToArray();
        var bolt = rows.Single(row => row.GetProperty("side").GetString() == "Bolt").GetProperty("chains").EnumerateArray().ToArray();
        var part = bolt.Single(chain => chain.GetProperty("key").GetString() == "bolt-part-10-groups-42-Bottom");
        Assert.False(part.GetProperty("incomplete").GetBoolean());
        Assert.Equal("bolt", part.GetProperty("kind").GetString());
        Assert.Equal("Plan", part.GetProperty("viewClass").GetString());
        // The beam runs 0..1000 at y -76..76; the bolts at y -40 stand nearer its bottom edge.
        Assert.Equal(new[] { 20d, 60d, 920d }, part.GetProperty("segments").EnumerateArray().Select(v => v.GetDouble()));
        Assert.Equal("0,-1,0", part.GetProperty("direction").GetString());
        // The edge points stand at the corners of the beam bottom edge (y -76): the line one gap below.
        Assert.Equal(8 * 10, part.GetProperty("distance").GetDouble(), 6);
        Assert.Equal(-76, part.GetProperty("points")[0][1].GetDouble(), 6);

        // The line stands past the outline, so it takes the side's first row: one gap below the beam.
        var writes = new List<(CreateDimensionRequest Request, double Distance)>();
        var provider = new ViewDimensionContextProvider(() => "drawing-a", (_, _) => context, () => { },
            (request, distance) => { writes.Add((request, distance)); return new() { Created = true, DimensionId = 101 }; },
            readDimensions: _ => new GetDimensionsResult(), validateAttributes: _ => { });
        provider.Get(7);
        provider.CreateBatch(new CreateDimensionsBatchRequest {
            ViewId = 7, ContextId = context.ContextId, RuleSet = "steel",
            Chains = [new() { Preview = "bolt-part-10-groups-42-Bottom" }]
        });
        var write = Assert.Single(writes);
        Assert.Equal(12, write.Request.Points.Length);
        Assert.Equal(80, write.Distance, 6);
    }

    [Fact]
    public void TheBatchStacksASidesChainsByPointsNearestFirstWithTheOverallOutermost()
    {
        // Whatever order the keys come in, the chain with the most points stands nearest the part,
        // coarser ones further out, the overall outermost (user, 2026-11-14, M.116). The end plate
        // reaches up, not down, so the bolt line stands past the outline and takes a row too.
        var context = DimensionChainPreviewTests.Context(76, midEnd: true, bolts: SnapshotOf(Group(42, 20, -40)));
        var bottom = context.Query("chain").GetProperty("chainPreview").EnumerateArray()
            .Where(row => row.GetProperty("side").GetString() is "Bottom" or "Bolt")
            .SelectMany(row => row.GetProperty("chains").EnumerateArray())
            .Where(chain => !chain.GetProperty("incomplete").GetBoolean()
                && chain.GetProperty("direction").GetString() is "0,-1,0" or "horizontal-down")
            .Select(chain => (Key: chain.GetProperty("key").GetString()!,
                Overall: chain.TryGetProperty("kind", out var kind) && kind.GetString() == "overall"))
            .ToArray();
        Assert.Contains(bottom, chain => chain.Overall);
        Assert.Contains(bottom, chain => chain.Key == "bolt-part-10-groups-42-Bottom");
        var writes = new List<(CreateDimensionRequest Request, double Distance)>();
        var provider = new ViewDimensionContextProvider(() => "drawing-a", (_, _) => context, () => { },
            (request, distance) => { writes.Add((request, distance)); return new() { Created = true, DimensionId = 100 + writes.Count }; },
            readDimensions: _ => new GetDimensionsResult(), validateAttributes: _ => { });
        provider.Get(7);
        // The overall first and the bolt chain last: the request order is the wrong one on purpose.
        var keys = bottom.OrderBy(chain => chain.Overall ? 0 : 1).ThenBy(chain => chain.Key.StartsWith("bolt") ? 1 : 0)
            .Select(chain => chain.Key).ToArray();
        provider.CreateBatch(new CreateDimensionsBatchRequest {
            ViewId = 7, ContextId = context.ContextId, RuleSet = "steel",
            Chains = keys.Select(key => new BatchDimensionChain { Preview = key }).ToList()
        });
        Assert.Equal(keys.Length, writes.Count);
        Assert.True(keys.Length >= 3);
        // A bottom line stands at the first point's y less the distance: higher is nearer the part.
        var lines = writes.Zip(keys, (write, key) => (Key: key, Points: write.Request.Points.Length / 3,
            Overall: bottom.Single(chain => chain.Key == key).Overall, Line: write.Request.Points[1] - write.Distance)).ToArray();
        foreach (var a in lines)
            foreach (var b in lines)
            {
                if (a.Overall && !b.Overall) Assert.True(a.Line < b.Line, $"{a.Key} must stand outside {b.Key}");
                if (!a.Overall && !b.Overall && a.Points > b.Points)
                    Assert.True(a.Line > b.Line, $"{a.Key} ({a.Points} points) must stand nearer than {b.Key} ({b.Points})");
            }
    }

    [Fact]
    public void ARepeatedBatchRetainsTheChainsItMovedIntoRowsInsteadOfWritingThemAgain()
    {
        // The first batch moves the bolt chain from its planned line into its row; a repeated batch
        // must find it there, not write it again on the planned line.
        var context = DimensionChainPreviewTests.Context(76, midEnd: true, bolts: SnapshotOf(Group(42, 20, -40)));
        var keys = BottomKeys(context);
        var writes = new List<(CreateDimensionRequest Request, double Distance)>();
        var sheet = new GetDimensionsResult();
        var provider = new ViewDimensionContextProvider(() => "drawing-a", (_, _) => context, () => { },
            (request, distance) => { writes.Add((request, distance)); return new() { Created = true, DimensionId = 100 + writes.Count }; },
            readDimensions: _ => sheet, validateAttributes: _ => { });
        provider.Get(7);
        CreateDimensionsBatchRequest Batch() => new() { ViewId = 7, ContextId = context.ContextId, RuleSet = "steel",
            Chains = keys.Select(key => new BatchDimensionChain { Preview = key }).ToList() };
        provider.CreateBatch(Batch());
        Assert.Equal(keys.Length, writes.Count);
        sheet = new GetDimensionsResult { Groups = writes.Select((write, index) => new DimensionGroupInfo {
            DimensionType = "Horizontal", TopDirection = -1,
            Items = [new DimensionItemInfo {
                Id = 100 + index + 1, DimensionType = "Horizontal", Distance = write.Distance,
                ReferenceLine = new DrawingLineInfo { StartY = write.Request.Points[1] - write.Distance, EndY = write.Request.Points[1] - write.Distance },
                PointList = Enumerable.Range(0, write.Request.Points.Length / 3).Select(i => new DrawingPointInfo {
                    X = write.Request.Points[3 * i], Y = write.Request.Points[3 * i + 1], Order = i }).ToList(),
                LengthList = [Math.Abs(write.Request.Points[3] - write.Request.Points[0])]
            }]
        }).ToList() };
        var again = provider.CreateBatch(Batch());
        Assert.Equal(keys.Length, writes.Count);
        Assert.All(again.Chains, chain => Assert.Equal("retained", chain.Status));
    }

    [Theory]
    [InlineData("0,-1,0", -76d, 80d)]
    [InlineData("0,1,0", 76d, 80d)]
    public void ARowIsMeasuredFromTheFirstPointWrittenNotTheNearestAlongTheChain(string direction, double firstAcross, double expected)
    {
        // A position chain of a member drawn the other way starts at its far end (x 1000) on the
        // beam's edge; its next point, a bolt at x 20, stands at y -40 and is the one the outline
        // placement measures from. The line at y -156 (or 156 on top) must be offset from the first point.
        var chain = new BatchDimensionChain { Direction = direction, ResolvedPoints = [1000, firstAcross, 0, 20, -40, 0] };
        var line = direction == "0,-1,0" ? -156d : 156d;
        var placement = new TeklaMcpServer.Api.Drawing.Dimensions.DimensionPlacementCalculation(8, 80, 10, -40, line, Math.Abs(line - -40));
        Assert.Equal(expected, ViewDimensionContextProvider.FromFirstPoint(placement, chain), 6);
    }

    private static string[] BottomKeys(ViewDimensionContext context) => context.Query("chain").GetProperty("chainPreview").EnumerateArray()
        .Where(row => row.GetProperty("side").GetString() is "Bottom" or "Bolt")
        .SelectMany(row => row.GetProperty("chains").EnumerateArray())
        .Where(chain => !chain.GetProperty("incomplete").GetBoolean()
            && chain.GetProperty("direction").GetString() is "0,-1,0" or "horizontal-down"
            && (!chain.TryGetProperty("viewClass", out var viewClass) || viewClass.GetString() == "Plan"))
        .Select(chain => chain.GetProperty("key").GetString()!).ToArray();

    [Fact]
    public void RowOrderPutsMorePointsNearerAndTheOverallOutermostKeepingTiesInOrder()
    {
        var chains = new[] { (Points: 2, Overall: true), (Points: 3, Overall: false), (Points: 8, Overall: false), (Points: 3, Overall: false) };
        Assert.Equal(new[] { 2, 1, 3, 0 }, DimensionRowOrder.Order(chains, chain => chain.Points, chain => chain.Overall));
    }

    [Fact]
    public void ARefusedBoltKeyRejectsTheWholeBatchBeforeAnyWrite()
    {
        var skewed = Group(43, 200, -40);
        skewed.Axis = [0, Math.Sin(Math.PI / 6), Math.Cos(Math.PI / 6)];
        var context = DimensionChainPreviewTests.Context(76, bolts: SnapshotOf(Group(42, 20, -40), skewed));
        var refused = context.Query("chain").GetProperty("chainPreview").EnumerateArray()
            .Single(row => row.GetProperty("side").GetString() == "Bolt").GetProperty("chains").EnumerateArray()
            .Single(chain => chain.GetProperty("key").GetString() == "bolt-43");
        Assert.True(refused.GetProperty("incomplete").GetBoolean());
        Assert.Contains("skewed", refused.GetProperty("incompleteReason").GetString());

        var writes = new List<CreateDimensionRequest>();
        var provider = Provider(context, writes);
        var error = Assert.Throws<ArgumentException>(() => provider.CreateBatch(new CreateDimensionsBatchRequest {
            ViewId = 7, ContextId = context.ContextId, RuleSet = "steel",
            Chains = [new() { Preview = "bolt-part-10-groups-42-Bottom" }, new() { Preview = "bolt-43" }]
        }));
        Assert.Contains("not to be created", error.Message);
        Assert.Empty(writes);
    }

    [Fact]
    public void ARepeatWithPointIdsRejectsTheWholeBatchBeforeAnyWrite()
    {
        // Top-overall is a repeat of Bottom-overall here; its row is already given to the bolt line.
        var group = new BoltGroupGeometry { ModelId = 42, Shape = "BoltArray", FirstPosition = [-15, 100, 0],
            SecondPosition = [-5, 100, 0], Axis = [0, 0, 1], PartToBeBoltedId = 11,
            Positions = [new() { Index = 0, Point = [-15, 100, 0] }, new() { Index = 1, Point = [-5, 100, 0] }] };
        var context = DimensionChainPreviewTests.Context(76, bolts: SnapshotOf(group));
        context.Query("chain,repeats", readSheet: () => []);
        var writes = new List<CreateDimensionRequest>();
        var provider = Provider(context, writes);
        var error = Assert.Throws<ArgumentException>(() => provider.CreateBatch(new CreateDimensionsBatchRequest {
            ViewId = 7, ContextId = context.ContextId, RuleSet = "steel",
            Chains = [new() { Preview = "bolt-part-11-groups-42-Top" }, new() { Preview = "Top-overall" }]
        }));
        Assert.Contains("not to be created", error.Message);
        Assert.Contains("Bottom-overall", error.Message);
        Assert.Empty(writes);
    }

    private static ViewDimensionContextProvider Provider(ViewDimensionContext context, List<CreateDimensionRequest> writes)
    {
        var provider = new ViewDimensionContextProvider(() => "drawing-a", (_, _) => context, () => { },
            (request, _) => { writes.Add(request); return new() { Created = true, DimensionId = 101 }; },
            readDimensions: _ => new GetDimensionsResult(), validateAttributes: _ => { });
        provider.Get(7);
        return provider;
    }

    private static (string Key, bool Create, string? Reason)[] Decide(BoltChainSettings settings, params BoltChainCandidate[] candidates) =>
        new BoltChainRule(settings).Evaluate(candidates)
            .Select(result => (result.Candidate.Key, result.PolicyRefusal == null, result.PolicyRefusal)).ToArray();

    private static BoltChainCandidate Part(bool main = true, BoltGroupViewClass viewClass = BoltGroupViewClass.Plan,
        bool edges = true, string? refusal = null) =>
        new("bolt-part-10-groups-42-Bottom", BoltChainCandidate.PartKind, 42, 10, main, viewClass, 0,
            Points(4), [10, 60, 10], refusal, edges, new DimensionDirection(0, -1), 20, BoltChainSources.Empty);

    private static BoltChainCandidate Steps(bool main = true, bool edges = true, int points = 2, string? refusal = null,
        string key = "bolt-42-X-0") =>
        new(key, BoltChainCandidate.InternalKind, 42, 10, main, BoltGroupViewClass.Plan, 0,
            Points(points), [60], refusal, edges, new DimensionDirection(0, -1), 20, BoltChainSources.Empty);

    private static DimensionRulePoint[] Points(int count) => Enumerable.Range(0, count)
        .Select(i => new DimensionRulePoint("p" + i, i * 10, 0, [])).ToArray();

    [Fact]
    public void GroupsWithTheSameHoleOnOnePartShareOneChain()
    {
        // 40 apart along the part: within one line offset (80), so they share the cross chain too.
        var snapshot = Snapshot(Group(21, 20), Group(22, 120));
        var candidates = BoltChainCandidates.Build(snapshot, [10], [10], Contours(), (_, _, _) => true, new BoltChainSettings(),
            lineGap: 80);
        var chain = candidates.Single(c => c.Key == "bolt-part-10-groups-21-22-Bottom");
        Assert.Null(chain.BuiltRefusal);
        Assert.Equal(new[] { 20d, 60d, 40d, 60d, 80d }, chain.Segments);
        Assert.DoesNotContain(candidates, c => c.Kind == BoltChainCandidate.PartKind && c.GroupId == 22);
        Assert.Equal(new[] { 21, 22 }, JsonSerializer.SerializeToElement(BoltChainPreviewProjection.Holes(chain.Holes)).EnumerateArray()
            .Select(hole => hole.GetProperty("boltGroupId").GetInt32()));
    }

    [Theory]
    [InlineData("Separate", 2)]
    [InlineData("SameHole", 2)]
    [InlineData("SameBoltSize", 1)]
    public void TheMergeSettingDecidesWhichGroupsShareAChain(string merge, int bottomChains)
    {
        // Same bolt size, different holes (tolerance 2 and 3).
        var wide = Group(22, 120);
        wide.HoleTolerance = 3;
        var tight = Group(21, 20);
        tight.HoleTolerance = 2;
        var candidates = BoltChainCandidates.Build(Snapshot(tight, wide), [10], [10], Contours(), (_, _, _) => true,
            new BoltChainSettings(groupMerge: Enum.Parse<BoltGroupMerge>(merge)));
        Assert.Equal(bottomChains, candidates.Count(c => c.Kind == BoltChainCandidate.PartKind && c.Key.EndsWith("-Bottom")));
    }

    [Theory]
    [InlineData(20)]
    [InlineData(120)]
    public void AGroupOutsideTheViewDepthNeitherSuppressesNorJoinsAnAdmittedOne(double admittedX)
    {
        // Group 21 stands beyond the depth box; group 22 is admitted, in the same holes or elsewhere.
        var outside = Group(21, 20);
        outside.Positions.ForEach(position => position.Point[2] = 5000);
        var candidates = BoltChainCandidates.Build(Snapshot(outside, Group(22, admittedX)), [10], [10], Contours(),
            (_, _, _) => true, new BoltChainSettings());
        var admitted = candidates.Single(c => c.Key == "bolt-part-10-groups-22-Bottom");
        Assert.Null(admitted.BuiltRefusal);
        Assert.DoesNotContain(candidates, c => c.Key.Contains("groups-21-22"));
    }

    [Fact]
    public void SideGroupsInTheSameXyButMeasuredAlongDifferentAxesAreNotTwins()
    {
        var alongX = Group(21, 20, 50);
        alongX.Axis = [1, 0, 0];
        var alongY = Group(22, 20, 50);
        alongY.Axis = [0, 1, 0];
        var candidates = BoltChainCandidates.Build(Snapshot(alongX, alongY), [10], [10], Contours(),
            (_, _, _) => true, new BoltChainSettings());
        Assert.DoesNotContain(candidates, c => c.BuiltRefusal?.Contains("same projected bolt positions") == true);
        Assert.Contains(candidates, c => c.GroupId == 21 && c.Kind == BoltChainCandidate.PartKind && c.Axis == 1);
        Assert.Contains(candidates, c => c.GroupId == 22 && c.Kind == BoltChainCandidate.PartKind && c.Axis == 0);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void ASlotCountsOnlyInThePartsWhoseHoleFlagIsOn(bool slotInPart10, int bottomChains)
    {
        // Group 22 carries a slot of 30; it acts on part 10 only when its hole flag is on there.
        var slotted = Group(22, 120);
        slotted.SlottedHoleY = 30;
        slotted.PartHoles = [new() { PartId = 10, Special = slotInPart10, HoleType = slotInPart10 ? "HOLE_TYPE_SLOTTED" : "Plain",
            SlottedHoleY = slotInPart10 ? 30 : 0 }];
        var plain = Group(21, 20);
        plain.PartHoles = [new() { PartId = 10, Special = false, HoleType = "Plain" }];
        var candidates = BoltChainCandidates.Build(Snapshot(plain, slotted), [10], [10], Contours(), (_, _, _) => true,
            new BoltChainSettings());
        Assert.Equal(bottomChains, candidates.Count(c => c.Kind == BoltChainCandidate.PartKind && c.Key.EndsWith("-Bottom")));
    }

    [Fact]
    public void GroupsMergeAcrossOnlyWithTheSameSpacing()
    {
        // Three pairs across the part at x 40, 120 and 200: rows at y 120/220, 120/220 and 125/215.
        // Along X they stand one beside the other: one chain. Across, the third spacing differs.
        // 80 apart along X, within one line offset (80): close enough to share a cross chain.
        BoltGroupGeometry Pair(int id, double x, double low, double high) => new() {
            ModelId = id, Shape = "BoltArray", FirstPosition = [x, low, 0], SecondPosition = [x, high, 0],
            Axis = [0, 0, 1], PartToBeBoltedId = 10,
            Positions = [new() { Index = 0, Point = [x, low, 0] }, new() { Index = 1, Point = [x, high, 0] }] };
        var candidates = BoltChainCandidates.Build(Snapshot(Pair(21, 40, 120, 220), Pair(22, 120, 120, 220), Pair(23, 200, 125, 215)),
            [10], [10], Contours(), (_, _, _) => true, new BoltChainSettings(), lineGap: 80);
        var keys = candidates.Where(c => c.Kind == BoltChainCandidate.PartKind).Select(c => c.Key).ToArray();
        Assert.Contains(keys, key => key.StartsWith("bolt-part-10-groups-21-22-23-") && (key.EndsWith("-Bottom") || key.EndsWith("-Top")));
        Assert.Contains(keys, key => key.StartsWith("bolt-part-10-groups-21-22-") && !key.Contains("-23-") && (key.EndsWith("-Left") || key.EndsWith("-Right")));
        Assert.Contains(keys, key => key.StartsWith("bolt-part-10-groups-23-") && (key.EndsWith("-Left") || key.EndsWith("-Right")));
    }

    [Theory]
    // M.298: equal groups at the two ends of a beam, 600 apart: each keeps its own cross chain,
    // beside it; a dimension far from its bolts reads as if they had none.
    [InlineData(null, 2)]
    // A combine distance as long as the beam merges them again, as Tekla's Min distance would.
    [InlineData(1000d, 1)]
    public void EqualGroupsFarApartKeepACrossChainEach(double? combineMinDistance, int crossChains)
    {
        BoltGroupGeometry Column(int id, double x) => new() { ModelId = id, Shape = "BoltArray",
            FirstPosition = [x, -40, 0], SecondPosition = [x, 40, 0], Axis = [0, 0, 1], PartToBeBoltedId = 10,
            Positions = [new() { Index = 0, Point = [x, -40, 0] }, new() { Index = 1, Point = [x, 40, 0] }] };
        var contours = new Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> {
            [10] = [new OutlineTreeNodeResult { Polygon = [[0, -100], [700, -100], [700, 100], [0, 100]] }] };
        var cross = BoltChainCandidates.Build(Snapshot(Column(21, 40), Column(22, 660)), [10], [10], contours, (_, _, _) => true,
                new BoltChainSettings(combineMinDistance: combineMinDistance), lineGap: 80)
            .Where(c => c.Kind == BoltChainCandidate.PartKind && c.Axis == 1).ToArray();
        Assert.Equal(crossChains, cross.Length);
        Assert.All(cross, c => Assert.Equal(new[] { 60d, 80, 60 }, c.Segments));
        if (crossChains == 2)
        {
            // Each on the end of its own group, with no offset past other parts.
            Assert.Contains(cross, c => c.GroupId == 21 && c.Key.EndsWith("-Left") && c.BaseOffset == 0);
            Assert.Contains(cross, c => c.GroupId == 22 && c.Key.EndsWith("-Right") && c.BaseOffset == 0);
        }
    }

    [Fact]
    public void ACrossChainOfAGroupInTheMiddleOfTheBeamStandsBesideTheGroup()
    {
        // M.298: a column of two bolts at x 440 of a beam 0..900 (y -100..100). Both ends are far
        // from it, so the line stands one gap past the column, not past the beam end; the edge
        // points move across to the column, on the flange edges running past it.
        var group = new BoltGroupGeometry { ModelId = 42, Shape = "BoltArray", FirstPosition = [440, -40, 0],
            SecondPosition = [440, 40, 0], Axis = [0, 0, 1], PartToBeBoltedId = 10,
            Positions = [new() { Index = 0, Point = [440, -40, 0] }, new() { Index = 1, Point = [440, 40, 0] }] };
        var contours = new Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> {
            [10] = [new OutlineTreeNodeResult { Polygon = [[0, -100], [900, -100], [900, 100], [0, 100]] }] };
        var cross = Assert.Single(BoltChainCandidates.Build(Snapshot(group), [10], [10], contours, (_, _, _) => true,
            new BoltChainSettings(), lineGap: 80), c => c.Kind == BoltChainCandidate.PartKind && c.Axis == 1);
        Assert.Null(cross.BuiltRefusal);
        Assert.Equal(new[] { 60d, 80, 60 }, cross.Segments);
        Assert.All(cross.Points, point => Assert.Equal(440, point.X, 6));
        Assert.Equal(0, cross.BaseOffset, 6);
    }

    private static BoltChainCandidate CrossBesideColumn(params (double X0, double X1)[] plates) =>
        CrossBesideColumn(plates.Select(plate => (plate.X0, plate.X1, -110d, 110d)).ToArray());

    private static BoltChainCandidate CrossBesideColumn(params (double X0, double X1, double Y0, double Y1)[] plates)
    {
        // A column of two bolts at x 440 of a beam 0..900 (y -100..100), plates beside it.
        var group = new BoltGroupGeometry { ModelId = 42, Shape = "BoltArray", FirstPosition = [440, -40, 0],
            SecondPosition = [440, 40, 0], Axis = [0, 0, 1], PartToBeBoltedId = 10,
            Positions = [new() { Index = 0, Point = [440, -40, 0] }, new() { Index = 1, Point = [440, 40, 0] }] };
        var contours = new Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> {
            [10] = [new OutlineTreeNodeResult { Polygon = [[0, -100], [900, -100], [900, 100], [0, 100]] }] };
        foreach (var (plate, index) in plates.Select((plate, index) => (plate, index)))
            contours[11 + index] = [new OutlineTreeNodeResult { Polygon = [[plate.X0, plate.Y0], [plate.X1, plate.Y0], [plate.X1, plate.Y1], [plate.X0, plate.Y1]] }];
        return Assert.Single(BoltChainCandidates.Build(Snapshot(group), [10], [10], contours, (_, _, _) => true,
            new BoltChainSettings(), lineGap: 80), c => c.Kind == BoltChainCandidate.PartKind && c.Axis == 1);
    }

    // Where the line stands: one gap past the bound the offset leads to.
    private static double CrossLine(BoltChainCandidate cross) =>
        cross.Points[0].X + (cross.Key.EndsWith("-Right") ? 1 : -1) * (cross.BaseOffset + 80);

    [Theory]
    // A plate standing 70 left of the column (x 350..370) is in the way of the line beside the
    // group on the left; on the right nothing is: the chain goes right, beside the column.
    [InlineData(350, 370, "Right")]
    // The mirror: the plate on the right, the chain on the left.
    [InlineData(510, 530, "Left")]
    public void ALineBesideTheGroupClearsAPlateStandingNextToIt(double plateX0, double plateX1, string side)
    {
        var cross = CrossBesideColumn((plateX0, plateX1));
        Assert.EndsWith("-" + side, cross.Key);
        Assert.Equal(side == "Right" ? 520 : 360, CrossLine(cross), 6);
    }

    [Theory]
    // A plate reaching over the column, along a part of the chain only (y 60..110): the line
    // beside the group would cross it at x 360; it stands past the plate instead.
    [InlineData(300, 600)]
    [InlineData(280, 580)]
    public void ALineBesideTheGroupClearsAPlateReachingOverTheGroup(double plateX0, double plateX1)
    {
        var line = CrossLine(CrossBesideColumn((plateX0, plateX1, 60d, 110d)));
        Assert.True(line < plateX0 || line > plateX1, $"line at {line} crosses the plate {plateX0}..{plateX1}");
    }

    [Fact]
    public void ALineBesideTheGroupBetweenTwoPlatesNeverLiesOnEither()
    {
        var line = CrossLine(CrossBesideColumn((350, 370), (500, 530)));
        Assert.False(line >= 350 && line <= 370 || line >= 500 && line <= 530, $"line at {line} lies on a plate");
    }

    // A beam 0..900 (y -100..100) and a plate P11 on it (x 260..335, y -95..95); a column of two
    // bolts at x 300 in the beam and one in the plate, on the very same points (M.298).
    private static ViewDimensionContext BoltsOverBolts(double[]? viewFrame, double shift = 0)
    {
        BoltGroupGeometry Column(int id, int part, double x) => new() { ModelId = id, Shape = "BoltArray",
            FirstPosition = [x, -40, 0], SecondPosition = [x, 40, 0], Axis = [0, 0, 1], PartToBeBoltedId = part,
            Positions = [new() { Index = 0, Point = [x, -40, 0] }, new() { Index = 1, Point = [x, 40, 0] }] };
        var bolts = ViewBoltGeometrySnapshot.Capture(7, [10, 11], id => new() { Success = true, ViewId = 7, PartId = id,
                BoltGroups = id == 10 ? [Column(42, 10, 300)] : [Column(43, 11, 300 + shift)] },
            new DepthBox(-1000, -1000, -1000, 1000, 1000, 1000), point => point, true);
        return DimensionChainPreviewTests.Framed("FrontView", bolts, viewFrame,
            DimensionChainPreviewTests.Solid(10, 0, 900, -100, 100), DimensionChainPreviewTests.Solid(11, 260, 335, -95, 95));
    }

    // The keys of the created cross chains (along view Y) per part, and the reasons of the others.
    private static (int[] Created, string[] Reasons) Cross(ViewDimensionContext context, BoltChainSettings settings)
    {
        var chains = context.BoltChains(boltSettings: settings).Select(chain => JsonSerializer.SerializeToElement(chain.Project()))
            .Where(chain => chain.GetProperty("chainKind").GetString() == "part"
                && (chain.GetProperty("key").GetString()!.EndsWith("-Left") || chain.GetProperty("key").GetString()!.EndsWith("-Right")))
            .ToArray();
        return (chains.Where(chain => !chain.GetProperty("incomplete").GetBoolean()).Select(chain => chain.GetProperty("partId").GetInt32()).ToArray(),
            chains.Where(chain => chain.GetProperty("incomplete").GetBoolean())
                .Select(chain => chain.GetProperty("incompleteReason").GetString() ?? "").ToArray());
    }

    [Fact]
    public void BoltsOfAPlateOverTheBeamsBoltsAreDimensionedFromTheBeamOnly()
    {
        var (created, reasons) = Cross(BoltsOverBolts(null), new BoltChainSettings());
        Assert.Equal(new[] { 10 }, created);
        Assert.Contains(reasons, reason => reason.Contains("dimensioned from the main part by bolt-part-10-"));
    }

    [Fact]
    public void BoltsOfAPlateStillGetTheirChainWhenTheBeamTakesNone()
    {
        var (created, _) = Cross(BoltsOverBolts(null), new BoltChainSettings(mainPartInternal: BoltInternalDimensions.None));
        Assert.Equal(new[] { 11 }, created);
    }

    [Fact]
    public void BoltsOfAPlateStillGetTheirChainWhenTheBeamChainLeavesTheViewFrame()
    {
        // The frame ends at y +-97: the beam edges (+-100) lie outside it, the plate edges (+-95) inside.
        var (created, reasons) = Cross(BoltsOverBolts([-50, -97, 950, 97]), new BoltChainSettings());
        Assert.Equal(new[] { 11 }, created);
        Assert.Contains(reasons, reason => reason.Contains("outside the view frame"));
    }

    [Fact]
    public void NothingIsCreatedWhenBothChainsAreRefused()
    {
        // The frame ends at y +-90: both chains have edge points outside it.
        var (created, reasons) = Cross(BoltsOverBolts([-50, -90, 950, 90]), new BoltChainSettings());
        Assert.Empty(created);
        Assert.DoesNotContain(reasons, reason => reason.Contains("dimensioned from the main part"));
    }

    [Fact]
    public void BoltsOfAPlateOffTheBeamsBoltsAreDimensionedBoth()
    {
        var (created, _) = Cross(BoltsOverBolts(null, shift: 20), new BoltChainSettings());
        Assert.Equal(new[] { 10, 11 }, created.OrderBy(id => id));
    }

    // A beam 0..900 (y -100..100) drawn from x 0 (or from x 900 when reversed), columns of two bolts
    // (y -40, 40) in the beam at x 40, 300 and 860, a plate P11 on it (x 480..560, y -95..95) with
    // its own column at x 520 joining it to a member outside the assembly (M.298, the plate at 1220).
    private static ViewDimensionContext PositionBeam(double[]? viewFrame = null, bool reversed = false,
        (double, double)[]? beamOutline = null, double startX = 0, bool edgelessPlate = false, string viewType = "FrontView",
        double halfHeight = 100, double plateColumn = 520)
    {
        BoltGroupGeometry Column(int id, int part, double x) => new() { ModelId = id, Shape = "BoltArray",
            FirstPosition = [x, -40, 0], SecondPosition = [x, 40, 0], Axis = [0, 0, 1], PartToBeBoltedId = part,
            Positions = [new() { Index = 0, Point = [x, -40, 0] }, new() { Index = 1, Point = [x, 40, 0] }] };
        var bolts = ViewBoltGeometrySnapshot.Capture(7, [10, 11], id => new() { Success = true, ViewId = 7, PartId = id,
                BoltGroups = id == 10 ? [Column(41, 10, 40), Column(42, 10, 300), Column(43, 10, 860)] : [Column(44, 11, plateColumn)] },
            new DepthBox(-1000, -1000, -1000, 1000, 1000, 1000), point => point, true);
        var beam = beamOutline == null ? DimensionChainPreviewTests.Solid(10, 0, 900, -halfHeight, halfHeight)
            : DimensionChainPreviewTests.Poly(10, beamOutline);
        beam.StartPoint = reversed ? [900, 0, 0] : [startX, 0, 0];
        beam.EndPoint = reversed ? [startX, 0, 0] : [900, 0, 0];
        var plate = edgelessPlate
            ? DimensionChainPreviewTests.Poly(11, (480, -95), (560, -95), (560, -60), (520, 95), (480, -60))
            : DimensionChainPreviewTests.Solid(11, plateColumn - 40, plateColumn + 40, -95, 95);
        return DimensionChainPreviewTests.Framed(viewType, bolts, viewFrame, beam, plate);
    }

    private static JsonElement[] BoltRowOf(ViewDimensionContext context, BoltChainSettings? settings = null) =>
        context.BoltChains(boltSettings: settings ?? new BoltChainSettings())
            .Select(chain => JsonSerializer.SerializeToElement(chain.Project())).ToArray();

    private static JsonElement PositionChain(JsonElement[] row) =>
        Assert.Single(row, chain => chain.GetProperty("chainKind").GetString() == BoltChainCandidate.PositionKind);

    private static double[] Numbers(JsonElement chain, string name) =>
        chain.GetProperty(name).EnumerateArray().Select(value => value.GetDouble()).ToArray();

    // The chains along the beam (X) that are created.
    private static string[] CreatedAlong(JsonElement[] row) => row.Where(chain => !chain.GetProperty("incomplete").GetBoolean()
            && chain.GetProperty("chainKind").GetString() == BoltChainCandidate.PartKind
            && (chain.GetProperty("key").GetString()!.EndsWith("-Top") || chain.GetProperty("key").GetString()!.EndsWith("-Bottom")))
        .Select(chain => chain.GetProperty("key").GetString()!).ToArray();

    [Fact]
    public void ARefusedPositionChainLeavesTodaysChainsInPlace()
    {
        // The frame ends at x 10: the datum at x 0 lies outside it, every bolt inside.
        var row = BoltRowOf(PositionBeam(viewFrame: [10, -200, 1000, 200]));
        var position = PositionChain(row);
        Assert.True(position.GetProperty("incomplete").GetBoolean());
        Assert.Contains("outside the view frame", position.GetProperty("incompleteReason").GetString());
        Assert.NotEmpty(CreatedAlong(row));
        Assert.DoesNotContain(row, chain => chain.GetProperty("incompleteReason").GetString()?.Contains("given by bolt-position") == true);
    }

    [Fact]
    public void APositionChainRunsFromTheBeamStartThroughEveryColumn()
    {
        var row = BoltRowOf(PositionBeam());
        var position = PositionChain(row);
        Assert.False(position.GetProperty("incomplete").GetBoolean());
        // Datum 0, then the columns 40, 300, 520 (the plate's), 860, closed on the far end at 900.
        Assert.Equal(new[] { 40d, 260, 220, 340, 40 }, Numbers(position, "segments"));
        // The chains along the beam it holds are given by it; the cross chains stay.
        Assert.Empty(CreatedAlong(row));
        Assert.Contains(row, chain => chain.GetProperty("incompleteReason").GetString()?.Contains("given by bolt-position-") == true);
        Assert.Contains(row, chain => !chain.GetProperty("incomplete").GetBoolean()
            && chain.GetProperty("chainKind").GetString() == BoltChainCandidate.PartKind
            && chain.GetProperty("key").GetString()!.EndsWith("-Left"));
    }

    [Fact]
    public void NoneAndByPartGiveTodaysChains()
    {
        var context = PositionBeam();
        var today = BoltRowOf(context, new BoltChainSettings(positionBoltsTo: BoltPositionTo.None,
            secondaryPart: BoltSecondaryPartPosition.ByPart));
        Assert.DoesNotContain(today, chain => chain.GetProperty("chainKind").GetString() == BoltChainCandidate.PositionKind);
        Assert.NotEmpty(CreatedAlong(today));
        // ByPart keeps the plate's column out of the chain, the beam's stay.
        var byPart = PositionChain(BoltRowOf(context, new BoltChainSettings(secondaryPart: BoltSecondaryPartPosition.ByPart)));
        Assert.Equal(new[] { 40d, 260, 560, 40 }, Numbers(byPart, "segments"));
    }

    [Fact]
    public void AMemberDrawnTheOtherWayStartsAtTheSameEnd()
    {
        // Drawn from x 900: the chain runs from the beam's start at x 900 back to its end at x 0.
        var position = PositionChain(BoltRowOf(PositionBeam(reversed: true)));
        Assert.Equal(new[] { 40d, 340, 220, 260, 40 }, Numbers(position, "segments"));
        Assert.Equal(900, position.GetProperty("points")[0][0].GetDouble(), 6);
    }

    [Fact]
    public void TheDatumLiesOnTheBeamEndNotOnItsAxisStart()
    {
        // The axis starts 10 before the beam's end contour (an offset reference line, M.298): the
        // chain still starts on the end contour at x 0.
        var position = PositionChain(BoltRowOf(PositionBeam(startX: -10)));
        Assert.Equal(new[] { 40d, 260, 220, 340, 40 }, Numbers(position, "segments"));
    }

    [Fact]
    public void AnUnsquareStartEndRefusesThePositionChainAndKeepsTodaysChains()
    {
        // The start end is raked: no square end edge to measure from.
        var row = BoltRowOf(PositionBeam(beamOutline: [(0, -100), (900, -100), (900, 100), (20, 100)]));
        var position = PositionChain(row);
        Assert.Contains("not square", position.GetProperty("incompleteReason").GetString());
        Assert.NotEmpty(CreatedAlong(row));
    }

    [Fact]
    public void AnUnsquareFarEndLeavesTheChainOpenAndSaysSo()
    {
        // The far end is raked: the chain is created, open at its last column, with a remark.
        var position = PositionChain(BoltRowOf(PositionBeam(beamOutline: [(0, -100), (900, -100), (880, 100), (0, 100)])));
        Assert.False(position.GetProperty("incomplete").GetBoolean());
        Assert.Equal(new[] { 40d, 260, 220, 340 }, Numbers(position, "segments"));
        Assert.Contains("not closed", position.GetProperty("remark").GetString());
    }

    [Fact]
    public void PositionToWorkingPointsIsRefusedWithAReason()
    {
        var position = PositionChain(BoltRowOf(PositionBeam(), new BoltChainSettings(positionBoltsTo: BoltPositionTo.WorkingPoints)));
        Assert.Contains("Working points is not implemented", position.GetProperty("incompleteReason").GetString());
    }

    [Fact]
    public void BoltsOutsideTheirPartStayOutOfThePositionChain()
    {
        // The beam 0..900 (y -100..100); one column of its bolts inside at x 40, one pair at y 200,
        // outside the beam (review): the position chain holds the inside column only.
        BoltGroupGeometry Group2(int id, (double X, double Y) a, (double X, double Y) b) => new() { ModelId = id, Shape = "BoltArray",
            FirstPosition = [a.X, a.Y, 0], SecondPosition = [b.X, b.Y, 0], Axis = [0, 0, 1], PartToBeBoltedId = 10,
            Positions = [new() { Index = 0, Point = [a.X, a.Y, 0] }, new() { Index = 1, Point = [b.X, b.Y, 0] }] };
        var contours = new Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> {
            [10] = [new OutlineTreeNodeResult { Polygon = [[0, -100], [900, -100], [900, 100], [0, 100]] }] };
        var position = Assert.Single(BoltChainCandidates.Build(Snapshot(Group2(41, (40, -40), (40, 40)), Group2(42, (300, 200), (360, 200))),
            [10], [10], contours, (_, _, _) => true, new BoltChainSettings(), lineGap: 80, mainStart: [0, 0, 0], mainEnd: [900, 0, 0]),
            c => c.Kind == BoltChainCandidate.PositionKind);
        Assert.Equal(new[] { 41 }, position.GroupIds);
        Assert.Equal(new[] { 40d, 860 }, position.Segments);
    }

    [Theory]
    [InlineData(0, 1, 2)]
    [InlineData(0, 2, 1)]
    [InlineData(1, 0, 2)]
    [InlineData(1, 2, 0)]
    [InlineData(2, 0, 1)]
    [InlineData(2, 1, 0)]
    public void TheBatchKeepsSideChainsOffTheLineOfAPositionChainStartingAtItsFarEnd(int first, int second, int third)
    {
        // The beam drawn from x 900, 400 high: the position chain starts at (900, 200) on the beam
        // top, its bolts stand at y 40. Both side chains must be present: with only the overall,
        // the old calculation from the smallest X also left a free row. All three lines must stay
        // one gap apart, in every batch order.
        var context = PositionBeam(reversed: true, halfHeight: 200);
        var key = PositionChain(context.Query("chain").GetProperty("chainPreview").EnumerateArray()
            .Single(row => row.GetProperty("side").GetString() == "Bolt").GetProperty("chains").EnumerateArray().ToArray())
            .GetProperty("key").GetString()!;
        Assert.EndsWith("-Top", key);
        var lines = new List<double>();
        var provider = new ViewDimensionContextProvider(() => "drawing-a", (_, _) => context, () => { },
            (request, distance) => {
                // A Top chain: its line stands the distance above its first point.
                lines.Add(request.Points[1] + distance);
                return new() { Created = true, DimensionId = lines.Count };
            },
            readDimensions: _ => new GetDimensionsResult(), validateAttributes: _ => { });
        provider.Get(7);
        var chains = new BatchDimensionChain[] {
            new() { Preview = "Top-location" }, new() { Preview = "Top-overall" }, new() { Preview = key }
        };
        provider.CreateBatch(new CreateDimensionsBatchRequest { ViewId = 7, ContextId = context.ContextId, RuleSet = "steel",
            Chains = [chains[first], chains[second], chains[third]] });
        Assert.Equal(3, lines.Count);
        var ordered = lines.OrderBy(line => line).ToArray();
        for (var i = 1; i < ordered.Length; i++)
            Assert.True(ordered[i] - ordered[i - 1] >= 80 - 1e-6,
                $"lines {ordered[i - 1]} and {ordered[i]} are less than one gap apart");
    }

    [Fact]
    public void ThePositionLineClearsAPlateStandingOutOfTheBeamNearItsFarEnd()
    {
        // A plate at x 800..850 standing out of the beam top (y -50..300): the closed chain reaches
        // x 900, so its line must stand past the plate, not through it (review).
        BoltGroupGeometry Column(double x) => new() { ModelId = 41, Shape = "BoltArray",
            FirstPosition = [x, -40, 0], SecondPosition = [x, 40, 0], Axis = [0, 0, 1], PartToBeBoltedId = 10,
            Positions = [new() { Index = 0, Point = [x, -40, 0] }, new() { Index = 1, Point = [x, 40, 0] }] };
        var contours = new Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> {
            [10] = [new OutlineTreeNodeResult { Polygon = [[0, -100], [900, -100], [900, 100], [0, 100]] }],
            [11] = [new OutlineTreeNodeResult { Polygon = [[800, -50], [850, -50], [850, 300], [800, 300]] }] };
        var position = Assert.Single(BoltChainCandidates.Build(Snapshot(Column(40)), [10, 11], [10], contours, (_, _, _) => true,
            new BoltChainSettings(), lineGap: 80, mainStart: [0, 0, 0], mainEnd: [900, 0, 0]),
            c => c.Kind == BoltChainCandidate.PositionKind);
        Assert.Equal(new[] { 40d, 860 }, position.Segments);
        // The line stands one gap past the bound the offset leads to: past the plate top at 300.
        var line = position.Points[0].Y + position.BaseOffset + 80;
        Assert.True(line >= 300 + 80 - 1e-6, $"line at {line} crosses the plate");
    }

    [Fact]
    public void BoltsOnTheBeamEdgeStayOutOfThePositionChain()
    {
        // Bolts on the beam's top edge (y 100): the part chains refuse them; the position chain too.
        var group = new BoltGroupGeometry { ModelId = 42, Shape = "BoltArray", FirstPosition = [20, 100, 0],
            SecondPosition = [80, 100, 0], Axis = [0, 0, 1], PartToBeBoltedId = 10,
            Positions = [new() { Index = 0, Point = [20, 100, 0] }, new() { Index = 1, Point = [80, 100, 0] }] };
        var contours = new Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> {
            [10] = [new OutlineTreeNodeResult { Polygon = [[0, -100], [900, -100], [900, 100], [0, 100]] }] };
        Assert.DoesNotContain(BoltChainCandidates.Build(Snapshot(group), [10], [10], contours, (_, _, _) => true,
            new BoltChainSettings(), lineGap: 80, mainStart: [0, 0, 0], mainEnd: [900, 0, 0]),
            c => c.Kind == BoltChainCandidate.PositionKind);
    }

    [Fact]
    public void ThePlatesBoltsAreMeasuredAcrossFromTheBeamFlanges()
    {
        // The plate P11 at x 480..560 (y -95..95) has its own column at x 520 (y -40, 40), with no
        // holes of the beam under it: across, it is measured from the beam flanges (y -100, 100),
        // 60 / 80 / 60, not from the plate edges, 55 / 80 / 55 (M.298, the plate at x 1220).
        var row = BoltRowOf(PositionBeam());
        var created = row.Where(chain => !chain.GetProperty("incomplete").GetBoolean()
            && chain.GetProperty("chainKind").GetString() == BoltChainCandidate.PartKind
            && chain.GetProperty("boltGroupId").GetInt32() == 44
            && (chain.GetProperty("key").GetString()!.EndsWith("-Left") || chain.GetProperty("key").GetString()!.EndsWith("-Right")))
            .ToArray();
        var across = Assert.Single(created);
        Assert.StartsWith("bolt-part-10-groups-44-", across.GetProperty("key").GetString());
        Assert.Equal(new[] { 60d, 80, 60 }, Numbers(across, "segments"));
        Assert.Contains(row, chain => chain.GetProperty("key").GetString()!.StartsWith("bolt-part-11-groups-44-")
            && chain.GetProperty("incompleteReason").GetString()?.Contains("from the main part by bolt-part-10-groups-44-") == true);
    }

    [Fact]
    public void APlateOverTheBeamsBoltsGetsNoSecondChainAcross()
    {
        // The plate column over the beam's column at x 300 (the plate moved there): the beam's own
        // chain across already holds those bolts; no second chain from the beam flanges.
        var row = BoltRowOf(PositionBeam(plateColumn: 300));
        var across = row.Where(chain => !chain.GetProperty("incomplete").GetBoolean()
            && chain.GetProperty("chainKind").GetString() == BoltChainCandidate.PartKind
            && (chain.GetProperty("key").GetString()!.EndsWith("-Left") || chain.GetProperty("key").GetString()!.EndsWith("-Right"))
            && chain.GetProperty("points")[1][0].GetDouble() is > 290 and < 310).ToArray();
        Assert.Equal("bolt-part-10-groups-42-", Assert.Single(across).GetProperty("key").GetString()![..23]);
    }

    // A beam (the outline given, 0..900 by default) drawn from x 0 with a column at x 40, a plate
    // P11 on it and the plate's groups given as (id, x, y0, y1); every group is merged as the rules say.
    private static JsonElement[] AcrossCase((double, double)[]? beamOutline, (double X0, double X1, double Y0, double Y1) plate,
        (int Id, double X, double Y0, double Y1)[] plateGroups, double[]? viewFrame = null)
    {
        BoltGroupGeometry Column(int id, int part, double x, double y0, double y1) => new() { ModelId = id, Shape = "BoltArray",
            FirstPosition = [x, y0, 0], SecondPosition = [x, y1, 0], Axis = [0, 0, 1], PartToBeBoltedId = part,
            Positions = [new() { Index = 0, Point = [x, y0, 0] }, new() { Index = 1, Point = [x, y1, 0] }] };
        var bolts = ViewBoltGeometrySnapshot.Capture(7, [10, 11], id => new() { Success = true, ViewId = 7, PartId = id,
                BoltGroups = id == 10 ? [Column(41, 10, 40, -40, 40)]
                    : plateGroups.Select(group => Column(group.Id, 11, group.X, group.Y0, group.Y1)).ToList() },
            new DepthBox(-1000, -1000, -1000, 1000, 1000, 1000), point => point, true);
        var beam = beamOutline == null ? DimensionChainPreviewTests.Solid(10, 0, 900, -100, 100)
            : DimensionChainPreviewTests.Poly(10, beamOutline);
        beam.StartPoint = [0, 0, 0];
        beam.EndPoint = [900, 0, 0];
        return BoltRowOf(DimensionChainPreviewTests.Framed("FrontView", bolts, viewFrame, beam,
            DimensionChainPreviewTests.Solid(11, plate.X0, plate.X1, plate.Y0, plate.Y1)));
    }

    // The created chains across (Left / Right) of the given part.
    private static string[] CreatedAcross(JsonElement[] row, int partId) => row.Where(chain => !chain.GetProperty("incomplete").GetBoolean()
            && chain.GetProperty("chainKind").GetString() == BoltChainCandidate.PartKind
            && chain.GetProperty("key").GetString()!.StartsWith($"bolt-part-{partId}-")
            && (chain.GetProperty("key").GetString()!.EndsWith("-Left") || chain.GetProperty("key").GetString()!.EndsWith("-Right")))
        .Select(chain => chain.GetProperty("key").GetString()!).ToArray();

    [Fact]
    public void AMergedPlateChainWithABoltOffTheBeamKeepsItsOwnChainAcross()
    {
        // Two groups of a tall plate merged across: 44 inside the beam, 45 above it (y 150, 190).
        // The chain of both stays the plate's: a chain from the beam would lose group 45 (review).
        var row = AcrossCase(null, (480, 560, -95, 250), [(44, 520, -40, 40), (45, 520, 150, 190)]);
        Assert.Contains(CreatedAcross(row, 11), key => key.StartsWith("bolt-part-11-groups-44-45-"));
        Assert.DoesNotContain(CreatedAcross(row, 10), key => key.Contains("groups-44"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoPlatesSharingABoltGroupUseOneMainPartChainAcross(bool multipleColumns)
    {
        var group = new BoltGroupGeometry { ModelId = 44, Shape = "BoltArray", Axis = [0, 0, 1],
            PartToBeBoltedId = 11, PartToBoltToId = 12,
            FirstPosition = [500, -40, 0], SecondPosition = multipleColumns ? [540, -40, 0] : [500, 40, 0] };
        foreach (var x in multipleColumns ? new[] { 500d, 540d } : new[] { 500d })
            foreach (var y in new[] { -40d, 40d })
                group.Positions.Add(new BoltPointGeometry { Index = group.Positions.Count, Point = [x, y, 0] });
        var beam = DimensionChainPreviewTests.Solid(10, 0, 900, -100, 100);
        beam.StartPoint = [0, 0, 0];
        beam.EndPoint = [900, 0, 0];
        var context = DimensionChainPreviewTests.Framed("FrontView", SnapshotOf(group), null, beam,
            DimensionChainPreviewTests.Solid(11, 480, 560, -95, 95),
            DimensionChainPreviewTests.Solid(12, 480, 560, -95, 95));
        var rows = context.Query("chain").GetProperty("chainPreview");
        var row = rows.EnumerateArray().Single(r => r.GetProperty("side").GetString() == "Bolt")
            .GetProperty("chains").EnumerateArray().ToArray();
        var key = Assert.Single(CreatedAcross(row, 10));
        Assert.Equal(row.Length, row.Select(chain => chain.GetProperty("key").GetString()).Distinct().Count());
        foreach (var partId in new[] { 11, 12 })
        {
            Assert.Empty(CreatedAcross(row, partId));
            Assert.Contains(row, chain => chain.GetProperty("key").GetString()!.StartsWith($"bolt-part-{partId}-")
                && chain.GetProperty("incompleteReason").GetString() == $"the same bolts are dimensioned from the main part by {key}");
        }
        Assert.Single(ViewDimensionContextProvider.IndexPreviewChains(rows, [key]));
        var writes = new List<CreateDimensionRequest>();
        Provider(context, writes).CreateBatch(new CreateDimensionsBatchRequest {
            ViewId = 7, ContextId = context.ContextId, RuleSet = "steel", Chains = [new() { Preview = key }]
        });
        Assert.Equal(12, Assert.Single(writes).Points.Length);
    }

    [Fact]
    public void ABeamEdgeNotRunningThroughTheEndPointKeepsThePlatesChainAcross()
    {
        // The beam's bottom edge is notched at the plate's column (y -80 for x 510..530): the end
        // point (520, -100) would lie off the beam. No chain from the beam; the plate keeps its own.
        var row = AcrossCase([(0, -100), (510, -100), (510, -80), (530, -80), (530, -100), (900, -100), (900, 100), (0, 100)],
            (480, 560, -60, 95), [(44, 520, -40, 40)]);
        Assert.DoesNotContain(CreatedAcross(row, 10), key => key.Contains("groups-44"));
        Assert.Contains(CreatedAcross(row, 11), key => key.StartsWith("bolt-part-11-groups-44-"));
    }

    [Fact]
    public void ARefusedPositionChainLeavesThePlatesChainAcross()
    {
        // The frame starts at x 10: the position chain, starting at x 0, is refused; the chain from
        // the beam is refused with it and the plate keeps its own (review).
        var row = AcrossCase(null, (480, 560, -95, 95), [(44, 520, -40, 40)], viewFrame: [10, -300, 1000, 300]);
        Assert.DoesNotContain(CreatedAcross(row, 10), key => key.Contains("groups-44"));
        Assert.Contains(row, chain => chain.GetProperty("key").GetString()!.StartsWith("bolt-part-10-groups-44-")
            && chain.GetProperty("incompleteReason").GetString()!.Contains("created only with bolt-position-"));
        Assert.Contains(CreatedAcross(row, 11), key => key.StartsWith("bolt-part-11-groups-44-"));
    }

    [Fact]
    public void WithAllChecksPassedThePlateIsMeasuredFromTheBeam()
    {
        // The same plate with nothing in the way: across from the beam, the plate's own chain left out.
        var row = AcrossCase(null, (480, 560, -95, 95), [(44, 520, -40, 40)]);
        Assert.Contains(CreatedAcross(row, 10), key => key.StartsWith("bolt-part-10-groups-44-"));
        Assert.Empty(CreatedAcross(row, 11));
    }

    [Fact]
    public void WithoutThePositionChainThePlatesBoltsKeepTheirOwnChainAcross()
    {
        var row = BoltRowOf(PositionBeam(), new BoltChainSettings(positionBoltsTo: BoltPositionTo.None));
        Assert.DoesNotContain(row, chain => chain.GetProperty("key").GetString()!.StartsWith("bolt-part-10-groups-44-"));
        Assert.Contains(row, chain => !chain.GetProperty("incomplete").GetBoolean()
            && chain.GetProperty("key").GetString()!.StartsWith("bolt-part-11-groups-44-")
            && Numbers(chain, "segments").Select(value => Math.Round(value, 3)).SequenceEqual(new[] { 55d, 80, 55 }));
    }

    [Fact]
    public void APositionChainMirroringOneOnTheFrontViewIsARepeat()
    {
        // A back view: the front view already holds the same chain, read the other way.
        var answer = PositionBeam(viewType: "BackView").Query("chain,repeats",
            readSheet: () => [new DimensionChainRepeats.Placed(900, 99, "FrontView", [40, 340, 220, 260, 40], true)]);
        var position = PositionChain(answer.GetProperty("chainPreview").EnumerateArray()
            .Single(row => row.GetProperty("side").GetString() == "Bolt").GetProperty("chains").EnumerateArray().ToArray());
        Assert.True(position.GetProperty("incomplete").GetBoolean());
        Assert.Equal("mirror", position.GetProperty("repeat").GetString());
    }

    [Fact]
    public void EdgelessPlateBoltsHeldByThePositionChainAreNotCarried()
    {
        // The plate is pointed at the bolts' height: its bolt chain finds no edge. The position chain
        // holds its column, so it is not carried into the location chain.
        var context = PositionBeam(edgelessPlate: true);
        var rows = context.Query("chain").GetProperty("chainPreview").EnumerateArray().ToArray();
        var bolt = rows.Single(row => row.GetProperty("side").GetString() == "Bolt").GetProperty("chains").EnumerateArray().ToArray();
        Assert.Contains(520d, PositionChain(bolt).GetProperty("points").EnumerateArray().Select(point => point[0].GetDouble()));
        Assert.DoesNotContain(bolt, chain => chain.GetProperty("key").GetString()!.EndsWith("-bolts"));
    }

    [Fact]
    public void ARepeatIsMarkedIncompleteAndKeepsNoRowForTheBoltLines()
    {
        // Bolts near the top of the tall end plate 11 (x -20..0, y -170..170): their line meets the
        // Top rows, Top-location and Top-overall. Top-overall repeats Bottom-overall on this view.
        var group = new BoltGroupGeometry { ModelId = 42, Shape = "BoltArray", FirstPosition = [-15, 100, 0],
            SecondPosition = [-5, 100, 0], Axis = [0, 0, 1], PartToBeBoltedId = 11,
            Positions = [new() { Index = 0, Point = [-15, 100, 0] }, new() { Index = 1, Point = [-5, 100, 0] }] };
        var context = DimensionChainPreviewTests.Context(76, bolts: SnapshotOf(group));
        double TopBolt(JsonElement answer) => answer.GetProperty("chainPreview").EnumerateArray()
            .Single(row => row.GetProperty("side").GetString() == "Bolt").GetProperty("chains").EnumerateArray()
            .Single(chain => chain.GetProperty("key").GetString() == "bolt-part-11-groups-42-Top").GetProperty("distance").GetDouble();
        var plain = TopBolt(context.Query("chain"));
        var answer = context.Query("chain,repeats", readSheet: () => []);
        var repeat = answer.GetProperty("chainPreview").EnumerateArray()
            .Single(row => row.GetProperty("side").GetString() == "Top").GetProperty("chains").EnumerateArray()
            .Single(chain => chain.GetProperty("key").GetString() == "Top-overall");
        Assert.True(repeat.GetProperty("incomplete").GetBoolean());
        Assert.Equal("sameView", repeat.GetProperty("repeat").GetString());
        Assert.Contains("Bottom-overall", repeat.GetProperty("incompleteReason").GetString());
        Assert.Contains(answer.GetProperty("repeats").EnumerateArray(), row => row.GetProperty("key").GetString() == "Top-overall");
        // Both Top chains repeat the Bottom ones here: no Top row is kept, the bolt line stands one gap
        // out instead of beyond two empty rows, and the batch reads the same answer.
        Assert.All(answer.GetProperty("chainPreview").EnumerateArray().Single(row => row.GetProperty("side").GetString() == "Top")
            .GetProperty("chains").EnumerateArray(), chain => Assert.True(chain.GetProperty("incomplete").GetBoolean()));
        Assert.Equal(240, plain, 6);
        Assert.Equal(80, TopBolt(answer), 6);
        Assert.Equal(TopBolt(answer), TopBolt(context.Query("chain", storedRepeats: true)), 6);
        // A plain chain read clears the repeats again.
        Assert.Equal(plain, TopBolt(context.Query("chain")), 6);
        Assert.Equal(plain, TopBolt(context.Query("chain", storedRepeats: true)), 6);
    }

    [Theory]
    [InlineData(-14, 14)]
    [InlineData(-200, 0)]
    // The plate's near edge exactly one gap past the beam end, where the line would stand: in the way.
    [InlineData(-94, 94)]
    public void APartPastTheBeamEndPushesTheLineOfTheBeamBoltsOut(double plateX, double baseOffset)
    {
        // Bolts at x 40 across a beam 0..1000 (y -80..80), near its end; an end plate 14 wide (y -85..85)
        // stands either at the beam end or 186 beyond it. The vertical chain stands on the Left, beside x 0.
        var group = new BoltGroupGeometry { ModelId = 42, Shape = "BoltArray", FirstPosition = [40, -45, 0],
            SecondPosition = [40, 45, 0], Axis = [0, 0, 1], PartToBeBoltedId = 10,
            Positions = [new() { Index = 0, Point = [40, -45, 0] }, new() { Index = 1, Point = [40, 45, 0] }] };
        var contours = new Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> {
            [10] = [new OutlineTreeNodeResult { Polygon = [[0, -80], [1000, -80], [1000, 80], [0, 80]] }],
            [11] = [new OutlineTreeNodeResult { Polygon = [[plateX, -85], [plateX + 14, -85], [plateX + 14, 85], [plateX, 85]] }] };
        var left = BoltChainCandidates.Build(Snapshot(group), [10], [10], contours, (_, _, _) => true,
            new BoltChainSettings(), lineGap: 80).Single(c => c.Key == "bolt-part-10-groups-42-Left");
        Assert.Null(left.BuiltRefusal);
        Assert.Equal(baseOffset, left.BaseOffset, 6);
    }

    [Fact]
    public void ARowTurnedInTheViewPlaneIsDimensionedAlongTheViewAxes()
    {
        // M.156 front view: two bolts in plan along a slanted plate edge, (20, 30) and (50, 60) in
        // the plate 0..100 x 0..100. No skewed group: edge - bolt - bolt - edge on both axes.
        var group = new BoltGroupGeometry { ModelId = 42, Shape = "BoltArray", FirstPosition = [20, 30, 0],
            SecondPosition = [50, 60, 0], Axis = [0, 0, 1], PartToBeBoltedId = 10,
            Positions = [new() { Index = 0, Point = [20, 30, 0] }, new() { Index = 1, Point = [50, 60, 0] }] };
        var candidates = BoltChainCandidates.Build(Snapshot(group), [10], [10],
            new Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> { [10] = [new OutlineTreeNodeResult {
                Polygon = [[0, 0], [100, 0], [100, 100], [0, 100]] }] }, (_, _, _) => true, new BoltChainSettings());
        Assert.DoesNotContain(candidates, c => c.Kind == BoltChainCandidate.GroupKind);
        var along = candidates.Single(c => c.Kind == BoltChainCandidate.PartKind && c.Axis == 0);
        var across = candidates.Single(c => c.Kind == BoltChainCandidate.PartKind && c.Axis == 1);
        Assert.Null(along.BuiltRefusal);
        Assert.Null(across.BuiltRefusal);
        Assert.Equal(new[] { 20d, 30, 50 }, along.Segments);
        Assert.Equal(new[] { 30d, 30, 40 }, across.Segments);
    }

    [Fact]
    public void ABeamUnderAFinPlateDoesNotPushThePlateBoltLineAcrossTheView()
    {
        // M.156 top view: a fin plate 800..950 standing on a beam 0..1000 (y -80..80), up to y 200;
        // bolts in the plate at x 830. The vertical chain stands beside the plate, not past the
        // beam's far end: the beam lies under the chain, it is not beside it.
        var group = new BoltGroupGeometry { ModelId = 42, Shape = "BoltArray", FirstPosition = [830, 100, 0],
            SecondPosition = [830, 150, 0], Axis = [0, 0, 1], PartToBeBoltedId = 11,
            Positions = [new() { Index = 0, Point = [830, 100, 0] }, new() { Index = 1, Point = [830, 150, 0] }] };
        var contours = new Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> {
            [10] = [new OutlineTreeNodeResult { Polygon = [[0, -80], [1000, -80], [1000, 80], [0, 80]] }],
            [11] = [new OutlineTreeNodeResult { Polygon = [[800, 0], [950, 0], [950, 200], [800, 200]] }] };
        var chain = BoltChainCandidates.Build(Snapshot(group), [10, 11], [10], contours, (_, _, _) => true,
            new BoltChainSettings(), lineGap: 80).Single(c => c.Key == "bolt-part-11-groups-42-Left");
        Assert.Null(chain.BuiltRefusal);
        Assert.Equal(0, chain.BaseOffset, 6);
    }

    [Fact]
    public void ASecondPartInTheWayIsClearedTooAfterTheFirst()
    {
        // Gap 10. The bolts' part spans y 0..10; a part in the way at y 15..30 moves the bound to 30;
        // the next one at y 25..100 starts before that bound but outside the part's own bound 10:
        // it is in the way as well, not under the chain. The line clears both. Below, a part
        // reaching down to y -300 keeps the line on top, where it stands nearer the bolts.
        var group = new BoltGroupGeometry { ModelId = 42, Shape = "BoltArray", FirstPosition = [20, 5, 0],
            SecondPosition = [80, 5, 0], Axis = [0, 0, 1], PartToBeBoltedId = 10,
            Positions = [new() { Index = 0, Point = [20, 5, 0] }, new() { Index = 1, Point = [80, 5, 0] }] };
        var contours = new Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> {
            [10] = [new OutlineTreeNodeResult { Polygon = [[0, 0], [100, 0], [100, 10], [0, 10]] }],
            [11] = [new OutlineTreeNodeResult { Polygon = [[0, 15], [100, 15], [100, 30], [0, 30]] }],
            [12] = [new OutlineTreeNodeResult { Polygon = [[0, 25], [100, 25], [100, 100], [0, 100]] }],
            [13] = [new OutlineTreeNodeResult { Polygon = [[0, -300], [100, -300], [100, -5], [0, -5]] }] };
        var top = BoltChainCandidates.Build(Snapshot(group), [10], [10], contours, (_, _, _) => true,
            new BoltChainSettings(), lineGap: 10).Single(c => c.Key == "bolt-part-10-groups-42-Top");
        // The first point is the corner of the part's top edge (y 10); the bound ends at 100.
        Assert.Equal(90, top.BaseOffset, 6);
    }

    [Theory]
    [InlineData(-70, -5, "Left")]     // the plate at the left end: its right bound is nearer, the beam beyond it
    [InlineData(805, 870, "Right")]   // and the mirror at the right end
    public void ABoltChainAcrossTheBeamStandsOnTheSideOfItsOwnEnd(double plateX0, double plateX1, string side)
    {
        // M.175 front view: an end plate 65 wide at an end of a beam (0..800 here, y -80..80), its two
        // bolts 35 from its outer face. The near bound of the plate faces the beam, and a line there
        // would be pushed past the whole beam; on the plate's own end it stands beside the bolts.
        var x = plateX0 < 0 ? plateX0 + 35 : plateX1 - 35;
        var group = new BoltGroupGeometry { ModelId = 42, Shape = "BoltArray", FirstPosition = [x, -30, 0],
            SecondPosition = [x, 30, 0], Axis = [0, 0, 1], PartToBeBoltedId = 11,
            Positions = [new() { Index = 0, Point = [x, -30, 0] }, new() { Index = 1, Point = [x, 30, 0] }] };
        var contours = new Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> {
            [10] = [new OutlineTreeNodeResult { Polygon = [[0, -80], [800, -80], [800, 80], [0, 80]] }],
            [11] = [new OutlineTreeNodeResult { Polygon = [[plateX0, -75], [plateX1, -75], [plateX1, 75], [plateX0, 75]] }] };
        var chains = BoltChainCandidates.Build(Snapshot(group), [10, 11], [10], contours, (_, _, _) => true,
            new BoltChainSettings(), lineGap: 80).Where(c => c.Kind == BoltChainCandidate.PartKind && c.Axis == 1).ToArray();
        var chain = Assert.Single(chains);
        Assert.Equal("bolt-part-11-groups-42-" + side, chain.Key);
        Assert.Null(chain.BuiltRefusal);
        Assert.Equal(0, chain.BaseOffset, 6);
    }

    [Theory]
    [InlineData(-70, -5, -1)]
    [InlineData(805, 870, 1)]
    public void EveryGroupOfAMergedChainTakesTheSideChosenForIt(double plateX0, double plateX1, int outward)
    {
        // Two groups on one end plate, one above the other, merged into one chain across the beam.
        // Under Internal each gives its own steps: both stand on the plate's own end, the second
        // group too (it once fell back to the nearer bound, past the far end of the beam).
        var x = plateX0 < 0 ? plateX0 + 35 : plateX1 - 35;
        BoltGroupGeometry Column(int id, double y) => new() { ModelId = id, Shape = "BoltArray",
            FirstPosition = [x, y, 0], SecondPosition = [x, y + 30, 0], Axis = [0, 0, 1], PartToBeBoltedId = 11,
            Positions = [new() { Index = 0, Point = [x, y, 0] }, new() { Index = 1, Point = [x, y + 30, 0] }] };
        var contours = new Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> {
            [10] = [new OutlineTreeNodeResult { Polygon = [[0, -80], [800, -80], [800, 80], [0, 80]] }],
            [11] = [new OutlineTreeNodeResult { Polygon = [[plateX0, -75], [plateX1, -75], [plateX1, 75], [plateX0, 75]] }] };
        var all = BoltChainCandidates.Build(Snapshot(Column(42, -60), Column(43, 30)), [10, 11], [10], contours, (_, _, _) => true,
            new BoltChainSettings(secondaryPartInternal: BoltInternalDimensions.Internal), lineGap: 80);
        // Merged: only the leading group gives the part chain across the beam.
        Assert.Equal(42, Assert.Single(all, c => c.Kind == BoltChainCandidate.PartKind && c.Axis == 1).GroupId);
        var steps = all.Where(c => c.Kind == BoltChainCandidate.InternalKind && c.Axis == 1).ToArray();
        Assert.Equal(new[] { 42, 43 }, steps.Select(c => c.GroupId).OrderBy(id => id));
        Assert.All(steps, c => {
            Assert.Equal(outward, c.OutwardNormal.X);
            Assert.True(c.BaseOffset < 100, $"group {c.GroupId}: offset {c.BaseOffset}");
        });
    }

    [Fact]
    public void BoltsWithoutAnEdgeOfTheirPlateAreCarriedByTheLocationChain()
    {
        // M.156 front view: a fin plate under the beam, pointed at the bottom (tip at x 550), its
        // edges slanted at the bolts' height; no edge of the plate ends the bolt chain. The bolts
        // go onto the Bottom location chain instead, as the detailer draws them.
        var group = new BoltGroupGeometry { ModelId = 42, Shape = "BoltArray", FirstPosition = [530, -180, 0],
            SecondPosition = [570, -180, 0], Axis = [0, 0, 1], PartToBeBoltedId = 30,
            Positions = [new() { Index = 0, Point = [530, -180, 0] }, new() { Index = 1, Point = [570, -180, 0] }] };
        var context = DimensionChainPreviewTests.Context(76, bolts: SnapshotOf(group),
            extraPolygons: [(30, [(500, -76), (600, -76), (600, -150), (550, -250), (500, -150)])]);
        var rows = context.Query("chain").GetProperty("chainPreview").EnumerateArray().ToArray();
        var location = rows.Single(row => row.GetProperty("side").GetString() == "Bottom").GetProperty("chains").EnumerateArray()
            .Single(chain => chain.GetProperty("key").GetString() == "Bottom-location");
        Assert.True(location.GetProperty("incomplete").GetBoolean());
        var bolt = rows.Single(row => row.GetProperty("side").GetString() == "Bolt").GetProperty("chains").EnumerateArray().ToArray();
        var carried = bolt.Single(chain => chain.GetProperty("key").GetString() == "Bottom-location-bolts");
        Assert.False(carried.GetProperty("incomplete").GetBoolean());
        var xs = carried.GetProperty("points").EnumerateArray().Select(point => point[0].GetDouble()).ToArray();
        Assert.Contains(530d, xs);
        Assert.Contains(570d, xs);
        Assert.Contains("carried by Bottom-location-bolts",
            bolt.Single(chain => chain.GetProperty("key").GetString() == "bolt-part-30-groups-42-Bottom").GetProperty("incompleteReason").GetString());
        // The batch writes it like any chain with its own points.
        var writes = new List<CreateDimensionRequest>();
        Provider(context, writes).CreateBatch(new CreateDimensionsBatchRequest {
            ViewId = 7, ContextId = context.ContextId, RuleSet = "steel", Chains = [new() { Preview = "Bottom-location-bolts" }] });
        Assert.Equal(xs.Length * 3, Assert.Single(writes).Points.Length);
    }

    [Fact]
    public void AnIncompleteBoltReadCarriesNoBoltsIntoTheLocationChain()
    {
        // As above, but the bolts of part 11 could not be read: no bolt dimension at all, so the
        // location chain keeps its place and nothing carried can be written.
        var group = new BoltGroupGeometry { ModelId = 42, Shape = "BoltArray", FirstPosition = [530, -180, 0],
            SecondPosition = [570, -180, 0], Axis = [0, 0, 1], PartToBeBoltedId = 30,
            Positions = [new() { Index = 0, Point = [530, -180, 0] }, new() { Index = 1, Point = [570, -180, 0] }] };
        var bolts = ViewBoltGeometrySnapshot.Capture(7, [10, 11], id => id == 11
                ? throw new InvalidOperationException("bolt read failed")
                : new() { Success = true, ViewId = 7, PartId = id, BoltGroups = [group] },
            new DepthBox(-1000, -1000, -1000, 1000, 1000, 1000), point => point, true);
        var context = DimensionChainPreviewTests.Context(76, bolts: bolts,
            extraPolygons: [(30, [(500, -76), (600, -76), (600, -150), (550, -250), (500, -150)])]);
        var rows = context.Query("chain").GetProperty("chainPreview").EnumerateArray().ToArray();
        var boltRow = rows.Single(row => row.GetProperty("side").GetString() == "Bolt");
        Assert.NotEqual(JsonValueKind.Null, boltRow.GetProperty("readIncomplete").ValueKind);
        Assert.DoesNotContain(boltRow.GetProperty("chains").EnumerateArray(), chain => chain.GetProperty("key").GetString() == "Bottom-location-bolts");
        Assert.False(rows.Single(row => row.GetProperty("side").GetString() == "Bottom").GetProperty("chains").EnumerateArray()
            .Single(chain => chain.GetProperty("key").GetString() == "Bottom-location").GetProperty("incomplete").GetBoolean());
        var writes = new List<CreateDimensionRequest>();
        Assert.Throws<ArgumentException>(() => Provider(context, writes).CreateBatch(new CreateDimensionsBatchRequest {
            ViewId = 7, ContextId = context.ContextId, RuleSet = "steel", Chains = [new() { Preview = "Bottom-location-bolts" }] }));
        Assert.Empty(writes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheOverallNeverLandsOnTheLineOfTheCarriedBoltChainWhateverTheBatchOrder(bool overallFirst)
    {
        var group = new BoltGroupGeometry { ModelId = 42, Shape = "BoltArray", FirstPosition = [530, -180, 0],
            SecondPosition = [570, -180, 0], Axis = [0, 0, 1], PartToBeBoltedId = 30,
            Positions = [new() { Index = 0, Point = [530, -180, 0] }, new() { Index = 1, Point = [570, -180, 0] }] };
        var context = DimensionChainPreviewTests.Context(76, bolts: SnapshotOf(group),
            extraPolygons: [(30, [(500, -76), (600, -76), (600, -150), (550, -250), (500, -150)])]);
        context.Query("chain");
        var lines = new Dictionary<int, double>();
        var provider = new ViewDimensionContextProvider(() => "drawing-a", (_, _) => context, () => { },
            (request, distance) => {
                // The line of a Bottom chain: its first point along X, the distance downward.
                var first = Enumerable.Range(0, request.Points.Length / 3).OrderBy(i => request.Points[i * 3]).First();
                lines[request.Points.Length] = request.Points[first * 3 + 1] - distance;
                return new() { Created = true, DimensionId = lines.Count };
            },
            readDimensions: _ => new GetDimensionsResult(), validateAttributes: _ => { });
        provider.Get(7);
        BatchDimensionChain Overall() => new() { Preview = "Bottom-overall" };
        BatchDimensionChain Carried() => new() { Preview = "Bottom-location-bolts" };
        provider.CreateBatch(new CreateDimensionsBatchRequest { ViewId = 7, ContextId = context.ContextId, RuleSet = "steel",
            Chains = overallFirst ? [Overall(), Carried()] : [Carried(), Overall()] });
        // Two points for the overall, more for the carried chain; their lines one gap (80) apart at least.
        var overall = lines[6];
        var carried = lines.Single(line => line.Key > 6).Value;
        Assert.True(Math.Abs(overall - carried) >= 80 - 1e-6, $"overall {overall}, carried {carried}");
        Assert.True(overall < carried);
    }

    [Fact]
    public void ACarriedChainMirroringOneOnTheFrontViewIsARepeat()
    {
        // The context is a back view. The front view already holds the same carried chain, so its
        // mirror here is a repeat: not placed, and the batch refuses it.
        var group = new BoltGroupGeometry { ModelId = 42, Shape = "BoltArray", FirstPosition = [530, -180, 0],
            SecondPosition = [570, -180, 0], Axis = [0, 0, 1], PartToBeBoltedId = 30,
            Positions = [new() { Index = 0, Point = [530, -180, 0] }, new() { Index = 1, Point = [570, -180, 0] }] };
        var context = DimensionChainPreviewTests.Context(76, bolts: SnapshotOf(group),
            extraPolygons: [(30, [(500, -76), (600, -76), (600, -150), (550, -250), (500, -150)])]);
        JsonElement Carried(JsonElement answer) => answer.GetProperty("chainPreview").EnumerateArray()
            .Single(row => row.GetProperty("side").GetString() == "Bolt").GetProperty("chains").EnumerateArray()
            .Single(chain => chain.GetProperty("key").GetString() == "Bottom-location-bolts");
        var segments = Carried(context.Query("chain")).GetProperty("segments").EnumerateArray().Select(value => value.GetDouble()).ToArray();
        var answer = context.Query("chain,repeats",
            readSheet: () => [new DimensionChainRepeats.Placed(900, 99, "FrontView", segments.Reverse().ToArray(), true)]);
        var carried = Carried(answer);
        Assert.True(carried.GetProperty("incomplete").GetBoolean());
        Assert.Equal("mirror", carried.GetProperty("repeat").GetString());
        Assert.Contains(answer.GetProperty("repeats").EnumerateArray(), row => row.GetProperty("key").GetString() == "Bottom-location-bolts");
        var writes = new List<CreateDimensionRequest>();
        Assert.Throws<ArgumentException>(() => Provider(context, writes).CreateBatch(new CreateDimensionsBatchRequest {
            ViewId = 7, ContextId = context.ContextId, RuleSet = "steel",
            PreviewPlanId = answer.GetProperty("previewPlanId").GetString(), Chains = [new() { Preview = "Bottom-location-bolts" }] }));
        Assert.Empty(writes);
    }

    // A fin plate as long as the beam under it, pointed at the bottom: the Bottom location chain is
    // the two ends, 1000, so no overall is offered beside it; then the plate's edgeless bolts go
    // into that chain. The overall 1000 comes back on its own line, once.
    internal static ViewDimensionContext FullLengthFinPlate()
    {
        var group = new BoltGroupGeometry { ModelId = 42, Shape = "BoltArray", FirstPosition = [450, -180, 0],
            SecondPosition = [550, -180, 0], Axis = [0, 0, 1], PartToBeBoltedId = 30,
            Positions = [new() { Index = 0, Point = [450, -180, 0] }, new() { Index = 1, Point = [550, -180, 0] }] };
        var bolts = ViewBoltGeometrySnapshot.Capture(7, [10, 30],
            id => new() { Success = true, ViewId = 7, PartId = id, BoltGroups = id == 30 ? [group] : [] },
            new DepthBox(-1000, -1000, -1000, 1000, 1000, 1000), point => point, true);
        return DimensionChainPreviewTests.Bare("FrontView", bolts, DimensionChainPreviewTests.Solid(10, 0, 1000, -76, 76),
            DimensionChainPreviewTests.Poly(30, (0, -76), (1000, -76), (1000, -150), (500, -250), (0, -150)));
    }

    private static JsonElement[] SideChains(JsonElement answer) => answer.GetProperty("chainPreview").EnumerateArray()
        .Where(row => row.GetProperty("side").GetString() is "Top" or "Bottom" or "Left" or "Right")
        .SelectMany(row => row.GetProperty("chains").EnumerateArray()).ToArray();

    [Fact]
    public void AnOverallGivenByALocationChainComesBackWhenBoltsAreCarriedIntoIt()
    {
        var context = FullLengthFinPlate();
        var answer = context.Query("chain,repeats", readSheet: () => []);
        // The 1000 alone is placed exactly once: the restored Bottom overall.
        var whole = SideChains(answer).Where(chain => !chain.GetProperty("incomplete").GetBoolean()
            && chain.GetProperty("segments").EnumerateArray().Select(value => value.GetDouble()).SequenceEqual([1000d])).ToArray();
        Assert.Equal("Bottom-overall", Assert.Single(whole).GetProperty("key").GetString());
        // The bolt steps stay in the carried chain.
        var carried = answer.GetProperty("chainPreview").EnumerateArray().Single(row => row.GetProperty("side").GetString() == "Bolt")
            .GetProperty("chains").EnumerateArray().Single(chain => chain.GetProperty("key").GetString() == "Bottom-location-bolts");
        Assert.Equal(new[] { 450d, 100, 450 }, carried.GetProperty("segments").EnumerateArray().Select(value => value.GetDouble()));
        // The batch takes both and gives them different lines.
        var lines = new List<double>();
        var provider = new ViewDimensionContextProvider(() => "drawing-a", (_, _) => context, () => { },
            (request, distance) => {
                var first = Enumerable.Range(0, request.Points.Length / 3).OrderBy(i => request.Points[i * 3]).First();
                lines.Add(request.Points[first * 3 + 1] - distance);
                return new() { Created = true, DimensionId = lines.Count };
            },
            readDimensions: _ => new GetDimensionsResult(), validateAttributes: _ => { });
        provider.Get(7);
        provider.CreateBatch(new CreateDimensionsBatchRequest { ViewId = 7, ContextId = context.ContextId, RuleSet = "steel",
            Chains = [new() { Preview = "Bottom-overall" }, new() { Preview = "Bottom-location-bolts" }] });
        Assert.Equal(2, lines.Count);
        Assert.True(Math.Abs(lines[0] - lines[1]) >= 80 - 1e-6, $"lines {lines[0]} and {lines[1]}");
    }

    [Fact]
    public void ARestoredOverallStaysARepeatOfTheSameOverallOnAnotherView()
    {
        // The top view already gives the length 1000: the restored overall is not placed again.
        var answer = FullLengthFinPlate().Query("chain,repeats",
            readSheet: () => [new DimensionChainRepeats.Placed(900, 99, "TopView", [1000], true)]);
        var overall = SideChains(answer).Single(chain => chain.GetProperty("key").GetString() == "Bottom-overall");
        Assert.True(overall.GetProperty("incomplete").GetBoolean());
        Assert.Equal("overallOnSheet", overall.GetProperty("repeat").GetString());
    }

    private static BoltGroupGeometry Sized(BoltGroupGeometry group, double size)
    {
        group.BoltSize = size;
        return group;
    }

    private static BoltGroupGeometry Group(int id, double x, double y = 10) => new() {
        ModelId = id, Shape = "BoltArray", FirstPosition = [x, y, 0], SecondPosition = [x + 60, y, 0],
        Axis = [0, 0, 1], PartToBeBoltedId = 10,
        Positions = [new() { Index = 0, Point = [x, y, 0] }, new() { Index = 1, Point = [x + 60, y, 0] }]
    };

    private static ViewBoltGeometrySnapshot SnapshotOf(params BoltGroupGeometry[] groups) =>
        ViewBoltGeometrySnapshot.Capture(7, [10], id => new() {
            Success = true, ViewId = 7, PartId = id, BoltGroups = groups.ToList()
        }, new DepthBox(-1000, -1000, -1000, 1000, 1000, 1000), point => point, true);

    private static JsonElement Snapshot(params BoltGroupGeometry[] groups) => SnapshotOf(groups).Answer;

    private static string[] Keys(IEnumerable<BoltChainCandidate> candidates) =>
        candidates.Select(candidate => candidate.Key).OrderBy(key => key, StringComparer.Ordinal).ToArray();

    private static Dictionary<int, IReadOnlyList<OutlineTreeNodeResult>> Contours() => new() {
        [10] = [new OutlineTreeNodeResult { Polygon = [[0, 0], [260, 0], [260, 340], [0, 340]] }]
    };
}
