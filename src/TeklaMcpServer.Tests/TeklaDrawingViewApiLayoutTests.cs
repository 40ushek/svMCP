using System.Collections.Generic;
using TeklaMcpServer.Api.Drawing;
using TeklaMcpServer.Api.Drawing.ViewLayout;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class TeklaDrawingViewApiLayoutTests
{
    [Fact]
    public void FormatFitConflicts_NamesEachViewAndWhatIsInItsWay()
    {
        var text = TeklaDrawingViewApi.FormatFitConflicts(new List<DrawingFitConflict>
        {
            new()
            {
                ViewId = 20,
                ViewType = "SectionView",
                AttemptedZone = "Top",
                Conflicts = new List<DrawingFitConflictItem>
                {
                    new() { Type = "intersects_view", OtherViewId = 99, Target = "view" }
                }
            }
        });

        Assert.Equal(" | view=20:SectionView zone=Top conflict=intersects_view:other=99:target=view", text);
        Assert.Equal(string.Empty, TeklaDrawingViewApi.FormatFitConflicts(null));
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
    [InlineData(ViewSemanticKind.Model3D, false)]
    [InlineData(ViewSemanticKind.Detail, false)]
    [InlineData(ViewSemanticKind.Other, false)]
    internal void IsUniformScaleDriverKind_ExcludesOtherViews(
        ViewSemanticKind semanticKind,
        bool expected)
    {
        Assert.Equal(expected, TeklaDrawingViewApi.IsUniformScaleDriverKind(semanticKind));
    }
}
