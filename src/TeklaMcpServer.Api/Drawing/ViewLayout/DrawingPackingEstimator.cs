using System.Collections.Generic;
using System.Linq;
using TeklaMcpServer.Api.Algorithms.Packing;
using TeklaMcpServer.Api.Drawing;

namespace TeklaMcpServer.Api.Drawing.ViewLayout;

internal static class DrawingPackingEstimator
{
    public sealed class RelaxedPackingResult
    {
        public bool Fits { get; set; }
        public string Order { get; set; } = string.Empty;
        public MaxRectsHeuristic Heuristic { get; set; }
        public int Attempts { get; set; }
        public int FrameCount { get; set; }
        public int ReservedAreaCount { get; set; }
        public double AvailableWidth { get; set; }
        public double AvailableHeight { get; set; }
    }

    public static bool FitsShelfPacking(IReadOnlyList<(double w, double h)> frames, double availableWidth, double availableHeight, double gap)
    {
        if (availableWidth <= 0 || availableHeight <= 0)
            return false;

        double curX = 0;
        double curY = availableHeight;
        double rowH = 0;

        foreach (var (w, h) in frames.OrderByDescending(f => f.h))
        {
            if (curX + w > availableWidth && curX > 0)
            {
                curX = 0;
                curY -= rowH + gap;
                rowH = 0;
            }

            if (w > availableWidth || curY - h < 0)
                return false;

            curX += w + gap;
            if (h > rowH)
                rowH = h;
        }

        return true;
    }

    public static RelaxedPackingResult CheckRelaxedMaxRectsFit(
        IReadOnlyList<(double w, double h)> frames,
        double sheetWidth,
        double sheetHeight,
        double margin,
        double gap,
        IReadOnlyList<ReservedRect> reservedAreas)
    {
        var availableWidth = sheetWidth - (2 * margin);
        var availableHeight = sheetHeight - (2 * margin);
        var result = new RelaxedPackingResult
        {
            FrameCount = frames.Count,
            ReservedAreaCount = reservedAreas.Count,
            AvailableWidth = availableWidth,
            AvailableHeight = availableHeight
        };

        if (availableWidth <= 0 || availableHeight <= 0)
            return result;

        var orders = CreatePackingOrders(frames);
        var heuristics = new[]
        {
            MaxRectsHeuristic.BestAreaFit,
            MaxRectsHeuristic.BestShortSideFit,
            MaxRectsHeuristic.BestLongSideFit
        };

        foreach (var order in orders)
        {
            foreach (var heuristic in heuristics)
            {
                result.Attempts++;
                if (!FitsMaxRectsOrdered(
                        order.Frames,
                        availableWidth,
                        availableHeight,
                        gap,
                        heuristic,
                        CreateBlockedRectangles(
                            new ReservedRect(margin, margin, sheetWidth - margin, sheetHeight - margin),
                            reservedAreas,
                            gap)))
                {
                    continue;
                }

                result.Fits = true;
                result.Order = order.Name;
                result.Heuristic = heuristic;
                return result;
            }
        }

        return result;
    }

    private static bool FitsMaxRectsOrdered(
        IReadOnlyList<(double w, double h)> frames,
        double availableWidth,
        double availableHeight,
        double gap,
        MaxRectsHeuristic heuristic,
        IEnumerable<PackedRectangle> blockedRectangles)
    {
        var packer = new MaxRectsBinPacker(
            availableWidth + gap,
            availableHeight + gap,
            allowRotation: false,
            blockedRectangles: blockedRectangles);

        foreach (var (w, h) in frames)
        {
            if (!packer.TryInsert(w + gap, h + gap, heuristic, out _))
                return false;
        }

        return true;
    }

    private static IReadOnlyList<(string Name, IReadOnlyList<(double w, double h)> Frames)> CreatePackingOrders(
        IReadOnlyList<(double w, double h)> frames)
        => new[]
        {
            (Name: "area-desc", Frames: (IReadOnlyList<(double w, double h)>)frames.OrderByDescending(f => f.w * f.h).ToList()),
            (Name: "width-desc", Frames: frames.OrderByDescending(f => f.w).ToList()),
            (Name: "height-desc", Frames: frames.OrderByDescending(f => f.h).ToList()),
            (Name: "input-order", Frames: frames.ToList())
        };

    /// <summary>
    /// Converts obstacles (sheet coordinates) to packer rectangles (origin at the top left of <paramref name="bin"/>, Y down).
    /// Items packed with a trailing gap already keep it from obstacles on their right and below, and the packer's
    /// bin is larger by that gap, so obstacles just outside <paramref name="bin"/> on those sides still count;
    /// pass <paramref name="itemsCarryGap"/> = false for items inserted at their own size.
    /// </summary>
    internal static IEnumerable<PackedRectangle> CreateBlockedRectangles(
        ReservedRect bin,
        IEnumerable<ReservedRect> obstacles,
        double gap,
        bool itemsCarryGap = true)
    {
        var coveredGap = itemsCarryGap ? 0.0 : gap;
        var trailingGap = gap - coveredGap;
        foreach (var area in obstacles)
        {
            var minX = System.Math.Max(bin.MinX, area.MinX - coveredGap);
            var maxX = System.Math.Min(bin.MaxX + trailingGap, area.MaxX + gap);
            var minY = System.Math.Max(bin.MinY - trailingGap, area.MinY - gap);
            var maxY = System.Math.Min(bin.MaxY, area.MaxY + coveredGap);

            if (maxX <= minX || maxY <= minY)
                continue;

            yield return new PackedRectangle(minX - bin.MinX, bin.MaxY - maxY, maxX - minX, maxY - minY);
        }
    }

    internal static ReservedRect GetUsableArea(DrawingArrangeContext context)
        => new(context.Margin, context.Margin, context.SheetWidth - context.Margin, context.SheetHeight - context.Margin);
}

