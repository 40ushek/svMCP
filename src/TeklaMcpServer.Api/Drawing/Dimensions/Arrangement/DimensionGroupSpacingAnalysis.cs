using System.Collections.Generic;
using System.Linq;

namespace TeklaMcpServer.Api.Drawing;

internal sealed class DimensionGroupLineStack
{
    public int? ViewId { get; set; }
    public string ViewType { get; set; } = string.Empty;
    public string Orientation { get; set; } = string.Empty;
    public int TopDirection { get; set; }
    public (double X, double Y)? Direction { get; set; }
    public List<DimensionGroup> Groups { get; } = [];
}

internal sealed class DimensionStackMoveUnit
{
    public int DimensionId { get; set; }
    public double Distance { get; set; }
    public DrawingLineInfo? ReferenceLine { get; set; }
    public DrawingLineInfo? PlanningReferenceLine { get; set; }
    public double? LeadLineLength { get; set; }
    public (double X, double Y)? Direction { get; set; }
    public int TopDirection { get; set; }
    public int AlignmentClusterId { get; set; }
    public int? AlignmentAnchorDimensionId { get; set; }
    public string AlignmentStatus { get; set; } = string.Empty;
    public string AlignmentReason { get; set; } = string.Empty;
    public double NormalizationDelta { get; set; }
    public string NormalizationStatus { get; set; } = string.Empty;
    public string NormalizationReason { get; set; } = string.Empty;
    public double MinOffset { get; set; }
    public double MaxOffset { get; set; }
}

internal static class DimensionGroupSpacingAnalyzer
{
    public static List<DimensionGroupLineStack> BuildStacks(IEnumerable<DimensionGroup> groups)
    {
        var groupList = groups.ToList();
        var stacks = new List<DimensionGroupLineStack>();
        var visited = new bool[groupList.Count];

        for (var i = 0; i < groupList.Count; i++)
        {
            if (visited[i])
                continue;

            var stack = new DimensionGroupLineStack
            {
                ViewId = groupList[i].ViewId,
                ViewType = groupList[i].ViewType,
                Orientation = groupList[i].Orientation,
                TopDirection = groupList[i].TopDirection,
                Direction = groupList[i].Direction
            };

            var queue = new Queue<int>();
            queue.Enqueue(i);
            visited[i] = true;

            while (queue.Count > 0)
            {
                var index = queue.Dequeue();
                var current = groupList[index];
                stack.Groups.Add(current);

                for (var candidateIndex = 0; candidateIndex < groupList.Count; candidateIndex++)
                {
                    if (visited[candidateIndex])
                        continue;

                    if (!CanStackGroupsTogether(current, groupList[candidateIndex]))
                        continue;

                    visited[candidateIndex] = true;
                    queue.Enqueue(candidateIndex);
                }
            }

            stack.Groups.Sort(static (left, right) => CompareOffsets(left, right));
            stacks.Add(stack);
        }

        return stacks;
    }

    public static List<DimensionStackPlanningUnit> BuildPlanningUnits(DimensionGroupLineStack stack)
    {
        var units = DimensionStackAlignmentNormalizer.BuildPlanningUnits(stack);
        DimensionClusterDistanceNormalizer.Annotate(units);
        return units;
    }

    public static List<DimensionStackMoveUnit> BuildMoveUnits(DimensionGroupLineStack stack)
    {
        return stack.Groups
            .SelectMany(static group => group.Members)
            .GroupBy(static member => member.DimensionId)
            .Select(group =>
            {
                var members = group.ToList();
                var offsets = members
                    .Select(member => TryGetMemberOffset(member, stack.Direction, stack.TopDirection))
                    .Where(static value => value.HasValue)
                    .Select(static value => value!.Value)
                    .ToList();

                if (offsets.Count == 0)
                    return null;

                var representative = members.FirstOrDefault(static member => member.ReferenceLine != null) ?? members[0];
                var leadLineLength = members
                    .Select(TryGetShortestLeadLineLength)
                    .Where(static value => value.HasValue)
                    .Select(static value => value!.Value)
                    .DefaultIfEmpty()
                    .Min();

                return new DimensionStackMoveUnit
                {
                    DimensionId = group.Key,
                    Distance = representative.Distance,
                    ReferenceLine = TeklaDrawingDimensionsApi.CopyLine(representative.ReferenceLine),
                    PlanningReferenceLine = TeklaDrawingDimensionsApi.CopyLine(representative.ReferenceLine),
                    LeadLineLength = leadLineLength > 1e-9 ? leadLineLength : null,
                    Direction = stack.Direction,
                    TopDirection = stack.TopDirection,
                    AlignmentStatus = "standalone",
                    MinOffset = offsets.Min(),
                    MaxOffset = offsets.Max()
                };
            })
            .Where(static unit => unit != null)
            .Cast<DimensionStackMoveUnit>()
            .OrderBy(static unit => unit.MinOffset)
            .ToList();
    }

