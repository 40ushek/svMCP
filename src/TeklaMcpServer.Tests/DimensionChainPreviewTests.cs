using System.Text.Json;
using TeklaMcpServer.Api.Drawing;
using Xunit;

namespace TeklaMcpServer.Tests;

/// <summary>A HEA-like beam (10) with a left end plate (11), a rib (12) and a right end plate (13 or 14).</summary>
public sealed class DimensionChainPreviewTests
{
    [Fact]
    public void BottomLocationChainRunsAlongTheMainPartAndClosesOnTheOuterFaces()
    {
        var chain = Chain(Context(rightHalfHeight: 68), "Bottom", "location");
        Assert.Equal(new[] { 20d, 200d, 800d, 10d }, Segments(chain));
        Assert.Equal(5, chain.GetProperty("pointIds").GetArrayLength());
    }

    [Theory]
    [InlineData("LowFace", new[] { 20d, 200d, 800d, 10d })]
    [InlineData("HighFace", new[] { 20d, 210d, 790d, 10d })]
    [InlineData("BothFaces", new[] { 20d, 200d, 10d, 790d, 10d })]
    public void PartAnchorChoosesTheRibFaceOnTheChainAlongTheMainPart(string anchor, double[] expected)
    {
        Assert.Equal(expected, Segments(Location(DimensionChainSide.Bottom, Anchor(anchor), DimensionPartAnchor.BothFaces)));
    }

    [Theory]
    [InlineData("BothFaces", new[] { 94d, 152d, 94d })]
    [InlineData("LowFace", new[] { 94d, 152d })]
    [InlineData("HighFace", new[] { 152d, 94d })]
    public void EndPartAnchorChoosesTheEndPlateFacesOnTheChainAcrossTheMainPart(string anchor, double[] expected)
    {
        Assert.Equal(expected, Segments(Location(DimensionChainSide.Left, DimensionPartAnchor.LowFace, Anchor(anchor))));
    }

    [Fact]
    public void PartSeenFaceOnIsLocatedByBothEdgesAlongTheMainPartWhateverTheAnchor()
    {
        // The rib (12) declared as lying in the view plane: its second edge joins the chain.
        var context = Context(rightHalfHeight: 68);
        var chain = JsonSerializer.SerializeToElement(DimensionChainPreview.Build(context.SteelCatalogForTests(),
            DimensionChainSide.Bottom, [10], 3, faceOnPartIds: [12])[0]);
        Assert.Equal(new[] { 20d, 200d, 10d, 790d, 10d }, Segments(chain));
        // Across the main part nothing changes.
        var across = JsonSerializer.SerializeToElement(DimensionChainPreview.Build(context.SteelCatalogForTests(),
            DimensionChainSide.Left, [10], 3, faceOnPartIds: [12])[0]);
        Assert.Equal(new[] { 94d, 152d, 94d }, Segments(across));
    }

    [Theory]
    [InlineData(10, new[] { 20d, 200d, 800d, 10d })]      // 10 along the chain is the rib's thickness: one face
    [InlineData(2, new[] { 20d, 200d, 10d, 790d, 10d })]  // five thicknesses long: it lies along, both ends
    public void PartLyingAlongTheMainPartIsLocatedByBothEnds(double thickness, double[] expected)
    {
        var context = Context(rightHalfHeight: 68);
        var chain = JsonSerializer.SerializeToElement(DimensionChainPreview.Build(context.SteelCatalogForTests(),
            DimensionChainSide.Bottom, [10], 3, partThickness: new Dictionary<int, double> { [12] = thickness })[0]);
        Assert.Equal(expected, Segments(chain));
    }

    [Fact]
    public void PointsBeyondTheViewFrameAreNotOfferedToAnyChain()
    {
        var catalog = Context(rightHalfHeight: 68).SteelCatalogForTests();
        var framed = catalog.Within(-25, 600, -200, 200);
        Assert.Contains(catalog.LinePoints(DimensionChainSide.Bottom), point => point.X > 600);
        Assert.DoesNotContain(framed.LinePoints(DimensionChainSide.Bottom), point => point.X > 600);
        Assert.Equal(catalog.LinePoints(DimensionChainSide.Bottom).Count(point => point.X <= 600),
            framed.LinePoints(DimensionChainSide.Bottom).Count);
    }

    [Fact]
    public void ShortestSteelSegmentFollowsThePaperSizeButNeverGoesBelowTheModelFloor()
    {
        Assert.Equal(8, TeklaMcpServer.Api.Drawing.Dimensions.DimensionPlacementSettings.MinimumSteelChainSegment(10));
        Assert.Equal(3, TeklaMcpServer.Api.Drawing.Dimensions.DimensionPlacementSettings.MinimumSteelChainSegment(1));
        Assert.Equal(3, TeklaMcpServer.Api.Drawing.Dimensions.DimensionPlacementSettings.MinimumSteelChainSegment(0));
    }

    [Fact]
    public void CenterAnchorIsNamedButRefusedUntilItIsCalculated()
    {
        var along = Location(DimensionChainSide.Bottom, DimensionPartAnchor.Center, DimensionPartAnchor.BothFaces);
        Assert.Empty(along.GetProperty("pointIds").EnumerateArray());
        Assert.Contains("center", along.GetProperty("note").GetString());
        var across = Location(DimensionChainSide.Left, DimensionPartAnchor.LowFace, DimensionPartAnchor.Center);
        Assert.Contains("center", across.GetProperty("note").GetString());
    }

    private static DimensionPartAnchor Anchor(string name) => (DimensionPartAnchor)Enum.Parse(typeof(DimensionPartAnchor), name);

    // The same beam as Context(68), with the anchors set on the rule.
    private static JsonElement Location(DimensionChainSide side, DimensionPartAnchor partAnchor, DimensionPartAnchor endPartAnchor)
    {
        var context = Context(rightHalfHeight: 68);
        var chains = DimensionChainPreview.Build(context.SteelCatalogForTests(), side, [10], 3, partAnchor, endPartAnchor);
        return JsonSerializer.SerializeToElement(chains[0]);
    }

