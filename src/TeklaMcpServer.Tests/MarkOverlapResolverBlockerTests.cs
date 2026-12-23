using TeklaMcpServer.Api.Algorithms.Marks;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class MarkOverlapResolverBlockerTests
{
    /// <summary>The free mark overlaps a fixed one and would go right, where the blocker stands.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Resolve_DoesNotPushMarkIntoFixedBlocker(bool placedMarks, bool alongAxis)
    {
        (double, double)? axis = alongAxis ? (1, 0) : null;
        MarkLayoutPlacement[] marks =
        [
            Placement(1, 0, 0, 20, 10, axis: axis, canMove: false, withCorners: true),
            Placement(2, 5, 0, 20, 10, axis: axis, withCorners: true)
        ];
        var options = new MarkLayoutOptions
        {
            Gap = 1.0,
            FixedTextBoxPolygons = [Rectangle(20, -10, 60, 10)],
            MaxResolverIterations = 5
        };

        var resolver = new MarkOverlapResolver();
        var result = placedMarks
            ? resolver.ResolvePlacedMarks(marks, options, out _)
            : resolver.Resolve(marks, options, out _);

        Assert.True(result[1].X + 10.0 <= 20.0 + 0.01, $"The free mark was pushed into the blocker: X={result[1].X}");
    }

    [Fact]
    public void Resolve_DoesNotPullDistantLeaderMarkTowardsItsAnchor()
    {
        var resolved = new MarkOverlapResolver().Resolve(
            [
                Placement(1, 200, 0, 10, 10, canMove: false, withCorners: true),
                Placement(2, 205, 0, 10, 10, anchor: (0, 0), leader: true, withCorners: true)
            ],
            new MarkLayoutOptions { Gap = 1.0, MaxDistanceFromAnchor = 40.0 },
            out _);

        Assert.True(resolved[1].X >= 205 - 0.001);
    }

    [Fact]
    public void AxisSeparation_SingleMovableMark_ClearsOverlapInOneStep()
    {
        var length = System.Math.Sqrt((0.9 * 0.9) + (0.436 * 0.436));
        var movable = Placement(1, 0, 0, 10, 10, axis: (0.9 / length, -0.436 / length), withCorners: true);
        var blocked = Placement(2, 6, 8, 10, 10, axis: (1, 0), canMove: false, withCorners: true);

        Assert.True(AxisMarkPairSeparation.TryCompute(
            AxisMarkPairSeparationMark.FromPlacement(movable),
            AxisMarkPairSeparationMark.FromPlacement(blocked),
            1.0,
            out var separation));

        movable.X += separation.DeltaAx;
        movable.Y += separation.DeltaAy;
        Assert.False(MarkOverlapResolver.Overlaps(movable, blocked));
    }
}
