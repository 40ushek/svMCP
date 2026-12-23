using System.Collections.Generic;
using System.Linq;

namespace TeklaMcpServer.Api.Drawing;

internal static class DimensionOperations
{
    public static List<DimensionGroup> EliminateRedundantItems(
        IReadOnlyList<DimensionGroup> groups,
        DimensionReductionPolicy? policy = null)
    {
        return EliminateRedundantItemsWithDebug(groups, policy).ReducedGroups;
    }

    public static DimensionReductionDebugResult EliminateRedundantItemsWithDebug(
        IReadOnlyList<DimensionGroup> groups,
        DimensionReductionPolicy? policy = null)
    {
        policy ??= DimensionReductionPolicy.Default;
        var result = new DimensionReductionDebugResult();

        foreach (var group in groups)
        {
            var (reducedItems, itemDebug) = ReduceItems(group, policy);
            if (reducedItems.Count == 0)
                continue;

            var rawGroup = CloneGroup(group);
            rawGroup.DimensionList.AddRange(group.DimensionList);
            rawGroup.SortMembers();
            rawGroup.RefreshMetrics();

            var reducedGroup = CloneGroup(group);
            reducedGroup.DimensionList.AddRange(reducedItems);
            reducedGroup.SortMembers();
            reducedGroup.RefreshMetrics();
            result.ReducedGroups.Add(reducedGroup);
            var debugGroup = new DimensionGroupReductionDebugInfo
            {
                RawGroup = rawGroup,
                ReducedGroup = reducedGroup
            };
            debugGroup.Items.AddRange(itemDebug);
            result.Groups.Add(debugGroup);
        }

        return result;
    }

    private static (
        List<DimensionItem> ReducedItems,
        List<DimensionReductionItemDebugInfo> ItemDebug) ReduceItems(
        DimensionGroup group,
        DimensionReductionPolicy policy)
    {
        var items = group.DimensionList;
        if (items.Count <= 1)
        {
            return (
                items.ToList(),
                items.Select(static item => new DimensionReductionItemDebugInfo
                {
                    Item = item,
                    Status = "kept",
                    Reason = "kept"
                }).ToList());
        }

        var ordered = items
            .OrderByDescending(GetInformationRank)
            .ThenBy(static item => item.DimensionId)
            .ThenBy(static item => item.SortKey)
            .ToList();
        var debugByItem = items.ToDictionary(
            static item => item,
            static item => new DimensionReductionItemDebugInfo
            {
                Item = item,
                Status = "pending",
                Reason = string.Empty
            });

        var kept = new List<DimensionItem>(ordered.Count);
        foreach (var candidate in ordered)
        {
            DimensionItem? equivalentKeeper = null;
            if (policy.EnableEquivalentSimpleReduction &&
                IsSimpleItem(candidate))
            {
                equivalentKeeper = kept.FirstOrDefault(existing =>
                    IsArrangeReductionCompatible(existing, candidate, policy) &&
                    AreEquivalentSimpleItems(existing, candidate, policy));
            }

            if (equivalentKeeper != null)
            {
                debugByItem[candidate].Status = "rejected";
                debugByItem[candidate].Reason = "equivalent_simple";
                debugByItem[candidate].RepresentativeDimensionId = equivalentKeeper.DimensionId;
                continue;
            }

            DimensionItem? coverageKeeper = null;
            if (policy.EnableCoverageReduction &&
                IsSimpleItem(candidate))
            {
                coverageKeeper = kept.FirstOrDefault(existing =>
                    IsArrangeReductionCompatible(existing, candidate, policy) &&
                    Covers(existing, candidate, policy));
            }

            if (coverageKeeper != null)
            {
                debugByItem[candidate].Status = "rejected";
                debugByItem[candidate].Reason = "covered";
                debugByItem[candidate].RepresentativeDimensionId = coverageKeeper.DimensionId;
                continue;
            }

            kept.Add(candidate);
            debugByItem[candidate].Status = "kept";
            debugByItem[candidate].Reason = "kept";
            debugByItem[candidate].RepresentativeDimensionId = candidate.DimensionId;
        }

        var deduplicated = kept
            .OrderBy(static item => item.SortKey)
            .ThenBy(static item => item.DimensionId)
            .ToList();

        var reduced = policy.EnableRepresentativeSelection
            ? SelectCommonRepresentatives(group, deduplicated, policy, debugByItem)
            : deduplicated;

        return (
            reduced,
            debugByItem.Values.OrderBy(static info => info.Item.SortKey).ThenBy(static info => info.Item.DimensionId).ToList());
    }