    [Fact]
    public void AnOverallEqualToTheLocationChainIsNotOffered()
    {
        // M.160 bottom view: a stub beam 103 long, shorter than its 180 height, with an end plate
        // as tall. Across it the location chain is the overall itself: one 180, not two.
        var context = Bare("BottomView", null, Solid(10, 0, 103, -90, 90), Solid(11, -15, 0, -90, 90));
        Assert.Equal(new[] { 180d }, Segments(Chain(context, "Left", "location")));
        var overall = Chain(context, "Left", "overall");
        Assert.Empty(overall.GetProperty("pointIds").EnumerateArray());
        Assert.Contains("already spans the overall", overall.GetProperty("incompleteReason").GetString());
    }

    [Fact]
    public void OverallChainHasTwoPointsAtTheExtremes()
    {
        var chain = Chain(Context(rightHalfHeight: 68), "Bottom", "overall");
        Assert.Equal(new[] { 1030d }, Segments(chain));
    }

    [Fact]
    public void LeftChainLocatesTheEndPlateAgainstTheMainPartEdges()
    {
        var chain = Chain(Context(rightHalfHeight: 68), "Left", "location");
        Assert.Equal(new[] { 94d, 152d, 94d }, Segments(chain));
    }

    [Fact]
    public void RightChainUsesTheInsetEndPlate()
    {
        var chain = Chain(Context(rightHalfHeight: 68), "Right", "location");
        Assert.Equal(new[] { 8d, 136d, 8d }, Segments(chain));
    }

    [Fact]
    public void FlushEndPlateGivesNoChainAndSaysWhy()
    {
        var chain = Chain(Context(rightHalfHeight: 76), "Right", "location");
        Assert.Equal(0, chain.GetProperty("pointIds").GetArrayLength());
        Assert.Contains("flush", chain.GetProperty("note").GetString());
    }

    [Fact]
    public void DefaultAnswerIsShortAndDetailsAreOptIn()
    {
        var context = Context(rightHalfHeight: 68);
        var shortChain = Chain(context, "Bottom", "location");
        Assert.False(shortChain.TryGetProperty("points", out _));
        Assert.False(shortChain.TryGetProperty("side", out _));
        Assert.False(shortChain.TryGetProperty("note", out _));
        Assert.False(shortChain.TryGetProperty("skippedPartIds", out _));
        Assert.DoesNotContain("999", shortChain.GetRawText());
        Assert.Equal("[20,200,800,10]", shortChain.GetProperty("segments").GetRawText());
        var detailed = context.Query("chainDetails", "Bottom").GetProperty("chainPreview").EnumerateArray().Single()
            .GetProperty("chains").EnumerateArray().Single(c => c.GetProperty("kind").GetString() == "location");
        Assert.True(detailed.TryGetProperty("points", out var points));
        Assert.Equal(5, points.GetArrayLength());
    }

    [Fact]
    public void ShortHeaderKeepsOnlyWhatIsNotEmptyAndDiagnosticsReturnsTheRest()
    {
        var context = Context(rightHalfHeight: 68);
        var shortAnswer = context.Query("scale");
        Assert.False(shortAnswer.TryGetProperty("success", out _));
        Assert.False(shortAnswer.TryGetProperty("projectionVerification", out _));
        Assert.False(shortAnswer.TryGetProperty("issues", out _));
        Assert.False(shortAnswer.TryGetProperty("excludedModelIds", out _));
        Assert.Equal(10, shortAnswer.GetProperty("mainPart").GetInt32());
        Assert.True(shortAnswer.GetProperty("isComplete").GetBoolean());

        var full = context.Query("diagnostics");
        Assert.True(full.GetProperty("success").GetBoolean());
        Assert.True(full.TryGetProperty("projectionVerification", out _));
        Assert.True(full.TryGetProperty("issues", out _));
        Assert.True(full.TryGetProperty("mainPartUnresolvedModelIds", out _));
    }

    [Fact]
    public void PreviewIsOptInAndNeverPartOfAll()
    {
        var context = Context(rightHalfHeight: 68);
        Assert.False(context.Query("all").TryGetProperty("chainPreview", out _));
        Assert.True(context.Query("chain", "Bottom").TryGetProperty("chainPreview", out _));
    }

    [Fact]
    public void SeveralMainPartsStopThePreview()
    {
        var chain = Chain(Context(rightHalfHeight: 68, secondMain: true), "Bottom", "location");
        Assert.Equal(0, chain.GetProperty("pointIds").GetArrayLength());
        Assert.Contains("more than one main part", chain.GetProperty("note").GetString());
    }

    [Fact]
    public void UnclassifiedPartStopsThePreview()
    {
        var context = Context(rightHalfHeight: 68, unclassified: true);
        var unresolved = context.Query("diagnostics").GetProperty("mainPartUnresolvedModelIds");
        Assert.Equal(14, Assert.Single(unresolved.EnumerateArray()).GetInt32());
        var chain = Chain(context, "Bottom", "location");
        Assert.Equal(0, chain.GetProperty("pointIds").GetArrayLength());
        Assert.Contains("main part could not be resolved", chain.GetProperty("note").GetString());
    }

    [Fact]
    public void UnreadSecondaryPartStopsThePreviewEvenWhenTheMainPartIsKnown()
    {
        var context = Context(rightHalfHeight: 68, unread: true);
        var response = context.Query("chain", "Bottom");
        Assert.False(response.GetProperty("isComplete").GetBoolean());
        var chain = response.GetProperty("chainPreview").EnumerateArray().Single()
            .GetProperty("chains").EnumerateArray().Single(c => c.GetProperty("kind").GetString() == "location");
        Assert.Empty(chain.GetProperty("pointIds").EnumerateArray());
        Assert.Contains("incomplete", chain.GetProperty("note").GetString());
    }

    [Theory]
    [InlineData("SectionView")]
    [InlineData("EndView")]
    public void SectionAndEndViewsReturnProvisionalChains(string viewType)
    {
        var context = Context(rightHalfHeight: 68, viewType: viewType);
        var response = context.Query("chainDetails", "Bottom");
        Assert.Contains("provisional", response.GetProperty("sectionPreviewStatus").GetString());
        Assert.Equal(2, DetailedChain(context, "Bottom", "profile").GetProperty("pointIds").GetArrayLength());
    }

