using System.Linq;
using System.Collections.Generic;
using TeklaMcpServer.Api.Drawing;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class DimensionSnapshotProjectionTests
{
    [Fact]
    public void ProjectDimensionSnapshotToReadModel_PreservesSnapshotSemantics()
    {
        var snapshot = new TeklaDimensionSetSnapshot
        {
            Id = 42,
            Type = "StraightDimensionSet",
            TeklaDimensionType = "Absolute",
            ViewId = 17,
            ViewType = "FrontView",
            ViewScale = 20.0,
            Orientation = "horizontal",
            Distance = -12.5,
            DirectionX = 1.0,
            DirectionY = 0.0,
            TopDirection = -1,
            Bounds = Bounds(1, 2, 3, 4),
            ReferenceLine = Line(10, 20, 30, 20),
            SourceKind = DimensionSourceKind.Part,
            GeometryKind = DimensionGeometryKind.Horizontal,
            ClassifiedDimensionType = DimensionType.Horizontal
        };

        snapshot.MeasuredPoints.Add(Point(100, 200, 0));
        snapshot.MeasuredPoints.Add(Point(300, 200, 1));
        snapshot.SourceReferences.Add(new DimensionSourceReference
        {
            SourceKind = DimensionSourceKind.Part,
            DrawingObjectId = 501,
            ModelId = 9001
        });
        snapshot.Segments.Add(new TeklaDimensionSegmentSnapshot
        {
            Id = 1001,
            StartX = 100,
            StartY = 200,
            EndX = 300,
            EndY = 200,
            Distance = -12.5,
            DirectionX = 1.0,
            DirectionY = 0.0,
            TopDirection = -1,
            Bounds = Bounds(100, 190, 300, 210),
            TextBounds = Bounds(180, 205, 220, 215),
            DimensionLine = Line(100, 220, 300, 220),
            LeadLineMain = Line(100, 200, 100, 220),
            LeadLineSecond = Line(300, 200, 300, 220)
        });

        var info = TeklaDrawingDimensionsApi.ProjectDimensionSnapshotToReadModel(snapshot);

        Assert.Equal(snapshot.Id, info.Id);
        Assert.Equal(snapshot.Type, info.Type);
        Assert.Equal(snapshot.TeklaDimensionType, info.DimensionType);
        Assert.Equal(snapshot.ViewId, info.ViewId);
        Assert.Equal(snapshot.ViewType, info.ViewType);
        Assert.Equal(snapshot.ViewScale, info.ViewScale);
        Assert.Equal(snapshot.Orientation, info.Orientation);
        Assert.Equal(snapshot.Distance, info.Distance);
        Assert.Equal(snapshot.DirectionX, info.DirectionX);
        Assert.Equal(snapshot.DirectionY, info.DirectionY);
        Assert.Equal(snapshot.TopDirection, info.TopDirection);
        Assert.Equal(snapshot.SourceKind, info.SourceKind);
        Assert.Equal(snapshot.GeometryKind, info.GeometryKind);
        Assert.Equal(snapshot.ClassifiedDimensionType, info.ClassifiedDimensionType);
        var source = Assert.Single(info.SourceReferences);
        Assert.Equal(DimensionSourceKind.Part, source.SourceKind);
        Assert.Equal(501, source.DrawingObjectId);
        Assert.Equal(9001, source.ModelId);
        Assert.Equal(snapshot.MeasuredPoints.Count, info.MeasuredPoints.Count);

        var segment = Assert.Single(info.Segments);
        Assert.Equal(1001, segment.Id);
        Assert.Equal(100, segment.StartX);
        Assert.Equal(300, segment.EndX);
        Assert.NotNull(segment.TextBounds);
        Assert.NotNull(segment.DimensionLine);
        Assert.NotNull(segment.LeadLineMain);
        Assert.NotNull(segment.LeadLineSecond);
    }

    [Fact]
    public void BuildDimensionSnapshotFingerprint_IgnoresInputOrder()
    {
        var first = CreateSnapshot(20, 2002, 2001);
        var second = CreateSnapshot(10, 1002, 1001);

        var fingerprintA = TeklaDrawingDimensionsApi.BuildDimensionSnapshotFingerprint([first, second]);
        var fingerprintB = TeklaDrawingDimensionsApi.BuildDimensionSnapshotFingerprint([second, first]);

        Assert.Equal(fingerprintA, fingerprintB);
    }

    [Fact]
    public void BuildGroups_FromSnapshots_UsesSnapshotPathWithoutReadModelProjection()
    {
        var snapshot = new TeklaDimensionSetSnapshot
        {
            Id = 42,
            ViewId = 10,
            ViewType = "FrontView",
            ViewScale = 15,
            TeklaDimensionType = "Absolute",
            Orientation = "horizontal",
            Distance = 20,
            DirectionX = 1,
            DirectionY = 0,
            TopDirection = -1,
            SourceKind = DimensionSourceKind.Part,
            GeometryKind = DimensionGeometryKind.Horizontal,
            ClassifiedDimensionType = DimensionType.Horizontal,
            ReferenceLine = Line(0, -20, 100, -20)
        };

        snapshot.MeasuredPoints.Add(Point(0, 0, 0));
        snapshot.MeasuredPoints.Add(Point(100, 0, 1));
        snapshot.SourceReferences.Add(new DimensionSourceReference
        {
            SourceKind = DimensionSourceKind.Part,
            DrawingObjectId = 5001,
            ModelId = 101
        });
        snapshot.Segments.Add(new TeklaDimensionSegmentSnapshot
        {
            Id = 4201,
            StartX = 0,
            StartY = 0,
            EndX = 100,
            EndY = 0,
            Distance = 20,
            DirectionX = 1,
            DirectionY = 0,
            TopDirection = -1,
            DimensionLine = Line(0, -20, 100, -20),
            LeadLineMain = Line(0, 0, 0, -20),
            LeadLineSecond = Line(100, 0, 100, -20),
            TextBounds = Bounds(35, -28, 65, -18)
        });

        var group = Assert.Single(DimensionGroupFactory.BuildGroups([snapshot]));
        var item = Assert.Single(group.DimensionList);

        Assert.Equal(42, item.DimensionId);
        Assert.Equal(15, item.ViewScale);
        Assert.Equal("horizontal", item.Orientation);
        var source = Assert.Single(item.SourceReferences);
        Assert.Equal(5001, source.DrawingObjectId);
        Assert.Equal(101, source.ModelId);
        Assert.Equal(2, item.MeasuredPoints.Count);
        Assert.Single(item.Segments);
    }

    private static TeklaDimensionSetSnapshot CreateSnapshot(int id, params int[] segmentIds)
    {
        var snapshot = new TeklaDimensionSetSnapshot
        {
            Id = id,
            Distance = 15.25,
            ReferenceLine = Line(id, 0, id + 10, 0)
        };

        foreach (var segmentId in segmentIds)
        {
            snapshot.Segments.Add(new TeklaDimensionSegmentSnapshot
            {
                Id = segmentId,
                StartX = segmentId,
                EndX = segmentId + 1
            });
        }

        return snapshot;
    }

    [Fact]
    public void BuildGroups_KeepsAChainNextToASingleDimensionInTheSameRow()
    {
        // Point order runs against the segments, as it does for Tekla sets drawn left to right.
        var groups = DimensionGroupFactory.BuildGroups(
        [
            CreateRowSnapshot(1, 0, 500, 1000),
            CreateRowSnapshot(2, 1000, 2000)
        ]);

        var ids = groups.SelectMany(static group => group.DimensionList).Select(static item => item.DimensionId).OrderBy(static id => id);
        Assert.Equal([1, 2], ids);
    }

    private static TeklaDimensionSetSnapshot CreateRowSnapshot(int id, params double[] xs)
    {
        const double lineY = 200;
        var snapshot = new TeklaDimensionSetSnapshot
        {
            Id = id,
            ViewId = 10,
            ViewType = "FrontView",
            ViewScale = 1,
            TeklaDimensionType = "Relative",
            Orientation = "horizontal",
            Distance = lineY,
            DirectionX = 1,
            TopDirection = 1,
            SourceKind = DimensionSourceKind.Part,
            GeometryKind = DimensionGeometryKind.Horizontal,
            ClassifiedDimensionType = DimensionType.Horizontal,
            ReferenceLine = Line(xs[0], lineY, xs[^1], lineY)
        };

        for (var i = 0; i < xs.Length; i++)
            snapshot.MeasuredPoints.Add(Point(xs[xs.Length - 1 - i], 0, i));

        for (var i = 0; i + 1 < xs.Length; i++)
        {
            snapshot.Segments.Add(new TeklaDimensionSegmentSnapshot
            {
                Id = (id * 100) + i,
                StartX = xs[i],
                EndX = xs[i + 1],
                Distance = lineY,
                DirectionX = 1,
                TopDirection = 1,
                DimensionLine = Line(xs[i], lineY, xs[i + 1], lineY),
                LeadLineMain = Line(xs[i], 0, xs[i], lineY),
                LeadLineSecond = Line(xs[i + 1], 0, xs[i + 1], lineY)
            });
        }

        return snapshot;
    }
}
