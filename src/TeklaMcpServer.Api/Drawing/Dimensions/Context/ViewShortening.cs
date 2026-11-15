using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace TeklaMcpServer.Api.Drawing;

/// <summary>
/// The shortening of a view as captured with its context, with an explicit state: off (confirmed),
/// read (mapper captured), missing (on, but the visible stretches could not be read), unsupported
/// (skewed cuts) or unrecorded (a saved case or test context from before the capture). Only "read"
/// converts. "Missing" writes as before the conversion existed and says so (<see cref="Warning"/>);
/// "unsupported" refuses writes; "unrecorded" never comes from a live read.
/// </summary>
internal sealed class ViewShortening
{
    public const string Off = "off";
    public const string Captured = "read";
    public const string Missing = "missing";
    public const string Unsupported = "unsupported";
    public const string Unrecorded = "unrecorded";

    public string State { get; }
    public ViewShorteningCoordinateMapper? Mapper { get; }

    private ViewShortening(string state, ViewShorteningCoordinateMapper? mapper)
    {
        State = state;
        Mapper = mapper;
    }

    internal static readonly ViewShortening None = new(Off, null);

    /// <summary>The capture written into the view metadata; saved cases replay the same shortening.</summary>
    internal static object Capture(bool cutParts, bool cutSkewParts, double gap, IReadOnlyList<double[]>? visibleBoxes) =>
        cutSkewParts ? new { state = Unsupported }
        : !cutParts ? new { state = Off }
        : visibleBoxes is not { Count: > 0 } ? new { state = Missing }
        : new { state = Captured, gap, boxes = visibleBoxes };

    /// <summary>What a reader of the answer must be told; null when nothing is unchecked.</summary>
    public string? Warning => State switch {
        Missing => "the view is shortened but its visible stretches could not be read: distances are not converted, "
            + "line positions are not checked against the shortening",
        Unsupported => "the view has skewed cuts: line positions cannot be checked against the shortening, nothing is written",
        _ => null
    };

    /// <summary>A context captured before shortening was recorded reads as "unrecorded", not as off.</summary>
    internal static ViewShortening Read(JsonElement metadata)
    {
        if (metadata.ValueKind != JsonValueKind.Object || !metadata.TryGetProperty("shortening", out var shortening)
            || shortening.ValueKind != JsonValueKind.Object || !shortening.TryGetProperty("state", out var state))
            return new ViewShortening(Unrecorded, null);
        var name = state.GetString() ?? Missing;
        if (name != Captured) return name == Off ? None : new ViewShortening(name, null);
        var boxes = shortening.GetProperty("boxes").EnumerateArray()
            .Select(box => new ViewShorteningVisibleBox(box[0].GetDouble(), box[1].GetDouble(), box[2].GetDouble(), box[3].GetDouble()))
            .ToList();
        return new ViewShortening(Captured,
            ViewShorteningCoordinateMapper.FromVisibleBoxes(boxes, shortening.GetProperty("gap").GetDouble()));
    }

    // Tekla draws a dimension's line at the drawn place of its first point plus the distance, on
    // the sheet (measured on M.55 along X and on M.190 along Y, ROADMAP_SHORTENING step 0). The
    // placement decides its line in model coordinates; these two convert the distance between
    // that and what Tekla is given, once, at the write. A non axis-aligned direction is left as is.

    /// <summary>The distance to give Tekla so the line is drawn where the model line is drawn.</summary>
    internal double ToSheet(double[] points, string direction, double modelDistance)
    {
        if (Mapper is not { HasShortening: true } mapper || !Offset(points, direction, out var axis, out var sign)) return modelDistance;
        var line = points[axis] + sign * modelDistance;
        return sign * (Drawn(mapper, points, axis, line) - Drawn(mapper, points, axis, points[axis]));
    }

    /// <summary>The model distance of a line Tekla was given (a dimension already on the sheet).</summary>
    internal double ToModel(double[] points, string direction, double sheetDistance)
    {
        if (Mapper is not { HasShortening: true } mapper || !Offset(points, direction, out var axis, out var sign)) return sheetDistance;
        var drawnLine = Drawn(mapper, points, axis, points[axis]) + sign * sheetDistance;
        var raw = axis == 0 ? mapper.ConvertPointToRaw(drawnLine, Drawn(mapper, points, 1, points[1]))[0]
            : mapper.ConvertPointToRaw(Drawn(mapper, points, 0, points[0]), drawnLine)[1];
        return sign * (raw - points[axis]);
    }

    // Where the coordinate `value` on `axis`, beside the first point, is drawn.
    private static double Drawn(ViewShorteningCoordinateMapper mapper, double[] points, int axis, double value) =>
        axis == 0 ? mapper.ConvertPointToVisual(value, points[1])[0] : mapper.ConvertPointToVisual(points[0], value)[1];

    // The axis the line is offset along and its sign; false for a direction not along a view axis.
    private static bool Offset(double[] points, string direction, out int axis, out int sign)
    {
        axis = 0;
        sign = 1;
        if (points.Length < 3) return false;
        var vector = DimensionCreatePlacementHelper.ResolveDirection(direction);
        if (Math.Abs(vector.X) < 1e-9 && Math.Abs(vector.Y) > 1e-9) (axis, sign) = (1, vector.Y > 0 ? 1 : -1);
        else if (Math.Abs(vector.Y) < 1e-9 && Math.Abs(vector.X) > 1e-9) (axis, sign) = (0, vector.X > 0 ? 1 : -1);
        else return false;
        return true;
    }
}