    [Fact]
    public void IProfileUsesActualFlangeAndWebEdges()
    {
        var context = ISectionContext();
        Assert.Equal(new[] { 70d, 20d, 70d }, Segments(DetailedChain(context, "Top", "profile")));
        Assert.Equal(new[] { 10d, 180d, 10d }, Segments(DetailedChain(context, "Left", "profile")));
        Assert.Empty(Unlocated(context, "X"));
        Assert.Empty(Unlocated(context, "Y"));
    }

    [Fact]
    public void RoundedIProfileKeepsTheStraightFlangeAndWebLevels()
    {
        var context = ISectionContext(roundedMain: true);
        Assert.Equal(new[] { 70d, 20d, 70d }, Segments(DetailedChain(context, "Top", "profile")));
        Assert.Equal(new[] { 10d, 180d, 10d }, Segments(DetailedChain(context, "Left", "profile")));
    }

    [Fact]
    public void EndPlateIsLocatedByItsTwoOuterFacesAndTheMainProfileEdges()
    {
        var context = ISectionContext(endPlate: true, viewType: "EndView");
        Assert.Equal(new[] { 50d, 160d, 50d }, Segments(DetailedChain(context, "Bottom", "location")));
        Assert.Equal(new[] { 70d, 200d, 70d }, Segments(DetailedChain(context, "Left", "location")));
        Assert.Empty(Unlocated(context, "X"));
        Assert.Empty(Unlocated(context, "Y"));
    }

    [Fact]
    public void SectionPreviewIdsResolveToTheReportedDimensionCoordinates()
    {
        var context = ISectionContext(endPlate: true, viewType: "EndView");
        var ids = Chain(context, "Bottom", "location").GetProperty("pointIds")
            .EnumerateArray().Select(p => p.GetString()!).ToArray();
        var coordinates = context.ResolvePointIds(ids, "horizontal-down");
        Assert.Equal(new[] { -130d, -80d, 80d, 130d },
            Enumerable.Range(0, ids.Length).Select(i => coordinates[i * 3]).ToArray());
    }

    [Fact]
    public void UnsupportedSectionProfileRefusesInsteadOfGuessing()
    {
        var context = ISectionContext(rakedMain: true);
        var chain = Chain(context, "Top", "profile");
        Assert.Empty(chain.GetProperty("pointIds").EnumerateArray());
        Assert.Contains("profile", chain.GetProperty("note").GetString());
    }

    [Fact]
    public void SectionPreviewRefusesAnInvalidScale()
    {
        var context = ISectionContext(scale: 0);
        var response = context.Query("chain", "Top");
        Assert.Equal("refused", response.GetProperty("sectionPreviewStatus").GetString());
        Assert.Contains("scale", Chain(context, "Top", "profile").GetProperty("note").GetString());
    }

    [Fact]
    public void NearbySectionPartsMergeAtHalfAPaperMillimeterAndAreReported()
    {
        var context = ISectionContext(angleShift: 0.14);
        var top = DetailedChain(context, "Top", "location");
        Assert.Equal(13, Assert.Single(top.GetProperty("mergedNearbyPartIds").EnumerateArray()).GetInt32());
        Assert.DoesNotContain(top.GetProperty("segments").EnumerateArray(),
            segment => Math.Abs(segment.GetDouble() - 0.14) < 0.001);
        Assert.Empty(Unlocated(context, "X"));
    }

    [Fact]
    public void SectionPartsBeyondHalfAPaperMillimeterStaySeparate()
    {
        var context = ISectionContext(angleShift: 6);
        var top = DetailedChain(context, "Top", "location");
        Assert.Empty(top.GetProperty("mergedNearbyPartIds").EnumerateArray());
        Assert.Contains(top.GetProperty("segments").EnumerateArray(),
            segment => Math.Abs(segment.GetDouble() - 6) < 0.001);
    }

    [Theory]
    [InlineData(-19, -15)]   // next to the chain's first end
    [InlineData(2, 5)]
    [InlineData(995, 998)]   // next to its last end
    [InlineData(1012, 1015)]
    public void NoSegmentShorterThanTheMinimumStaysAtEitherEnd(double x0, double x1)
    {
        var minimum = TeklaMcpServer.Api.Drawing.Dimensions.DimensionPlacementSettings.MinimumSteelChainSegment(10);
        foreach (var side in new[] { "Top", "Bottom" })
        {
            var chain = Chain(Context(rightHalfHeight: 68, extraRib: (x0, x1)), side, "location");
            var segments = chain.GetProperty("segments").EnumerateArray().Select(v => v.GetDouble()).ToArray();
            Assert.True(segments.All(segment => segment >= minimum), side + ": " + string.Join(", ", segments));
        }
    }

    [Fact]
    public void LocalChainWithAPointOutsideTheViewFrameIsNotOffered()
    {
        // The plate 16 stands at X 500..510; the view shows X up to 300.
        var context = Context(rightHalfHeight: 68, upperPlate: true, viewFrame: [-30, -200, 300, 200]);
        var keys = context.Query("chain").GetProperty("chainPreview").EnumerateArray()
            .SelectMany(row => row.GetProperty("chains").EnumerateArray())
            .Select(chain => chain.TryGetProperty("key", out var key) ? key.GetString() : null).ToArray();
        Assert.DoesNotContain("Local-16", keys);
    }

    [Fact]
    public void PointDroppedForBeingTooCloseIsReported()
    {
        var chain = Chain(Context(rightHalfHeight: 68, closeRib: true), "Bottom", "location");
        Assert.NotEmpty(chain.GetProperty("droppedShortPointIds").EnumerateArray());
        Assert.NotEmpty(chain.GetProperty("skippedPartIds").EnumerateArray());
    }

