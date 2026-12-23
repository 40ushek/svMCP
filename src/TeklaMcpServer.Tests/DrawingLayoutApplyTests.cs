using System.Collections.Generic;
using TeklaMcpServer.Api.Drawing;
using TeklaMcpServer.Api.Drawing.ViewLayout;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class DrawingLayoutApplyTests
{
    private static readonly Dictionary<int, double> CurrentScales = new() { [7] = 20 };

    [Fact]
    public void BuildMoves_TakesOriginAndScaleOfEachView()
    {
        var move = Assert.Single(DrawingLayoutApply.BuildMoves(new DrawingLayoutCandidateEvaluation
        {
            Candidate = new DrawingLayoutCandidate
            {
                Views = [new DrawingLayoutCandidateView { Id = 7, OriginX = 15, OriginY = 10, Scale = 20 }]
            }
        }));

        Assert.Equal((7, 15.0, 10.0, 20.0), (move.ViewId, move.TargetOriginX, move.TargetOriginY, move.Scale));
    }

    [Fact]
    public void BuildMoves_GivesNothing_WhenNoLayoutWasSelected()
        => Assert.Empty(DrawingLayoutApply.BuildMoves(null));

    [Theory]
    [InlineData(7, 20, false, null)]
    [InlineData(7, 20.005, false, null)]
    [InlineData(7, 25, false, "scale-changed")]
    [InlineData(7, 25, true, null)]
    [InlineData(8, 20, true, "missing-view")]
    public void FindObstacle_StopsOnAMissingViewOrAForbiddenScaleChange(
        int viewId, double scale, bool allowScaleChanges, string? expected)
        => Assert.Equal(expected, DrawingLayoutApply.FindObstacle(
            [new DrawingLayoutMove { ViewId = viewId, Scale = scale }], CurrentScales, allowScaleChanges));
}
