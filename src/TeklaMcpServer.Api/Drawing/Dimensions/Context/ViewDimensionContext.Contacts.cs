using static TeklaMcpServer.Api.Drawing.DimensionContextQuery;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TeklaMcpServer.Api.Drawing.Dimensions;

namespace TeklaMcpServer.Api.Drawing;

// Answers about where parts touch.
public sealed partial class ViewDimensionContext
{
    private static object ContactAnswer(ViewContactCandidatePointsResult result, bool detailed, int[]? pair)
    {
        static string PairKey(IEnumerable<int> ids) => string.Join(",", ids.OrderBy(id => id));
        bool Matches(IEnumerable<int> ids) => pair == null || PairKey(ids) == PairKey(pair);

        var shapes = result.Shapes.Where(shape => shape.Participants.Resolved
            && Matches(shape.Participants.ModelObjectIds)).ToArray();
        var points = result.Points.Where(point => Matches(point.ModelObjectIds)).ToArray();
        var pairs = result.Shapes.Where(shape => shape.Participants.Resolved)
            .GroupBy(shape => PairKey(shape.Participants.ModelObjectIds), StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new {
                modelObjectIds = group.First().Participants.ModelObjectIds.OrderBy(id => id).ToArray(),
                contactCount = group.Select(shape => shape.ContactId).Distinct(StringComparer.Ordinal).Count(),
                shapeCount = group.Count(),
                pointCount = result.Points.Count(point => PairKey(point.ModelObjectIds) == group.Key),
                states = group.Select(shape => shape.State.ToString()).Distinct().OrderBy(state => state).ToArray(),
                kinds = group.Select(shape => shape.Kind.ToString()).Distinct().OrderBy(kind => kind).ToArray()
            }).ToArray();

        var answer = new Dictionary<string, object?> {
            ["scope"] = "all-depth-visible", ["exclusionsApplied"] = false,
            ["detail"] = detailed ? (pair == null ? "all" : "pair") : "summary",
            ["success"] = result.Error == null, ["isComplete"] = result.IsComplete,
            ["searchComplete"] = result.SearchComplete,
            ["selectionComplete"] = result.SelectionComplete, ["error"] = result.Error,
            ["requestedIds"] = result.RequestedIds, ["pairCount"] = pairs.Length,
            ["shapeCount"] = result.Shapes.Count, ["pointCount"] = result.Points.Count,
            ["pairs"] = pairs
        };
        if (result.Unread.Count > 0) answer["unread"] = result.Unread;
        if (result.Unflattened.Count > 0) answer["unflattened"] = result.Unflattened;
        if (result.Unresolved.Count > 0) answer["unresolved"] = result.Unresolved;
        if (!detailed) return answer;

        if (pair != null) answer["modelObjectIds"] = pair;
        answer["selectedShapeCount"] = shapes.Length;
        answer["selectedPointCount"] = points.Length;
        answer["points"] = points.Select(point => new {
            modelObjectIds = point.ModelObjectIds,
            point = point.Point,
            confidence = point.Confidence.ToString(),
            anchorKind = point.Anchor.Kind.ToString(),
            anchorKey = point.Anchor.Id,
            reason = point.Reason.Code,
            values = point.Reason.Values
        }).ToArray();
        answer["shapes"] = shapes.Select(shape => new {
            contactId = shape.ContactId,
            shapeId = shape.ShapeId,
            modelObjectIds = shape.Participants.ModelObjectIds,
            contactKind = shape.Kind.ToString(),
            contactState = shape.State.ToString(),
            normal = new[] { shape.Normal.X, shape.Normal.Y, shape.Normal.Z },
            shapeKind = shape.Shape.Kind.ToString(),
            points = shape.Shape.Points.Select(point => new[] { point.X, point.Y }).ToArray()
        }).ToArray();
        return answer;
    }

    private static int[]? ParseContactPair(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var values = value.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(item => int.TryParse(item.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
                ? id : throw new ArgumentException("contactPair must contain exactly two integer model IDs"))
            .Distinct().OrderBy(id => id).ToArray();
        if (values.Length != 2)
            throw new ArgumentException("contactPair must contain exactly two distinct model IDs");
        return values;
    }
}