    [Fact]
    public void CreatingFromIdsMovesTheWitnessPointToTheOutermostOnTheSameCoordinate()
    {
        var context = Context(rightHalfHeight: 68);
        var ids = context.Query("dimensionPoints", "Bottom").GetProperty("dimensionPoints").GetProperty("sides").EnumerateArray().Single()
            .GetProperty("points").EnumerateArray().Select(p => p.GetProperty("pointId").GetString()!).ToArray();
        var xy = context.ResolvePointIds(ids, "horizontal-down");
        var atX0 = Enumerable.Range(0, ids.Length).Where(i => Math.Abs(xy[i * 3]) < 1e-9).Select(i => xy[i * 3 + 1]).ToArray();
        Assert.NotEmpty(atX0);
        Assert.All(atX0, y => Assert.Equal(-170d, y));
    }

    [Fact]
    public void PartAboveTheMainAxisIsLocatedOnTheTopChainOnly()
    {
        var context = Context(rightHalfHeight: 68, upperPlate: true);
        Assert.Contains(500d, Cumulative(Chain(context, "Top", "location")));
        Assert.DoesNotContain(500d, Cumulative(Chain(context, "Bottom", "location")));
    }

    [Fact]
    public void ChainClosesOnTheEndsOfTheLineWhenAFarStandingPartFillsTheOuterHalf()
    {
        // The gusset (16) stands 824 off the beam, so the outer half of the top side holds only
        // its points; the end plates are tilted and located elsewhere, so they do not close the
        // chain as parts. Found on the M.85 top view, where the chain ended at the last gusset.
        var context = Context(rightHalfHeight: 170, farGusset: true);
        var chain = JsonSerializer.SerializeToElement(DimensionChainPreview.Build(context.SteelCatalogForTests(),
            DimensionChainSide.Top, [10], 3, inclinedPartIds: [11, 13])[0]);
        Assert.Equal(new[] { 420d, 200d, 410d }, Segments(chain));
    }

    [Fact]
    public void PartCrossingTheMainAxisIsLocatedOnBothSides()
    {
        var context = Context(rightHalfHeight: 68, crossingPlate: true);
        Assert.Contains(500d, Cumulative(Chain(context, "Top", "location")));
        Assert.Contains(500d, Cumulative(Chain(context, "Bottom", "location")));
    }

    [Fact]
    public void PartIsNotLostWhenOnlyTheOtherSideOffersItsPoints()
    {
        // The tall end plate moves the assembly's middle up, so the plate above the main axis
        // is offered to the Bottom chain only; it must stay there instead of vanishing.
        var context = Context(rightHalfHeight: 68, upperPlate: true, tallEnd: true);
        var onTop = Cumulative(Chain(context, "Top", "location")).Contains(500d);
        var onBottom = Cumulative(Chain(context, "Bottom", "location")).Contains(500d);
        Assert.True(onTop || onBottom);
    }

    [Fact]
    public void PartOnTheAxisIsLocatedOnBothSides()
    {
        var context = Context(rightHalfHeight: 68, edgeOnPlate: true);
        Assert.Contains(500d, Cumulative(Chain(context, "Top", "location")));
        Assert.Contains(500d, Cumulative(Chain(context, "Bottom", "location")));
    }

    [Fact]
    public void CrossingPartIsStillLocatedWhenTheAssemblyMiddleIsPushedAway()
    {
        var context = Context(rightHalfHeight: 68, crossingPlate: true, tallEnd: true);
        var located = new[] { "Top", "Bottom" }.Any(side => Cumulative(Chain(context, side, "location")).Contains(500d));
        Assert.True(located);
    }

    [Fact]
    public void PartOfferedToTheOtherSideIsReportedNotSilentlyDropped()
    {
        // The end plate puts the assembly's middle between the upper plate's edges, so both lines
        // offer it; Bottom leaves it to Top and says so.
        var context = Context(rightHalfHeight: 68, upperPlate: true, midEnd: true);
        Assert.Contains(500d, Cumulative(Chain(context, "Top", "location")));
        var bottom = Chain(context, "Bottom", "location");
        Assert.Equal(16, Assert.Single(bottom.GetProperty("offeredOnOtherSidePartIds").EnumerateArray()).GetInt32());
        Assert.False(Chain(context, "Top", "location").TryGetProperty("offeredOnOtherSidePartIds", out _));
    }

    private static double[] Cumulative(JsonElement chain)
    {
        var total = -20d;
        return new[] { total }.Concat(Segments(chain).Select(x => total += x)).ToArray();
    }

    [Fact]
    public void RakedEndTakesTheCornerOnTheLineSideNotTheFarCorner()
    {
        var context = Context(rightHalfHeight: 68, rakedEnd: true);
        Assert.Equal(970d, Segments(Chain(context, "Top", "location")).Sum());
        Assert.Equal(1020d, Segments(Chain(context, "Bottom", "location")).Sum());
    }

    // The answer leaves an empty unlocated list out.
    private static IEnumerable<JsonElement> Unlocated(ViewDimensionContext context, string axis) =>
        context.Query("chainDetails").TryGetProperty($"unlocated{axis}ModelIds", out var list)
            ? list.EnumerateArray() : Enumerable.Empty<JsonElement>();

    private static JsonElement DetailedChain(ViewDimensionContext context, string side, string kind) =>
        context.Query("chainDetails", side).GetProperty("chainPreview").EnumerateArray().Single()
            .GetProperty("chains").EnumerateArray().Single(c => c.GetProperty("kind").GetString() == kind);

    [Fact]
    public void SectionAnswerLeavesProfileThicknessesOut()
    {
        var context = ISectionContext();
        var rows = context.Query("chain").GetProperty("chainPreview").EnumerateArray().ToArray();
        var top = rows.Single(r => r.GetProperty("side").GetString() == "Top").GetProperty("chains")[0];
        Assert.Equal(new[] { 160d }, Segments(top));
        var left = rows.Single(r => r.GetProperty("side").GetString() == "Left").GetProperty("chains")[0];
        Assert.Equal(new[] { 200d }, Segments(left));
        // the profile chain of the detailed answer keeps the web
        Assert.Equal(new[] { 70d, 20d, 70d }, Segments(DetailedChain(context, "Top", "profile")));
    }