    private static List<DimensionItem> SelectCommonRepresentatives(
        DimensionGroup group,
        IReadOnlyList<DimensionItem> items,
        DimensionReductionPolicy policy,
        Dictionary<DimensionItem, DimensionReductionItemDebugInfo> debugByItem)
    {
        if (items.Count <= 1)
            return items.ToList();

        var selected = new List<DimensionItem>();
        var packetStart = 0;
        var packetIndex = 0;

        for (var i = 1; i < items.Count; i++)
        {
            var split = EvaluateRepresentativePacketSplit(items[i - 1], items[i], group.MaximumDistance, policy);
            if (!split.ShouldSplit)
                continue;

            if (HasSingleDimensionId(items, packetStart, i - 1))
                selected.AddRange(items.Skip(packetStart).Take(i - packetStart));
            else
                selected.Add(SelectRepresentative(group, items, packetStart, i - 1, policy, packetIndex, debugByItem));
            packetStart = i;
            packetIndex++;
        }

        if (HasSingleDimensionId(items, packetStart, items.Count - 1))
            selected.AddRange(items.Skip(packetStart).Take(items.Count - packetStart));
        else
            selected.Add(SelectRepresentative(group, items, packetStart, items.Count - 1, policy, packetIndex, debugByItem));
        return selected;
    }

    private static bool HasSingleDimensionId(
        IReadOnlyList<DimensionItem> items,
        int startIndex,
        int endIndex)
    {
        var dimensionId = items[startIndex].DimensionId;
        for (var i = startIndex + 1; i <= endIndex; i++)
        {
            if (items[i].DimensionId != dimensionId)
                return false;
        }

        return endIndex > startIndex;
    }

    private static RepresentativePacketSplitInfo EvaluateRepresentativePacketSplit(
        DimensionItem previous,
        DimensionItem current,
        double maximumDistance,
        DimensionReductionPolicy policy)
    {
        if (policy.UseGeometryAwareRepresentativeSelection)
        {
            return new RepresentativePacketSplitInfo
            {
                ShouldSplit = false,
                Threshold = maximumDistance * policy.RepresentativePacketGapFactor
            };
        }

        if (previous.LeadLineMain == null || current.LeadLineMain == null)
        {
            return new RepresentativePacketSplitInfo
            {
                ShouldSplit = true,
                Threshold = maximumDistance * policy.RepresentativePacketGapFactor
            };
        }

        var previousEndToCurrentStart = GetDistance(
            previous.LeadLineMain.EndX,
            previous.LeadLineMain.EndY,
            current.LeadLineMain.StartX,
            current.LeadLineMain.StartY);
        var previousStartToCurrentEnd = GetDistance(
            previous.LeadLineMain.StartX,
            previous.LeadLineMain.StartY,
            current.LeadLineMain.EndX,
            current.LeadLineMain.EndY);

        if (HaveSharedMeasuredPoint(previous, current, policy))
        {
            return new RepresentativePacketSplitInfo
            {
                ShouldSplit = ShouldSplitForMeasuredLength(previous, current, policy),
                PreviousEndToCurrentStart = previousEndToCurrentStart,
                PreviousStartToCurrentEnd = previousStartToCurrentEnd,
                Threshold = maximumDistance * policy.RepresentativePacketGapFactor
            };
        }

        var threshold = maximumDistance * policy.RepresentativePacketGapFactor;
        return new RepresentativePacketSplitInfo
        {
            ShouldSplit = ShouldSplitForMeasuredLength(previous, current, policy) ||
                          (previousEndToCurrentStart > threshold &&
                           previousStartToCurrentEnd > threshold),
            PreviousEndToCurrentStart = previousEndToCurrentStart,
            PreviousStartToCurrentEnd = previousStartToCurrentEnd,
            Threshold = threshold
        };
    }

    private static bool ShouldSplitForMeasuredLength(
        DimensionItem previous,
        DimensionItem current,
        DimensionReductionPolicy policy)
    {
        if (policy.UseGeometryAwareRepresentativeSelection ||
            previous.LengthList.Count == 0 ||
            current.LengthList.Count == 0)
            return false;

        return System.Math.Abs(previous.LengthList[0] - current.LengthList[0]) > policy.LengthTolerance;
    }