    private static bool CanStackGroupsTogether(DimensionGroup left, DimensionGroup right)
    {
        if (left.ViewId != right.ViewId)
            return false;

        if (!string.Equals(left.ViewType, right.ViewType, System.StringComparison.Ordinal))
            return false;

        if (left.TopDirection != 0 && right.TopDirection != 0 && left.TopDirection != right.TopDirection)
            return false;

        if (!left.Direction.HasValue || !right.Direction.HasValue)
            return false;

        if (!AreParallel(left.Direction.Value, right.Direction.Value))
            return false;

        return HaveCompatibleDirectionExtents(left, right, left.Direction.Value);
    }

    private static bool HaveCompatibleDirectionExtents(DimensionGroup left, DimensionGroup right, (double X, double Y) direction)
    {
        var leftExtent = TryGetGroupExtent(left, direction);
        var rightExtent = TryGetGroupExtent(right, direction);
        if (!leftExtent.HasValue || !rightExtent.HasValue)
            return false;

        const double overlapTolerance = 3.0;
        return leftExtent.Value.Max + overlapTolerance >= rightExtent.Value.Min
            && rightExtent.Value.Max + overlapTolerance >= leftExtent.Value.Min;
    }

    private static (double Min, double Max)? TryGetGroupExtent(DimensionGroup group, (double X, double Y) direction)
    {
        // The group line is only the first member's line; the group spans all of its members.
        var lines = group.Members
            .Select(static member => member.ReferenceLine)
            .Append(group.ReferenceLine)
            .Where(static line => line != null)
            .Cast<DrawingLineInfo>()
            .ToList();
        if (lines.Count > 0)
        {
            var projections = lines
                .SelectMany(line => new[]
                {
                    DimensionProjectionHelper.Project(line.StartX, line.StartY, direction.X, direction.Y),
                    DimensionProjectionHelper.Project(line.EndX, line.EndY, direction.X, direction.Y)
                })
                .ToList();

            return (projections.Min(), projections.Max());
        }

        var bounds = group.Bounds;
        if (bounds == null)
            return null;

        var values = new[]
        {
            DimensionProjectionHelper.Project(bounds.MinX, bounds.MinY, direction.X, direction.Y),
            DimensionProjectionHelper.Project(bounds.MinX, bounds.MaxY, direction.X, direction.Y),
            DimensionProjectionHelper.Project(bounds.MaxX, bounds.MinY, direction.X, direction.Y),
            DimensionProjectionHelper.Project(bounds.MaxX, bounds.MaxY, direction.X, direction.Y)
        };

        return (values.Min(), values.Max());
    }

    private static double? TryGetGroupOffset(DimensionGroup group)
    {
        if (!group.Direction.HasValue || group.ReferenceLine == null)
            return null;

        var normalX = -group.Direction.Value.Y;
        var normalY = group.Direction.Value.X;
        var rawOffset = DimensionProjectionHelper.Project(group.ReferenceLine.StartX, group.ReferenceLine.StartY, normalX, normalY);
        return System.Math.Round(rawOffset * GetOffsetSign(group.TopDirection), 3);
    }

    private static double? TryGetMemberOffset(DimensionItem member, (double X, double Y)? direction, int stackTopDirection)
    {
        if (!direction.HasValue || member.ReferenceLine == null)
            return null;

        var normalX = -direction.Value.Y;
        var normalY = direction.Value.X;
        var rawOffset = DimensionProjectionHelper.Project(member.ReferenceLine.StartX, member.ReferenceLine.StartY, normalX, normalY);
        return System.Math.Round(rawOffset * GetOffsetSign(stackTopDirection), 3);
    }

    private static double? TryGetShortestLeadLineLength(DimensionItem member)
    {
        var lengths = new[]
            {
                member.GetLeadLineMainLength(),
                member.GetLeadLineSecondLength()
            }
            .Where(static value => value > 1e-9)
            .ToList();

        if (lengths.Count == 0)
            return null;

        return lengths.Min();
    }

    private static int CompareOffsets(DimensionGroup left, DimensionGroup right)
    {
        var leftOffset = TryGetGroupOffset(left);
        var rightOffset = TryGetGroupOffset(right);

        if (leftOffset.HasValue && rightOffset.HasValue)
            return leftOffset.Value.CompareTo(rightOffset.Value);

        return 0;
    }

    private static int GetOffsetSign(int topDirection) => topDirection == 0 ? 1 : topDirection;

    private static bool AreParallel((double X, double Y) left, (double X, double Y) right)
    {
        var dot = System.Math.Abs((left.X * right.X) + (left.Y * right.Y));
        return dot >= 0.995;
    }
}