    [Theory]
    [InlineData(3, new[] { 193d, 7d })]   // 3 mm above the flange face: the part is located
    [InlineData(1, new[] { 200d })]  // 1 mm: it abuts the flange, no dimension
    public void NearProfilePointGoesToThePartOnlyBeyondTheAbuttingGap(double edge, double[] expected)
    {
        var context = ISectionContext(edgeAboveFlange: edge);
        var vertical = context.Query("chain").GetProperty("chainPreview").EnumerateArray()
            .Where(r => r.GetProperty("side").GetString() is "Left" or "Right")
            .Select(r => Segments(r.GetProperty("chains")[0])).ToArray();
        Assert.Contains(vertical, segments => segments.SequenceEqual(expected));
    }

    [Theory]
    [InlineData(-10, new[] { 12d, 176d, 12d })] // beyond the main part's end: an end plate, located by both faces
    [InlineData(0, new[] { 200d })]             // within the main part's depth: it stands inside and abuts the flanges
    public void PlateNearTheInnerFlangeFacesIsLocatedOnlyWhenItIsAnEndPlate(double depth, double[] expected)
    {
        var context = ISectionContext(viewType: "EndView", insetPlateDepth: depth);
        var rows = context.Query("chain").GetProperty("chainPreview").EnumerateArray().ToArray();
        var vertical = rows.Where(r => r.GetProperty("side").GetString() is "Left" or "Right")
            .Select(r => Segments(r.GetProperty("chains")[0])).ToArray();
        Assert.Contains(vertical, segments => segments.SequenceEqual(expected));
        // Across, the plate is flush with the profile: nothing to add.
        var horizontal = rows.Where(r => r.GetProperty("side").GetString() is "Top" or "Bottom")
            .Select(r => Segments(r.GetProperty("chains")[0])).ToArray();
        Assert.All(horizontal, segments => Assert.Equal(new[] { 160d }, segments));
    }

    [Theory]
    [InlineData(10, new[] { 50d, 100d, 50d })] // thin along the view depth: seen face-on, both edges are located
    [InlineData(0, new[] { 50d, 100d, 50d })]  // no depth read: both edges too, as every section part (2026-11-13)
    public void PlateSeenFaceOnIsLocatedByBothEdges(double thickness, double[] expected)
    {
        var context = ISectionContext(sidePlateThickness: thickness);
        var rows = context.Query("chain").GetProperty("chainPreview").EnumerateArray().ToArray();
        var vertical = rows.Where(r => r.GetProperty("side").GetString() is "Left" or "Right")
            .Select(r => Segments(r.GetProperty("chains")[0])).ToArray();
        Assert.Contains(vertical, segments => segments.SequenceEqual(expected));
        var horizontal = rows.Where(r => r.GetProperty("side").GetString() is "Top" or "Bottom")
            .Select(r => Segments(r.GetProperty("chains")[0])).ToArray();
        Assert.Contains(horizontal, segments => segments.SequenceEqual(new[] { 80d, 160d }));
    }

    [Theory]
    [InlineData(1, 0, 0, new[] { 50d, 100d, 50d })]      // both own axes in the view plane: face-on
    [InlineData(1, 0, 0.05, new[] { 50d, 100d, 50d })]   // nearly
    [InlineData(0, 0, 1, new[] { 50d, 100d, 50d })]      // own X along the view depth: not face-on, yet located by both edges like every section part
    public void PartAxesDecideWhetherAPlateIsSeenFaceOn(double x, double y, double z, double[] expected)
    {
        // No depth in the fixture, so the plate is not an end part and only its axes speak.
        var context = ISectionContext(sidePlateThickness: 0, sidePlateAxisX: [x, y, z]);
        var vertical = context.Query("chain").GetProperty("chainPreview").EnumerateArray()
            .Where(r => r.GetProperty("side").GetString() is "Left" or "Right")
            .Select(r => Segments(r.GetProperty("chains")[0])).ToArray();
        Assert.Contains(vertical, segments => segments.SequenceEqual(expected));
    }

    [Fact]
    public void SectionAnswerIsOneChainPerAxisWithoutMirrorSides()
    {
        var context = ISectionContext(endPlate: true);
        var rows = context.Query("chain").GetProperty("chainPreview").EnumerateArray().ToArray();
        var sides = rows.Select(r => r.GetProperty("side").GetString()).ToArray();
        Assert.True(sides.Count(s => s is "Top" or "Bottom") <= 1, string.Join(",", sides));
        Assert.True(sides.Count(s => s is "Left" or "Right") <= 1, string.Join(",", sides));
        Assert.All(rows, r => Assert.Equal("chain", Assert.Single(r.GetProperty("chains").EnumerateArray()).GetProperty("kind").GetString()));
    }

    private static double[] Segments(JsonElement chain) =>
        chain.GetProperty("segments").EnumerateArray().Select(x => x.GetDouble()).ToArray();

    private static JsonElement Chain(ViewDimensionContext context, string side, string kind) =>
        context.Query("chain", side).GetProperty("chainPreview").EnumerateArray().Single()
            .GetProperty("chains").EnumerateArray().Single(c => c.GetProperty("kind").GetString() == kind);

    // A channel 70 wide and 140 high, web 8 and flanges 10 thick; mirrored, its web on the right.
    private static PartSolidGeometryInViewResult Channel(int sign) => Poly(10,
        (sign * -35, -70), (sign * 35, -70), (sign * 35, -60), (sign * -27, -60),
        (sign * -27, 60), (sign * 35, 60), (sign * 35, 70), (sign * -35, 70));

    private static double[] SectionSegments(ViewDimensionContext context, string key) =>
        context.Query("chain,chainDetails").GetProperty("chainPreview").EnumerateArray()
            .SelectMany(row => row.GetProperty("chains").EnumerateArray())
            .Single(chain => chain.GetProperty("key").GetString() == key)
            .GetProperty("segments").EnumerateArray().Select(value => value.GetDouble()).ToArray();