    private static DimensionItem SelectRepresentative(
        DimensionGroup group,
        IReadOnlyList<DimensionItem> items,
        int startIndex,
        int endIndex,
        DimensionReductionPolicy policy,
        int packetIndex,
        Dictionary<DimensionItem, DimensionReductionItemDebugInfo> debugByItem)
    {
        var count = endIndex - startIndex + 1;
        var selectionMode = ResolveRepresentativeSelectionMode(group, policy);
        var position = selectionMode switch
        {
            DimensionRepresentativeSelectionMode.FirstInPacket => startIndex,
            DimensionRepresentativeSelectionMode.LastInPacket => endIndex,
            _ => endIndex - ((count - 1) / 2)
        };

        var representative = items[position];
        for (var i = startIndex; i <= endIndex; i++)
        {
            var item = items[i];
            var debug = debugByItem[item];
            debug.PacketIndex = packetIndex;
            debug.RepresentativeDimensionId = representative.DimensionId;

            if (count == 1)
            {
                debug.Status = "kept";
                debug.Reason = "kept";
                continue;
            }

            if (ReferenceEquals(item, representative))
            {
                debug.Status = "kept";
                debug.Reason = "representative_packet";
            }
            else
            {
                debug.Status = "rejected";
                debug.Reason = "representative_packet";
            }
        }

        return representative;
    }

    private static DimensionRepresentativeSelectionMode ResolveRepresentativeSelectionMode(
        DimensionGroup group,
        DimensionReductionPolicy policy)
    {
        if (!policy.UseGeometryAwareRepresentativeSelection)
            return policy.RepresentativeSelectionMode;

        return group.DomainDimensionType switch
        {
            DimensionType.Horizontal => policy.HorizontalRepresentativeSelectionMode,
            DimensionType.Vertical => policy.VerticalRepresentativeSelectionMode,
            DimensionType.Free => policy.FreeRepresentativeSelectionMode,
            _ => policy.RepresentativeSelectionMode
        };
    }

    private static bool HaveSharedMeasuredPoint(
        DimensionItem left,
        DimensionItem right,
        DimensionReductionPolicy policy)
    {
        return DimensionGroupFactory.HaveEqualMeasuredPointOrder(left, right) ||
               left.PointList.Any(leftPoint => right.PointList.Any(rightPoint =>
                   System.Math.Abs(leftPoint.X - rightPoint.X) <= policy.PositionTolerance &&
                   System.Math.Abs(leftPoint.Y - rightPoint.Y) <= policy.PositionTolerance));
    }

    private static bool Covers(
        DimensionItem keeper,
        DimensionItem candidate,
        DimensionReductionPolicy policy)
    {
        if (candidate.PointList.Count < 2 || keeper.PointList.Count < 2)
            return false;

        if (keeper.PointList.Count < candidate.PointList.Count)
            return false;

        if (!AreOnSameMeasuredLine(keeper, candidate, policy))
            return false;

        var direction = keeper.Direction ?? candidate.Direction;
        if (!direction.HasValue)
            return false;

        return HasDimStyleEqualPositions(keeper, candidate, policy, direction.Value);
    }

    private static bool AreEquivalentSimpleItems(
        DimensionItem keeper,
        DimensionItem candidate,
        DimensionReductionPolicy policy)
    {
        if (!IsSimpleItem(keeper) || !IsSimpleItem(candidate))
            return false;

        var keeperDirection = keeper.Direction;
        var candidateDirection = candidate.Direction;
        if (!keeperDirection.HasValue || !candidateDirection.HasValue)
            return false;

        if (!AreParallel(keeperDirection.Value, candidateDirection.Value))
            return false;

        if (!AreOnSameMeasuredLine(keeper, candidate, policy))
            return false;

        return HasDimStyleEqualPositions(keeper, candidate, policy, keeperDirection.Value) &&
               HasDimStyleEqualPositions(candidate, keeper, policy, keeperDirection.Value);
    }

    private static bool HasDimStyleEqualPositions(
        DimensionItem item,
        DimensionItem originalItem,
        DimensionReductionPolicy policy,
        (double X, double Y) direction)
    {
        if (originalItem.LengthList.Count == 0 || item.PointList.Count < 2)
            return false;

        var originLength = originalItem.LengthList[0];
        var probeHalfLength = originalItem.GetLeadLineMainLength();
        if (probeHalfLength <= 0)
            probeHalfLength = item.GetLeadLineMainLength();
        if (probeHalfLength <= 0)
            probeHalfLength = originLength;

        var normal = (direction.Y, -direction.X);
        var matchingIndices = GetLengthMatchedPointIndices(item, originLength, policy);
        if (matchingIndices.Count == 0)
            return false;

        foreach (var matchedIndex in matchingIndices)
        {
            if (matchedIndex >= item.PointList.Count)
                continue;

            if (IsPointOnPerpendicularProbe(
                    item.PointList[0],
                    originalItem.StartPoint,
                    direction,
                    normal,
                    probeHalfLength,
                    policy) &&
                IsPointOnPerpendicularProbe(
                    item.PointList[matchedIndex],
                    originalItem.EndPoint,
                    direction,
                    normal,
                    probeHalfLength,
                    policy))
            {
                return true;
            }
        }

        return false;
    }

