using System.Collections.Generic;
using TeklaMcpServer.Api.Drawing;
using TeklaMcpServer.Api.Drawing.ViewLayout;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class TeklaDrawingViewApiLayoutTests
{
    [Fact]
    public void FormatEstimateFitFailureDecision_IncludesStageCountsAndConflictDetails()
    {
        var decision = new TeklaDrawingViewApi.EstimateFitFailureDecision(
            stage: "candidate-reject",
            candidateScale: 20,
            fits: false,
            oversizeConflicts: new List<DrawingFitConflict>
            {
                new()
                {
                    ViewId = 10,
                    ViewType = "FrontView",
                    AttemptedZone = "sheet",
                    Conflicts = new List<DrawingFitConflictItem>
                    {
                        new() { Type = "sheet-oversize", Target = "usable=100.0x80.0;view=120.0x90.0" }
                    }
                }
            },
            diagnosedConflicts: new List<DrawingFitConflict>
            {
                new()
                {
                    ViewId = 20,
                    ViewType = "SectionView",
                    AttemptedZone = "Top",
                    BBoxMinX = 10,
                    BBoxMinY = 20,
                    BBoxMaxX = 40,
                    BBoxMaxY = 60,
                    Conflicts = new List<DrawingFitConflictItem>
                    {
                        new() { Type = "intersects_view", OtherViewId = 99, Target = "n/a" }
                    }
                }
            });

        var text = TeklaDrawingViewApi.FormatEstimateFitFailureDecision(decision);

        Assert.Contains("stage=candidate-reject", text);
        Assert.Contains("candidate=1:20", text);
        Assert.Contains("fits=0", text);
        Assert.Contains("oversizeConflicts=1", text);
        Assert.Contains("diagnosedConflicts=1", text);
        Assert.Contains("source=oversize view=10:FrontView zone=sheet", text);
        Assert.Contains("conflict=sheet-oversize:other=n/a:target=usable=100.0x80.0;view=120.0x90.0", text);
        Assert.Contains("source=diagnosed view=20:SectionView zone=Top bbox=[10.00,20.00,40.00,60.00]", text);
        Assert.Contains("conflict=intersects_view:other=99:target=n/a", text);
    }

    [Fact]
    public void FormatEstimateFitFailureDecision_UsesEmptyConflictListsByDefault()
    {
        var decision = new TeklaDrawingViewApi.EstimateFitFailureDecision(
            stage: "keep-current-scales",
            candidateScale: 50,
            fits: false,
            oversizeConflicts: null,
            diagnosedConflicts: null);

        var text = TeklaDrawingViewApi.FormatEstimateFitFailureDecision(decision);

        Assert.Contains("stage=keep-current-scales", text);
        Assert.Contains("candidate=1:50", text);
        Assert.Contains("oversizeConflicts=0", text);
        Assert.Contains("diagnosedConflicts=0", text);
    }

    [Theory]
    [InlineData(SectionPlacementSide.Top, 60, 40, 70, 20, 5, true)]
    [InlineData(SectionPlacementSide.Top, 60, 40, 60, 20, 5, false)]
    [InlineData(SectionPlacementSide.Right, 60, 40, 20, 50, 5, true)]
    [InlineData(SectionPlacementSide.Right, 60, 40, 20, 45, 5, false)]
    internal void IsOversizedStandardSectionScaleDriver_MatchesStage3Policy(
        SectionPlacementSide placementSide,
        double baseWidth,
        double baseHeight,
        double sectionWidth,
        double sectionHeight,
        double gap,
        bool expected)
    {
        Assert.Equal(
            expected,
            TeklaDrawingViewApi.IsOversizedStandardSectionScaleDriver(
                placementSide,
                baseWidth,
                baseHeight,
                sectionWidth,
                sectionHeight,
                gap));
    }

    [Theory]
    [InlineData(ViewSemanticKind.BaseProjected, true)]
    [InlineData(ViewSemanticKind.Section, true)]
    [InlineData(ViewSemanticKind.Detail, false)]
    [InlineData(ViewSemanticKind.Other, false)]
    internal void IsUniformScaleDriverKind_ExcludesOtherViews(
        ViewSemanticKind semanticKind,
        bool expected)
    {
        Assert.Equal(expected, TeklaDrawingViewApi.IsUniformScaleDriverKind(semanticKind));
    }

    [Fact]
    public void ProbeDetailPlacement_UsesStableCrossBandDegradedReason()
    {
        var decision = BaseProjectedDrawingArrangeStrategy.ProbeDetailPlacement(
            ownerRect: new ReservedRect(40, 40, 80, 80),
            detailWidth: 20,
            detailHeight: 10,
            offset: 10,
            freeMinX: 0,
            freeMaxX: 200,
            freeMinY: 0,
            freeMaxY: 200,
            occupied: new[]
            {
                new ReservedRect(40, 40, 80, 80),
                new ReservedRect(0, 85, 85, 200),
                new ReservedRect(85, 35, 200, 200)
            },
            anchorX: 100,
            anchorY: 100);

        Assert.True(decision.Success);
        Assert.Equal("cross-band", decision.DegradedReason);
    }

    [Fact]
    public void ToPlannedCoordinate_FollowsTheOwnerToItsPlannedOriginAndScale()
    {
        // A point 40 mm right of the origin at 1:20 is 20 mm away at 1:40.
        Assert.Equal(320, TeklaDrawingViewApi.ToPlannedCoordinate(140, 100, 20, 300, 40), 6);
        Assert.Equal(140, TeklaDrawingViewApi.ToPlannedCoordinate(140, 100, 20, 100, 20), 6);
    }

    [Fact]
    public void WithOrigin_CopiesEverythingButTheOrigin()
    {
        var source = new ArrangedView
        {
            Id = 7, ViewType = "SectionView", OriginX = 1, OriginY = 2, PreferredPlacementSide = "Left",
            ActualPlacementSide = "Right", PlacementFallbackUsed = true, LayoutMargin = 5, LayoutGap = 4
        };

        var moved = source.WithOrigin(10, 20);

        Assert.Equal((10.0, 20.0), (moved.OriginX, moved.OriginY));
        Assert.Equal((1.0, 2.0), (source.OriginX, source.OriginY));
        Assert.Equal((7, "SectionView", "Left", "Right", true), (moved.Id, moved.ViewType, moved.PreferredPlacementSide, moved.ActualPlacementSide, moved.PlacementFallbackUsed));
        Assert.Equal((5.0, 4.0), (moved.LayoutMargin, moved.LayoutGap));
    }
}