    [Theory]
    [InlineData(1, new[] { 8d, 62 })]
    [InlineData(-1, new[] { 62d, 8 })]
    public void AChannelSectionIsDimensionedByItsOwnFaces(int sign, double[] web)
    {
        // M.294: a UPE140 riegel, refused before as neither a rectangle nor an I profile.
        var context = Bare("SectionView", null, Channel(sign));
        Assert.Equal(web, SectionSegments(context, "Top-profile"));
        Assert.Equal(new[] { 10d, 120, 10 }, SectionSegments(context, "Left-profile"));
    }

    [Fact]
    public void AnAngleSectionIsDimensionedByItsOwnFaces()
    {
        var context = Bare("SectionView", null, Poly(10, (0, 0), (80, 0), (80, 8), (8, 8), (8, 60), (0, 60)));
        Assert.Equal(new[] { 8d, 72 }, SectionSegments(context, "Bottom-profile"));
        Assert.Equal(new[] { 8d, 52 }, SectionSegments(context, "Left-profile"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void AChannelWhoseFlangeEndsAreShorterThanARoundingIsRefused(int sign)
    {
        // Flanges 2 thick: their ends are shorter than the shortest segment, so no level
        // stands at the flange edges and the width 70 would be lost. Refused, not built without it.
        var context = Bare("SectionView", null, Poly(10,
            (sign * -35, -70), (sign * 35, -70), (sign * 35, -68), (sign * -27, -68),
            (sign * -27, 68), (sign * 35, 68), (sign * 35, 70), (sign * -35, 70)));
        var answer = context.Query("chain");
        Assert.Equal("refused", answer.GetProperty("sectionPreviewStatus").GetString());
        Assert.Contains("too short to read", answer.GetProperty("chainPreview")[0].GetProperty("chains")[0]
            .GetProperty("incompleteReason").GetString());
    }

    [Fact]
    public void ASectionWithASlantedFaceIsStillRefused()
    {
        // A channel with tapered flanges: a long face along neither axis.
        var context = Bare("SectionView", null, Poly(10, (-35, -70), (35, -70), (35, -62), (-27, -58),
            (-27, 58), (35, 62), (35, 70), (-35, 70)));
        var answer = context.Query("chain");
        Assert.Equal("refused", answer.GetProperty("sectionPreviewStatus").GetString());
        Assert.Contains("slanted face", answer.GetProperty("chainPreview")[0].GetProperty("chains")[0]
            .GetProperty("incompleteReason").GetString());
    }

    [Fact]
    public void AFinPlateHandedToASideThatIsNotBuiltIsLocatedOnItsOwnSideByBothFaces()
    {
        // M.156 section E: the plate reaches far right, so every profile point goes to the Left
        // side and the Right side is not built. The Left side keeps the plate: 95 - 10 - 95.
        var context = ISectionContext(finPlateReach: 264);
        var answer = context.Query("chainDetails", "Left,Right");
        var left = answer.GetProperty("chainPreview").EnumerateArray().Single(row => row.GetProperty("side").GetString() == "Left")
            .GetProperty("chains").EnumerateArray().Single(chain => chain.GetProperty("key").GetString() == "Left-location");
        Assert.Equal(new[] { 95d, 10, 95 }, left.GetProperty("segments").EnumerateArray().Select(value => value.GetDouble()));
        Assert.Empty(left.GetProperty("offeredOnOtherSidePartIds").EnumerateArray());
        Assert.False(answer.TryGetProperty("unlocatedYModelIds", out _));
    }

    [Fact]
    public void ATaperedPlateOnAFlangeIsLocatedByItsWideBaseInASection()
    {
        // Only its far edge (-20..20) is above the middle of the whole assembly.
        var context = Bare("SectionView", null, Poly(10, (-80, -100), (80, -100), (80, 100), (-80, 100)),
            Poly(11, (-60, 100), (60, 100), (20, 900), (-20, 900)));
        Assert.Equal(new[] { 20d, 120, 20 }, SectionSegments(context, "Top-location"));
    }

    [Theory]
    // A plate reaching far right past the top flange: the right side is not built, the plate is
    // read on the left by both faces, the one inside the profile included.
    [InlineData(80, 150, new[] { 180d, 20, 50 })]
    [InlineData(-150, -80, new[] { 50d, 20, 180 })]
    public void AKeptPlatePastAFlangeIsLocatedByBothFaces(double y0, double y1, double[] expected)
    {
        var context = ISectionContext(plates: [(10, 264, y0, y1)]);
        Assert.Contains(VerticalChains(context), segments => segments.SequenceEqual(expected));
        Assert.Empty(Unlocated(context, "Y"));
    }

    [Fact]
    public void TwoPlatesToOppositeSidesAreEachLocatedByBothFaces()
    {
        // One plate out to the left at y 40..50, one out to the right at y -30..-20: every face
        // appears in a vertical chain, whichever side reads it.
        var context = ISectionContext(plates: [(-264, -10, 40, 50), (10, 264, -30, -20)]);
        var coordinates = VerticalChains(context).Select(segments =>
            segments.Aggregate(new List<double> { -100 }, (list, segment) => { list.Add(Math.Round(list[^1] + segment, 3)); return list; }))
            .SelectMany(list => list).ToHashSet();
        Assert.Superset(new HashSet<double> { -30, -20, 40, 50 }, coordinates);
        Assert.Empty(Unlocated(context, "Y"));
    }

    private static double[][] VerticalChains(ViewDimensionContext context) =>
        context.Query("chain").GetProperty("chainPreview").EnumerateArray()
            .Where(row => row.GetProperty("side").GetString() is "Left" or "Right")
            .SelectMany(row => row.GetProperty("chains").EnumerateArray()).Select(Segments).ToArray();

    internal static ViewDimensionContext ISectionContext(bool endPlate = false, bool rakedMain = false,
        string viewType = "SectionView", double? angleShift = null, bool roundedMain = false, double scale = 10,
        double? edgeAboveFlange = null, double? insetPlateDepth = null, double? sidePlateThickness = null,
        double[]? sidePlateAxisX = null, ViewBoltGeometrySnapshot? bolts = null, double? finPlateReach = null,
        (double X0, double X1, double Y0, double Y1)[]? plates = null)
    {
        var main = rakedMain
            ? Poly(10, (-80, -100), (80, -100), (70, 100), (-80, 100))
            : roundedMain
            ? Poly(10, (-80, -100), (80, -100), (80, -90), (20, -90),
                (10, -80), (10, 80), (20, 90), (80, 90), (80, 100), (-80, 100),
                (-80, 90), (-20, 90), (-10, 80), (-10, -80), (-20, -90), (-80, -90))
            : Poly(10, (-80, -100), (80, -100), (80, -90), (10, -90),
                (10, 90), (80, 90), (80, 100), (-80, 100), (-80, 90),
                (-10, 90), (-10, -90), (-80, -90));
        var parts = new Dictionary<int, PartSolidGeometryInViewResult> { [10] = main };
        var included = new List<PartRoleInView> {
            new(10, "P10", "P", new PartRoleResult(PartRole.Included, "included", "test"), true)
        };
        if (endPlate)
        {
            parts.Add(11, Solid(11, -130, 130, -170, 170));
            included.Add(new PartRoleInView(11, "P11", "P", new PartRoleResult(PartRole.Included, "included", "test"), false));
        }
        if (angleShift is { } shift)
        {
            parts.Add(12, Solid(12, 30, 35, 110, 120));
            parts.Add(13, Solid(13, 30 + shift, 35 + shift, 110, 120));
            included.Add(new PartRoleInView(12, "P12", "P", new PartRoleResult(PartRole.Included, "included", "test"), false));
            included.Add(new PartRoleInView(13, "P13", "P", new PartRoleResult(PartRole.Included, "included", "test"), false));
        }
        if (edgeAboveFlange is { } edge)
        {
            parts.Add(14, Solid(14, 30, 35, 90 + edge, 95));
            included.Add(new PartRoleInView(14, "P14", "P", new PartRoleResult(PartRole.Included, "included", "test"), false));
        }
        if (sidePlateThickness is { } thickness)
        {
            // A plate beside the profile, 80 out from the flange and 100 high about the axis.
            var plate = Solid(16, -160, -80, -50, 50);
            plate.Solid.Vertices[2].Point[2] = thickness;
            plate.Solid.Vertices[3].Point[2] = thickness;
            if (sidePlateAxisX != null) { plate.AxisX = sidePlateAxisX; plate.AxisY = [0, 1, 0]; }
            parts.Add(16, plate);
            included.Add(new PartRoleInView(16, "P16", "P", new PartRoleResult(PartRole.Included, "included", "test"), false));
        }
        if (finPlateReach is { } reach)
        {
            // A fin plate 10 thick standing out of the web to the right, past the flange edges.
            parts.Add(17, Solid(17, 10, reach, -5, 5));
            included.Add(new PartRoleInView(17, "P17", "P", new PartRoleResult(PartRole.Included, "included", "test"), false));
        }
        foreach (var (plate, index) in (plates ?? []).Select((plate, index) => (plate, index)))
        {
            parts.Add(20 + index, Solid(20 + index, plate.X0, plate.X1, plate.Y0, plate.Y1));
            included.Add(new PartRoleInView(20 + index, "P" + (20 + index), "P", new PartRoleResult(PartRole.Included, "included", "test"), false));
        }
        if (insetPlateDepth is { } depth)
        {
            // As wide as the profile and 12 short of each flange face; 2 from the inner flange faces.
            var plate = Solid(15, -80, 80, -88, 88);
            foreach (var vertex in plate.Solid.Vertices) vertex.Point[2] = depth;
            parts.Add(15, plate);
            included.Add(new PartRoleInView(15, "P15", "P", new PartRoleResult(PartRole.Included, "included", "test"), false));
        }
        var outline = TeklaDrawingAssemblyOutlineApi.Build(7, parts.Keys, new Solids(parts));
        return new ViewDimensionContext(7, scale, new StructuralOutline(outline, included, [], [], [], [], parts.Keys.ToArray()),
            [], new { drawingGuid = "test" }, new { viewType }, bolts);
    }

    [Fact]
    public void ATaperedGussetIsLocatedByItsWideBase()
    {
        var context = Context(170, extraPolygons: [(16, [(400d, 76d), (600d, 76d), (550d, 900d), (450d, 900d)])]);
        var chain = DimensionChainPreview.Build(context.SteelCatalogForTests(), DimensionChainSide.Top, [10], 3, faceOnPartIds: [16])[0];
        // 400 and 600 are the base on the beam, 450 and 550 the far edge.
        var points = context.ResolvePointIds(chain.PointIds, "horizontal", usePanelReference: false);
        Assert.Equal(new[] { -20d, 400, 450, 550, 600, 1010 },
            Enumerable.Range(0, points.Length / 3).Select(i => Math.Round(points[3 * i], 6)));
    }

    [Fact]
    public void AGussetPastTheEndPlateGetsTheOverallAcrossTheMainPart()
    {
        Assert.Equal(new[] { 1070d }, Numbers(PreviewChain(Context(170, farGusset: true), "Left-overall")));
        var covered = PreviewChain(Context(170), "Left-overall");
        Assert.True(covered.GetProperty("incomplete").GetBoolean());
        Assert.Contains("already spans", covered.GetProperty("note").GetString());
    }

    private static JsonElement PreviewChain(ViewDimensionContext context, string key) =>
        context.Query("chain", ruleSet: "steel").GetProperty("chainPreview").EnumerateArray()
            .SelectMany(row => row.GetProperty("chains").EnumerateArray())
            .Single(chain => chain.GetProperty("key").GetString() == key);

    private static double[] Numbers(JsonElement chain) =>
        chain.GetProperty("segments").EnumerateArray().Select(value => value.GetDouble()).ToArray();

    internal static ViewDimensionContext Context(double rightHalfHeight, string viewType = "BackView",
        bool secondMain = false, bool closeRib = false, bool unclassified = false, bool unread = false,
        bool rakedEnd = false, bool upperPlate = false, bool tallEnd = false, bool crossingPlate = false, bool edgeOnPlate = false, bool midEnd = false, bool farGusset = false,
        double[]? viewFrame = null, (double X0, double X1)? extraRib = null, ViewBoltGeometrySnapshot? bolts = null,
        (int Id, double X0, double X1, double Y0, double Y1)[]? extraParts = null,
        (int Id, (double, double)[] Points)[]? extraPolygons = null, BoltChainSettings? boltSettings = null,
        object? shortening = null)
    {
        var parts = new Dictionary<int, PartSolidGeometryInViewResult> {
            [10] = Solid(10, 0, 1000, -76, 76),
            [11] = Solid(11, -20, 0, -170, 170),
            [12] = Solid(12, 200, 210, -66, 66),
            [13] = Solid(13, 1000, 1010, -rightHalfHeight, rightHalfHeight)
        };
        if (closeRib) parts[15] = Solid(15, 201.5, 206, -66, 66);
        if (extraRib is { } rib) { parts[15] = Solid(15, rib.X0, rib.X1, -66, 66); closeRib = true; }
        if (upperPlate) parts[16] = Solid(16, 500, 510, 20, 120);
        if (crossingPlate) parts[16] = Solid(16, 500, 510, -20, 80);
        if (edgeOnPlate) parts[16] = Solid(16, 500, 510, -0.001, 0.001);
        if (farGusset) parts[16] = Solid(16, 400, 600, 76, 900);
        if (midEnd) parts[11] = Solid(11, -20, 0, -76, 214);
        if (tallEnd) parts[11] = Solid(11, -20, 0, -170, 1000);
        if (rakedEnd)
        {
            parts.Remove(13);
            parts[10] = Poly(10, (0, -76), (1000, -76), (950, 76), (0, 76));
        }
        var ids = closeRib ? new[] { 10, 11, 12, 13, 15 } : new[] { 10, 11, 12, 13 };
        if (rakedEnd) ids = ids.Where(id => id != 13).ToArray();
        if (upperPlate || crossingPlate || edgeOnPlate || farGusset) ids = ids.Append(16).ToArray();
        foreach (var extra in extraParts ?? []) parts[extra.Id] = Solid(extra.Id, extra.X0, extra.X1, extra.Y0, extra.Y1);
        ids = ids.Concat((extraParts ?? []).Select(extra => extra.Id)).ToArray();
        foreach (var polygon in extraPolygons ?? []) parts[polygon.Id] = Poly(polygon.Id, polygon.Points);
        ids = ids.Concat((extraPolygons ?? []).Select(polygon => polygon.Id)).ToArray();
        var outline = TeklaDrawingAssemblyOutlineApi.Build(7, ids, new Solids(parts));
        var role = new PartRoleResult(PartRole.Included, "included", "test");
        var structural = new StructuralOutline(outline,
            (new[] { new PartRoleInView(10, "P10", "P", role, true), new(11, "P11", "P", role, false),
             new(12, "P12", "P", role, secondMain), new(13, "P13", "P", role, false) })
                .Where(p => !rakedEnd || p.ModelId != 13).Concat(upperPlate || crossingPlate || edgeOnPlate || farGusset ? [new PartRoleInView(16, "P16", "P", role, false)] : []).Concat(closeRib ? [new PartRoleInView(15, "P15", "P", role, false)] : [])
                .Concat((extraParts ?? []).Select(extra => new PartRoleInView(extra.Id, "P" + extra.Id, "P", role, false)))
                .Concat((extraPolygons ?? []).Select(polygon => new PartRoleInView(polygon.Id, "P" + polygon.Id, "P", role, false))).ToArray(),
            [], unclassified ? [new PartRoleInView(14, "P14", "P", role, false)] : [],
            unread ? [new UnreadPart(14, "property read failed")] : [], [], ids);
        return new ViewDimensionContext(7, 10, structural, [], new { drawingGuid = "test" }, new { viewType, viewFrame, shortening }, bolts, boltSettings);
    }

    // A view of the given parts only, the first one the main part.
    internal static ViewDimensionContext Bare(string viewType, ViewBoltGeometrySnapshot? bolts,
        params PartSolidGeometryInViewResult[] parts) => Framed(viewType, bolts, null, parts);

    // As Bare, with a view frame [minX, minY, maxX, maxY].
    internal static ViewDimensionContext Framed(string viewType, ViewBoltGeometrySnapshot? bolts, double[]? viewFrame,
        params PartSolidGeometryInViewResult[] parts)
    {
        var ids = parts.Select(part => part.ModelId).ToArray();
        var role = new PartRoleResult(PartRole.Included, "included", "test");
        var structural = new StructuralOutline(
            TeklaDrawingAssemblyOutlineApi.Build(7, ids, new Solids(parts.ToDictionary(part => part.ModelId))),
            parts.Select((part, index) => new PartRoleInView(part.ModelId, "P" + part.ModelId, "P", role, index == 0)).ToArray(),
            [], [], [], [], ids);
        // Scale 1:10.
        return new ViewDimensionContext(7, 10, structural, [], new { drawingGuid = "test" },
            new { viewType, viewFrame }, bolts);
    }

    internal static PartSolidGeometryInViewResult Solid(int id, double x0, double x1, double y0, double y1) =>
        Poly(id, (x0, y0), (x1, y0), (x1, y1), (x0, y1));

    internal static PartSolidGeometryInViewResult Poly(int id, params (double, double)[] points)
    {
        var geometry = new PartSolidGeometryInViewResult { Success = true, ModelId = id, ViewId = 7 };
        for (var i = 0; i < points.Length; i++)
            geometry.Solid.Vertices.Add(new PartVertexGeometry { Index = i, Point = [points[i].Item1, points[i].Item2, 0] });
        var face = new PartFaceGeometry { Index = 0, Normal = [0, 0, 1] };
        face.Loops.Add(new PartLoopGeometry { Index = 0, VertexIndexes = Enumerable.Range(0, points.Length).ToList() });
        geometry.Solid.Faces.Add(face);
        return geometry;
    }

    private sealed class Solids(Dictionary<int, PartSolidGeometryInViewResult> parts) : IDrawingPartSolidGeometryApi
    {
        public PartSolidGeometryInViewResult GetPartSolidGeometryInView(int viewId, int modelId) => parts[modelId];
    }
}