    private static List<int> GetLengthMatchedPointIndices(
        DimensionItem item,
        double originLength,
        DimensionReductionPolicy policy)
    {
        var indices = new List<int>();
        for (var i = 0; i < item.LengthList.Count; i++)
        {
            if (System.Math.Abs(item.LengthList[i] - originLength) <= policy.LengthTolerance)
                indices.Add(i + 1);
        }

        return indices;
    }

    private static bool IsPointOnPerpendicularProbe(
        DrawingPointInfo point,
        DrawingPointInfo anchor,
        (double X, double Y) direction,
        (double X, double Y) normal,
        double halfLength,
        DimensionReductionPolicy policy)
    {
        var anchorDirection = DimensionProjectionHelper.Project(anchor.X, anchor.Y, direction.X, direction.Y);
        var pointDirection = DimensionProjectionHelper.Project(point.X, point.Y, direction.X, direction.Y);
        if (System.Math.Abs(anchorDirection - pointDirection) > policy.PositionTolerance)
            return false;

        var anchorNormal = DimensionProjectionHelper.Project(anchor.X, anchor.Y, normal.X, normal.Y);
        var pointNormal = DimensionProjectionHelper.Project(point.X, point.Y, normal.X, normal.Y);
        return pointNormal >= anchorNormal - halfLength - policy.PositionTolerance &&
               pointNormal <= anchorNormal + halfLength + policy.PositionTolerance;
    }

    private static bool IsSimpleItem(DimensionItem item) => item.PointList.Count <= 2;

    private static bool IsArrangeReductionCompatible(
        DimensionItem keeper,
        DimensionItem candidate,
        DimensionReductionPolicy policy)
    {
        if (policy.RequireSameSourceKindForSimpleReduction &&
            keeper.SourceKind != candidate.SourceKind)
        {
            return false;
        }

        return true;
    }

    internal static int GetInformationRank(DimensionItem item)
    {
        return (item.PointList.Count * 1000) + item.SegmentIds.Count;
    }

    private static double GetDistance(double leftX, double leftY, double rightX, double rightY)
    {
        var dx = leftX - rightX;
        var dy = leftY - rightY;
        return System.Math.Sqrt((dx * dx) + (dy * dy));
    }

    private static bool AreOnSameMeasuredLine(
        DimensionItem left,
        DimensionItem right,
        DimensionReductionPolicy policy)
    {
        var direction = left.Direction ?? right.Direction;
        if (!direction.HasValue)
            return false;

        var normal = (-direction.Value.Y, direction.Value.X);
        var leftStart = DimensionProjectionHelper.Project(left.StartX, left.StartY, normal.Item1, normal.Item2);
        var leftEnd = DimensionProjectionHelper.Project(left.EndX, left.EndY, normal.Item1, normal.Item2);
        var rightStart = DimensionProjectionHelper.Project(right.StartX, right.StartY, normal.Item1, normal.Item2);
        var rightEnd = DimensionProjectionHelper.Project(right.EndX, right.EndY, normal.Item1, normal.Item2);

        return System.Math.Abs(leftStart - rightStart) <= policy.MeasuredLineTolerance &&
               System.Math.Abs(leftEnd - rightEnd) <= policy.MeasuredLineTolerance;
    }

    private static bool AreParallel(
        (double X, double Y) left,
        (double X, double Y) right)
    {
        var dot = System.Math.Abs((left.X * right.X) + (left.Y * right.Y));
        return dot >= 0.995;
    }

    private sealed class RepresentativePacketSplitInfo
    {
        public bool ShouldSplit { get; set; }
        public double PreviousEndToCurrentStart { get; set; }
        public double PreviousStartToCurrentEnd { get; set; }
        public double Threshold { get; set; }
    }

    private static DimensionGroup CloneGroup(DimensionGroup group)
    {
        return new DimensionGroup
        {
            ViewId = group.ViewId,
            ViewType = group.ViewType,
            DomainDimensionType = group.DomainDimensionType,
            SourceKind = group.SourceKind,
            GeometryKind = group.GeometryKind,
            TeklaDimensionType = group.TeklaDimensionType,
            Orientation = group.Orientation,
            TopDirection = group.TopDirection,
            Direction = group.Direction,
            Bounds = group.Bounds,
            ReferenceLine = group.ReferenceLine,
            LeadLineMain = group.LeadLineMain,
            LeadLineSecond = group.LeadLineSecond,
            MaximumDistance = group.MaximumDistance,
            RawItemCount = group.RawItemCount
        };
    }
}
