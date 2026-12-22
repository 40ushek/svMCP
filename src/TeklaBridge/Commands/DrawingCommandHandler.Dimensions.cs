using System.Linq;
using TeklaMcpServer.Api.Drawing;
using System.Globalization;

namespace TeklaBridge.Commands;

internal sealed partial class DrawingCommandHandler
{
    private bool TryHandleDimensionCommands(string command, string[] args)
    {
        var api = new TeklaDrawingDimensionsApi();

        switch (command)
        {
            case "get_drawing_dimensions":
                return HandleGetDrawingDimensions(api, args);

            case "get_dimension_contexts":
                return HandleGetDimensionContexts(api, args);

            case "draw_dimension_text_boxes":
                return HandleDrawDimensionTextBoxes(api, args);

            case "draw_angle_dimension_debug_geometry":
                return HandleDrawAngleDimensionDebugGeometry(api, args);

            case "get_angle_dimension_debug":
                return HandleGetAngleDimensionDebug(api, args);

            case "get_dimension_text_placement_debug":
                return HandleGetDimensionTextPlacementDebug(api, args);

            case "get_dimension_source_debug":
                return HandleGetDimensionSourceDebug(api, args);

            case "get_dimension_groups_debug":
                return HandleGetDimensionGroupsDebug(api, args);

            case "get_dimension_orchestration_debug":
                return HandleGetDimensionOrchestrationDebug(api, args);

            case "get_dimension_ai_orchestration_plan":
                return HandleGetDimensionAiOrchestrationPlan(api, args);

            case "get_dimension_arrangement_debug":
                return HandleGetDimensionArrangementDebug(api, args);

            case "arrange_dimensions":
                return HandleArrangeDimensions(api, args);

            case "combine_dimensions":
                return HandleCombineDimensions(api, args);

            case "move_dimension":
                return HandleMoveDimension(api, args);

            case "move_angle_dimension":
                return HandleMoveAngleDimension(api, args);

            case "create_dimension":
                return HandleCreateDimension(api, args);

            case "delete_dimension":
                return HandleDeleteDimension(api, args);

            case "place_control_diagonals":
                return HandlePlaceControlDiagonals(api, args);

            case "place_contour_angle_dimensions":
                return HandlePlaceContourAngleDimensions(api, args);

            case "place_contour_radius_dimensions":
                return HandlePlaceContourRadiusDimensions(api, args);

            default:
                return false;
        }
    }

    private bool HandleGetDrawingDimensions(TeklaDrawingDimensionsApi api, string[] args)
    {
        var viewId = DrawingCommandParsers.ParseOptionalViewId(args);
        var result = api.GetDimensions(viewId);
        WriteGetDimensionsResult(result);
        return true;
    }

    private bool HandleGetDimensionContexts(TeklaDrawingDimensionsApi api, string[] args)
    {
        var parseResult = DrawingCommandParsers.ParseDimensionContextsRequest(args);
        if (!parseResult.IsValid)
        {
            WriteError(parseResult.Error);
            return true;
        }

        var result = api.GetDimensionContexts(parseResult.Request.ViewId);
        WriteJson(result);
        return true;
    }

    private bool TryParseOptionalDimensionId(string[] args, out int? dimensionId)
    {
        dimensionId = null;
        if (args.Length <= 2 || string.IsNullOrWhiteSpace(args[2]))
            return true;

        if (!int.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedDimensionId))
        {
            WriteError("dimensionId must be an integer.");
            return false;
        }

        dimensionId = parsedDimensionId;
        return true;
    }

    private bool TryParseArrangeArguments(string[] args, out double targetGap, out bool allowInwardCorrectionFromPartsBounds)
    {
        targetGap = 10.0;
        allowInwardCorrectionFromPartsBounds = false;
        if (args.Length > 2 && !string.IsNullOrWhiteSpace(args[2]) &&
            (!double.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out targetGap) || targetGap < 0))
        {
            WriteError("targetGap must be a non-negative number.");
            return false;
        }

        if (args.Length > 3 && !string.IsNullOrWhiteSpace(args[3]) &&
            !bool.TryParse(args[3], out allowInwardCorrectionFromPartsBounds))
        {
            WriteError("allowInwardCorrectionFromPartsBounds must be true or false.");
            return false;
        }

        return true;
    }

    private bool HandleDrawDimensionTextBoxes(TeklaDrawingDimensionsApi api, string[] args)
    {
        var viewId = DrawingCommandParsers.ParseOptionalViewId(args);
        if (!TryParseOptionalDimensionId(args, out var dimensionId))
            return true;

        var color = args.Length > 3 && !string.IsNullOrWhiteSpace(args[3]) ? args[3] : "Yellow";
        var group = args.Length > 4 && !string.IsNullOrWhiteSpace(args[4]) ? args[4] : "dimension-text-boxes";
        var result = api.DrawDimensionTextBoxes(viewId, dimensionId, color, group);
        WriteJson(new
        {
            group = result.Group,
            clearedCount = result.ClearedCount,
            createdCount = result.CreatedCount,
            createdIds = result.CreatedIds,
            dimensionCount = result.DimensionCount,
            segmentCount = result.SegmentCount,
            presentationTextBoxes = result.PresentationTextBoxes,
            presentationDiagnostics = result.PresentationDiagnostics
        });
        return true;
    }

    private bool HandleDrawAngleDimensionDebugGeometry(TeklaDrawingDimensionsApi api, string[] args)
    {
        var viewId = DrawingCommandParsers.ParseOptionalViewId(args);
        if (!TryParseOptionalDimensionId(args, out var dimensionId))
            return true;

        var group = args.Length > 3 && !string.IsNullOrWhiteSpace(args[3])
            ? args[3]
            : "angle-dimension-debug";
        var result = api.DrawAngleDimensionDebugGeometry(viewId, dimensionId, group);
        WriteJson(result);
        return true;
    }

    private bool HandleGetAngleDimensionDebug(TeklaDrawingDimensionsApi api, string[] args)
    {
        var viewId = DrawingCommandParsers.ParseOptionalViewId(args);
        if (!TryParseOptionalDimensionId(args, out var dimensionId))
            return true;

        var result = api.GetAngleDimensionDebug(viewId, dimensionId);
        WriteJson(result);
        return true;
    }

    private bool HandleGetDimensionTextPlacementDebug(TeklaDrawingDimensionsApi api, string[] args)
    {
        var viewId = DrawingCommandParsers.ParseOptionalViewId(args);
        if (!TryParseOptionalDimensionId(args, out var dimensionId))
            return true;

        var result = api.GetDimensionTextPlacementDebug(viewId, dimensionId);
        WriteJson(new
        {
            viewId = result.ViewId,
            total = result.Total,
            dimensions = result.Dimensions.Select(d => new
            {
                dimensionId = d.DimensionId,
                dimensionType = d.DimensionType,
                textPlacing = d.TextPlacing,
                shortDimension = d.ShortDimension,
                placingDirectionSign = d.PlacingDirectionSign,
                leftTagLineOffset = d.LeftTagLineOffset,
                rightTagLineOffset = d.RightTagLineOffset,
                segments = d.Segments.Select(s => new
                {
                    segmentId = s.SegmentId,
                    expectedText = s.ExpectedText,
                    dimensionLine = s.DimensionLine == null ? null : new
                    {
                        startX = s.DimensionLine.StartX,
                        startY = s.DimensionLine.StartY,
                        endX = s.DimensionLine.EndX,
                        endY = s.DimensionLine.EndY
                    },
                    selectedSource = s.SelectedSource,
                    relatedTextCandidates = s.RelatedTextCandidates.Select(c => new
                    {
                        owner = c.Owner,
                        type = c.Type,
                        text = c.Text,
                        matchesExpected = c.MatchesExpected,
                        score = c.Score,
                        centerX = c.CenterX,
                        centerY = c.CenterY
                    })
                })
            })
        });
        return true;
    }

    private bool HandleGetDimensionSourceDebug(TeklaDrawingDimensionsApi api, string[] args)
    {
        var viewId = DrawingCommandParsers.ParseOptionalViewId(args);
        if (!TryParseOptionalDimensionId(args, out var dimensionId))
            return true;

        var result = api.GetDimensionSourceDebug(viewId, dimensionId);
        WriteJson(new
        {
            viewId = result.ViewId,
            total = result.Total,
            dimensions = result.Dimensions.Select(d => new
            {
                dimensionId = d.DimensionId,
                dimensionType = d.DimensionType,
                teklaDimensionType = d.TeklaDimensionType,
                measuredPoints = d.MeasuredPoints.Select(point => new
                {
                    x = point.X,
                    y = point.Y,
                    order = point.Order
                }),
                pointMappings = d.PointMappings.Select(mapping => new
                {
                    order = mapping.Order,
                    x = mapping.X,
                    y = mapping.Y,
                    status = mapping.Status,
                    matchedOwner = mapping.MatchedOwner,
                    matchedDrawingObjectId = mapping.MatchedDrawingObjectId,
                    matchedModelId = mapping.MatchedModelId,
                    matchedType = mapping.MatchedType,
                    matchedSourceKind = mapping.MatchedSourceKind,
                    distanceToGeometry = mapping.DistanceToGeometry,
                    nearestGeometryPoint = mapping.NearestGeometryPoint == null ? null : new
                    {
                        x = mapping.NearestGeometryPoint.X,
                        y = mapping.NearestGeometryPoint.Y,
                        order = mapping.NearestGeometryPoint.Order
                    },
                    candidateCount = mapping.CandidateCount,
                    warning = mapping.Warning
                }),
                candidates = d.Candidates.Select(c => new
                {
                    owner = c.Owner,
                    type = c.Type,
                    drawingObjectId = c.DrawingObjectId,
                    modelId = c.ModelId,
                    resolvedModelType = c.ResolvedModelType,
                    sourceKind = c.SourceKind,
                    geometrySource = c.GeometrySource,
                    hasGeometry = c.HasGeometry,
                    geometryPointCount = c.GeometryPointCount,
                    geometryBounds = c.GeometryBounds == null ? null : new
                    {
                        minX = c.GeometryBounds.MinX,
                        minY = c.GeometryBounds.MinY,
                        maxX = c.GeometryBounds.MaxX,
                        maxY = c.GeometryBounds.MaxY,
                        width = c.GeometryBounds.Width,
                        height = c.GeometryBounds.Height
                    },
                    geometryPoints = c.GeometryPoints.Select(point => new
                    {
                        x = point.X,
                        y = point.Y,
                        order = point.Order
                    }),
                    geometryWarnings = c.GeometryWarnings
                })
            })
        });
        return true;
    }

    private bool HandleGetDimensionGroupsDebug(TeklaDrawingDimensionsApi api, string[] args)
    {
        var result = api.GetDimensionGroupReductionDebug(DrawingCommandParsers.ParseOptionalViewId(args));
        WriteJson(new
        {
            groups = result.Groups.Select(group => new
            {
                rawGroup = SerializeGroup(group.RawGroup),
                reducedGroup = SerializeGroup(group.ReducedGroup),
                reduction = group.Items.Select(SerializeReductionItem),
                packets = group.Packets.Select(SerializeRepresentativePacket),
                combineCandidates = group.CombineCandidates.Select(SerializeCombineCandidate)
            })
        });
        return true;
    }

    private bool HandleGetDimensionOrchestrationDebug(TeklaDrawingDimensionsApi api, string[] args)
    {
        var result = api.GetDimensionOrchestrationDebug(DrawingCommandParsers.ParseOptionalViewId(args));
        WriteJson(new
        {
            viewId = result.ViewId,
            packetCount = result.Packets.Count,
            packets = result.Packets.Select(SerializeOrchestrationPacket),
            warnings = result.Warnings
        });
        return true;
    }

    private bool HandleGetDimensionAiOrchestrationPlan(TeklaDrawingDimensionsApi api, string[] args)
    {
        var result = api.GetDimensionAiOrchestrationPlan(DrawingCommandParsers.ParseOptionalViewId(args));
        WriteJson(new
        {
            viewId = result.ViewId,
            stepCount = result.Steps.Count,
            steps = result.Steps.Select(SerializeAiOrchestrationPlanStep),
            warnings = result.Warnings
        });
        return true;
    }

    private static object SerializeRepresentativePacket(DimensionRepresentativePacketDebugInfo packet) => new
    {
        packetIndex = packet.PacketIndex,
        startDimensionId = packet.StartDimensionId,
        endDimensionId = packet.EndDimensionId,
        dimensionIds = packet.DimensionIds,
        itemCount = packet.ItemCount,
        selectionMode = packet.SelectionMode,
        representativeDimensionId = packet.RepresentativeDimensionId,
        splitGapFromPreviousEndToCurrentStart = packet.SplitGapFromPreviousEndToCurrentStart,
        splitGapFromPreviousStartToCurrentEnd = packet.SplitGapFromPreviousStartToCurrentEnd,
        splitThreshold = packet.SplitThreshold,
        isCombineCandidate = packet.IsCombineCandidate,
        combineConnectivityMode = packet.CombineConnectivityMode,
        blockingReasons = packet.BlockingReasons,
        combinePreview = SerializeCombinePreview(packet.CombinePreview)
    };

    private static object SerializeCombineCandidate(DimensionCombineCandidateDebugInfo candidate) => new
    {
        dimensionIds = candidate.DimensionIds,
        isCombineCandidate = candidate.IsCombineCandidate,
        combineConnectivityMode = candidate.CombineConnectivityMode,
        blockingReasons = candidate.BlockingReasons,
        combinePreview = SerializeCombinePreview(candidate.CombinePreview)
    };

    private static object? SerializeCombinePreview(DimensionCombinePreviewDebugInfo? preview) => preview == null ? null : new
    {
        baseDimensionId = preview.BaseDimensionId,
        dimensionIds = preview.DimensionIds,
        startPoint = SerializePoint(preview.StartPoint),
        endPoint = SerializePoint(preview.EndPoint),
        pointList = preview.PointList.Select(SerializePoint),
        lengthList = preview.LengthList,
        realLengthList = preview.RealLengthList,
        distance = preview.Distance
    };

    private static object? SerializePoint(DrawingPointInfo? point) => point == null ? null : new
    {
        x = point.X,
        y = point.Y,
        order = point.Order
    };

    private static object? SerializeLine(DrawingLineInfo? line) => line == null ? null : new
    {
        startX = line.StartX,
        startY = line.StartY,
        endX = line.EndX,
        endY = line.EndY,
        length = line.Length
    };

    private static object? SerializeBounds(DrawingBoundsInfo? bounds) => bounds == null ? null : new
    {
        minX = bounds.MinX,
        minY = bounds.MinY,
        maxX = bounds.MaxX,
        maxY = bounds.MaxY,
        width = bounds.Width,
        height = bounds.Height
    };

    private static object? SerializeVector(DrawingVectorInfo? vector) => vector == null ? null : new
    {
        x = vector.X,
        y = vector.Y
    };

    private bool HandleGetDimensionArrangementDebug(TeklaDrawingDimensionsApi api, string[] args)
    {
        var viewId = DrawingCommandParsers.ParseOptionalViewId(args);
        if (!TryParseArrangeArguments(args, out var targetGap, out var allowInwardCorrectionFromPartsBounds))
            return true;

        var result = api.GetDimensionArrangementDebug(viewId, targetGap, allowInwardCorrectionFromPartsBounds);
        WriteDimensionArrangementDebugResult(result);
        return true;
    }

    private bool HandleArrangeDimensions(TeklaDrawingDimensionsApi api, string[] args)
    {
        var viewId = DrawingCommandParsers.ParseOptionalViewId(args);
        if (!TryParseArrangeArguments(args, out var targetGap, out var allowInwardCorrectionFromPartsBounds))
            return true;

        var result = api.ArrangeDimensions(viewId, targetGap, allowInwardCorrectionFromPartsBounds);
        WriteArrangeDimensionsResult(result);
        return true;
    }

    private bool HandleCombineDimensions(TeklaDrawingDimensionsApi api, string[] args)
    {
        var parseResult = DrawingCommandParsers.ParseCombineDimensionsRequest(args);
        if (!parseResult.IsValid)
        {
            WriteError(parseResult.Error);
            return true;
        }

        var result = api.CombineDimensions(
            parseResult.Request.ViewId,
            parseResult.Request.DimensionIds,
            parseResult.Request.PreviewOnly);
        WriteCombineDimensionsResult(result);
        return true;
    }

    private bool HandleMoveDimension(TeklaDrawingDimensionsApi api, string[] args)
    {
        var parseResult = DrawingCommandParsers.ParseMoveDimensionRequest(args);
        if (!parseResult.IsValid)
        {
            WriteError(parseResult.Error);
            return true;
        }

        var result = api.MoveDimension(parseResult.Request.DimensionId, parseResult.Request.Delta);
        WriteMoveDimensionResult(result);
        return true;
    }

    private bool HandleMoveAngleDimension(TeklaDrawingDimensionsApi api, string[] args)
    {
        var parseResult = DrawingCommandParsers.ParseMoveDimensionRequest(args);
        if (!parseResult.IsValid)
        {
            WriteError("Usage: move_angle_dimension <dimensionId> <deltaPaper>");
            return true;
        }

        var result = api.MoveAngleDimension(parseResult.Request.DimensionId, parseResult.Request.Delta);
        WriteMoveDimensionResult(result);
        return true;
    }

    private bool HandleCreateDimension(TeklaDrawingDimensionsApi api, string[] args)
    {
        var parseResult = DrawingCommandParsers.ParseCreateDimensionRequest(args);
        if (!parseResult.IsValid)
        {
            WriteError(parseResult.Error);
            return true;
        }

        var result = api.CreateDimension(
            parseResult.Request.ViewId,
            parseResult.Request.Points,
            parseResult.Request.Direction,
            parseResult.Request.Distance,
            parseResult.Request.AttributesFile);
        WriteCreateDimensionResult(result);
        return true;
    }

    private bool HandleDeleteDimension(TeklaDrawingDimensionsApi api, string[] args)
    {
        var parseResult = DrawingCommandParsers.ParseDeleteDimensionRequest(args);
        if (!parseResult.IsValid)
        {
            WriteError(parseResult.Error);
            return true;
        }

        var result = api.DeleteDimension(parseResult.Request.DimensionId);
        if (!result.HasActiveDrawing)
        {
            WriteRawJson(NoActiveDrawingErrorJson);
            return true;
        }

        WriteDeleteDimensionResult(result);
        return true;
    }

    private bool HandlePlaceControlDiagonals(TeklaDrawingDimensionsApi api, string[] args)
    {
        var parseResult = DrawingCommandParsers.ParsePlaceControlDiagonalsRequest(args);
        if (!parseResult.IsValid)
        {
            WriteError(parseResult.Error);
            return true;
        }

        var result = api.PlaceControlDiagonals(
            parseResult.Request.ViewId,
            parseResult.Request.Distance,
            parseResult.Request.AttributesFile,
            parseResult.Request.IncludeMaterialTypes);

        WriteJson(new
        {
            created = result.Created,
            createdCount = result.CreatedCount,
            viewId = result.ViewId,
            viewType = result.ViewType,
            rectangleLike = result.RectangleLike,
            requestedDiagonalCount = result.RequestedDiagonalCount,
            partsScanned = result.PartsScanned,
            sourceDimensionsScanned = result.SourceDimensionsScanned,
            candidatePoints = result.CandidatePoints,
            dimensionId = result.DimensionId,
            dimensionIds = result.DimensionIds,
            startPoint = result.StartPoint,
            endPoint = result.EndPoint,
            farthestDistance = result.FarthestDistance,
            selectViewMs = result.SelectViewMs,
            readGeometryMs = result.ReadGeometryMs,
            findExtremesMs = result.FindExtremesMs,
            createMs = result.CreateMs,
            commitMs = result.CommitMs,
            totalMs = result.TotalMs,
            error = result.Error
        });
        return true;
    }

    private bool HandlePlaceContourRadiusDimensions(TeklaDrawingDimensionsApi api, string[] args)
    {
        var parseResult = DrawingCommandParsers.ParsePlaceContourRadiusDimensionsRequest(args);
        if (!parseResult.IsValid)
        {
            WriteError(parseResult.Error);
            return true;
        }

        var result = api.PlaceContourRadiusDimensions(
            parseResult.Request.ViewId,
            parseResult.Request.Distance,
            parseResult.Request.AttributesFile);

        WriteJson(new
        {
            created = result.Created,
            createdCount = result.CreatedCount,
            viewId = result.ViewId,
            viewType = result.ViewType,
            modelId = result.ModelId,
            arcCount = result.ArcCount,
            dimensionIds = result.DimensionIds,
            error = result.Error
        });
        return true;
    }

    private bool HandlePlaceContourAngleDimensions(TeklaDrawingDimensionsApi api, string[] args)
    {
        var parseResult = DrawingCommandParsers.ParsePlaceContourAngleDimensionsRequest(args);
        if (!parseResult.IsValid)
        {
            WriteError(parseResult.Error);
            return true;
        }

        var result = api.PlaceContourAngleDimensions(
            parseResult.Request.ViewId,
            parseResult.Request.Distance,
            parseResult.Request.AttributesFile,
            parseResult.Request.SkipRightAngles);

        WriteJson(new
        {
            created = result.Created,
            createdCount = result.CreatedCount,
            viewId = result.ViewId,
            viewType = result.ViewType,
            modelId = result.ModelId,
            contourPointCount = result.ContourPointCount,
            flipped = result.Flipped,
            skippedRightAngleCount = result.SkippedRightAngleCount,
            dimensionIds = result.DimensionIds,
            error = result.Error
        });
        return true;
    }

    private void WriteGetDimensionsResult(GetDimensionsResult result)
    {
        WriteJson(new
        {
            total = result.Total,
            drawingDimensionCount = result.DrawingDimensionCount,
            rawItemCount = result.RawItemCount,
            reducedItemCount = result.ReducedItemCount,
            groupCount = result.GroupCount,
            groups = result.Groups.Select(g => new
            {
                viewId = g.ViewId,
                viewType = g.ViewType,
                dimensionType = g.DimensionType,
                teklaDimensionType = g.TeklaDimensionType,
                direction = g.Direction == null ? null : new
                {
                    x = g.Direction.X,
                    y = g.Direction.Y
                },
                topDirection = g.TopDirection,
                referenceLine = SerializeLine(g.ReferenceLine),
                leadLineMain = SerializeLine(g.LeadLineMain),
                leadLineSecond = SerializeLine(g.LeadLineSecond),
                maximumDistance = g.MaximumDistance,
                rawItemCount = g.RawItemCount,
                reducedItemCount = g.ReducedItemCount,
                items = g.Items.Select(item => new
                {
                    id = item.Id,
                    segmentIds = item.SegmentIds,
                    viewId = item.ViewId,
                    dimensionType = item.DimensionType,
                    teklaDimensionType = item.TeklaDimensionType,
                    referenceLine = SerializeLine(item.ReferenceLine),
                    startPoint = SerializePoint(item.StartPoint),
                    endPoint = SerializePoint(item.EndPoint),
                    centerPoint = SerializePoint(item.CenterPoint),
                    pointList = item.PointList.Select(SerializePoint),
                    lengthList = item.LengthList,
                    realLengthList = item.RealLengthList,
                    distance = item.Distance
                })
            })
        });
    }

    private void WriteMoveDimensionResult(MoveDimensionResult result)
    {
        WriteJson(new
        {
            moved = result.Moved,
            dimensionId = result.DimensionId,
            newDistance = result.NewDistance,
            reason = result.Reason
        });
    }

    private void WriteCreateDimensionResult(CreateDimensionResult result)
    {
        WriteJson(new
        {
            created = result.Created,
            dimensionId = result.DimensionId,
            viewId = result.ViewId,
            pointCount = result.PointCount,
            error = result.Error
        });
    }

    private void WriteDeleteDimensionResult(DeleteDimensionResult result)
    {
        WriteJson(new
        {
            found = result.Found,
            deleted = result.Deleted,
            dimensionId = result.DimensionId
        });
    }

    private void WriteArrangeDimensionsResult(ArrangeDimensionsResult result)
    {
        WriteJson(new
        {
            appliedCount = result.AppliedCount,
            skippedCount = result.SkippedCount,
            applied = result.Applied.Select(item => new
            {
                dimensionId = item.DimensionId,
                distanceDelta = item.DistanceDelta,
                newDistance = item.NewDistance
            }),
            skipReasons = result.SkipReasons
        });
    }

    private static object SerializeAiOrchestrationPlanStep(DimensionAiOrchestrationPlanStep step) => new
    {
        stepOrder = step.StepOrder,
        action = step.Action.ToString(),
        dimensionIds = step.DimensionIds,
        primaryDimensionId = step.PrimaryDimensionId,
        relatedDimensionIds = step.RelatedDimensionIds,
        viewId = step.ViewId,
        dimensionType = step.DimensionType,
        reason = step.Reason,
        source = step.Source,
        toolName = step.ToolName,
        toolArguments = SerializeAiToolArguments(step.ToolArguments),
        applyToolArguments = SerializeAiToolArguments(step.ApplyToolArguments),
        previewOnly = step.PreviewOnly,
        evidence = new
        {
            layoutPolicyStatus = step.Evidence.LayoutPolicyStatus,
            layoutRecommendedAction = step.Evidence.LayoutRecommendedAction,
            layoutCombineClassification = step.Evidence.LayoutCombineClassification,
            reductionStatus = step.Evidence.ReductionStatus,
            reductionReason = step.Evidence.ReductionReason,
            combineConnectivityMode = step.Evidence.CombineConnectivityMode,
            preferredDimensionId = step.Evidence.PreferredDimensionId,
            representativeDimensionId = step.Evidence.RepresentativeDimensionId,
            lineDirection = SerializeVector(step.Evidence.LineDirection),
            normalDirection = SerializeVector(step.Evidence.NormalDirection),
            startAlong = step.Evidence.StartAlong,
            endAlong = step.Evidence.EndAlong,
            geometryBand = SerializeGeometryBand(step.Evidence.GeometryBand),
            segmentGeometryCount = step.Evidence.SegmentGeometryCount,
            hasTextBounds = step.Evidence.HasTextBounds
        }
    };

    private static object? SerializeAiToolArguments(DimensionAiOrchestrationToolArguments? arguments) => arguments == null ? null : new
    {
        viewId = arguments.ViewId,
        dimensionIds = arguments.DimensionIds,
        targetGap = arguments.TargetGap,
        previewOnly = arguments.PreviewOnly
    };

    private static object SerializeOrchestrationPacket(DimensionOrchestrationActionPacket packet) => new
    {
        action = packet.Action.ToString(),
        dimensionIds = packet.DimensionIds,
        primaryDimensionId = packet.PrimaryDimensionId,
        relatedDimensionIds = packet.RelatedDimensionIds,
        viewId = packet.ViewId,
        dimensionType = packet.DimensionType,
        reason = packet.Reason,
        source = packet.Source,
        evidence = new
        {
            layoutPolicyStatus = packet.Evidence.LayoutPolicyStatus,
            layoutRecommendedAction = packet.Evidence.LayoutRecommendedAction,
            layoutCombineClassification = packet.Evidence.LayoutCombineClassification,
            reductionStatus = packet.Evidence.ReductionStatus,
            reductionReason = packet.Evidence.ReductionReason,
            combineConnectivityMode = packet.Evidence.CombineConnectivityMode,
            preferredDimensionId = packet.Evidence.PreferredDimensionId,
            representativeDimensionId = packet.Evidence.RepresentativeDimensionId
        }
    };

    private void WriteCombineDimensionsResult(CombineDimensionsResult result)
    {
        WriteJson(new
        {
            previewOnly = result.PreviewOnly,
            candidateCount = result.CandidateCount,
            combinedCount = result.CombinedCount,
            skippedCount = result.SkippedCount,
            combined = result.Combined.Select(SerializeCombineResult),
            skipped = result.Skipped.Select(SerializeCombineResult)
        });
    }

    private static object SerializeCombineResult(CombineDimensionCandidateResult item) => new
    {
        viewId = item.ViewId,
        viewType = item.ViewType,
        dimensionType = item.DimensionType,
        packetIndex = item.PacketIndex,
        baseDimensionId = item.BaseDimensionId,
        connectivityMode = item.ConnectivityMode,
        previewOnly = item.PreviewOnly,
        combined = item.Combined,
        createdDimensionId = item.CreatedDimensionId,
        rollbackAttempted = item.RollbackAttempted,
        rollbackSucceeded = item.RollbackSucceeded,
        rollbackReason = item.RollbackReason,
        arrangeHandoffAttempted = item.ArrangeHandoffAttempted,
        arrangeHandoffSucceeded = item.ArrangeHandoffSucceeded,
        arrangeHandoffReason = item.ArrangeHandoffReason,
        arrangeHandoffAppliedDimensionIds = item.ArrangeHandoffAppliedDimensionIds,
        distance = item.Distance,
        reason = item.Reason,
        dimensionIds = item.DimensionIds,
        deletedDimensionIds = item.DeletedDimensionIds,
        blockingReasons = item.BlockingReasons,
        pointList = item.PointList.Select(SerializePoint)
    };

    private void WriteDimensionArrangementDebugResult(DimensionArrangementDebugResult result)
    {
        WriteJson(new
        {
            rawViewFilteredTotal = result.RawViewFilteredTotal,
            viewFilteredTotal = result.ViewFilteredTotal,
            rawGroupCount = result.RawGroupCount,
            groupCount = result.GroupCount,
            dedupRejectedCount = result.DedupRejectedCount,
            targetGapPaper = result.TargetGapPaper,
            warnings = result.Warnings,
            dedup = result.Dedup.Select(group => new
            {
                viewId = group.ViewId,
                viewType = group.ViewType,
                dimensionType = group.DimensionType,
                rawMemberCount = group.RawMemberCount,
                reducedMemberCount = group.ReducedMemberCount,
                rejectedCount = group.RejectedCount,
                items = group.Items.Select(item => new
                {
                    dimensionId = item.DimensionId,
                    sourceKind = item.SourceKind,
                    geometryKind = item.GeometryKind,
                    status = item.Status,
                    reason = item.Reason,
                    representativeDimensionId = item.RepresentativeDimensionId
                })
            }),
            groups = result.Groups.Select(group => new
            {
                viewId = group.ViewId,
                viewType = group.ViewType,
                dimensionType = group.DimensionType,
                orientation = group.Orientation,
                directionX = group.DirectionX,
                directionY = group.DirectionY,
                topDirection = group.TopDirection,
                referenceLine = SerializeLine(group.ReferenceLine),
                memberCount = group.MemberCount,
                maximumDistance = group.MaximumDistance,
                bounds = SerializeBounds(group.Bounds),
                groupingBasis = group.GroupingBasis,
                members = group.Members.Select(member => new
                {
                    dimensionId = member.DimensionId,
                    distance = member.Distance,
                    sortKey = member.SortKey,
                    directionX = member.DirectionX,
                    directionY = member.DirectionY,
                    topDirection = member.TopDirection,
                    bounds = SerializeBounds(member.Bounds),
                    referenceLine = SerializeLine(member.ReferenceLine),
                    leadLineMain = SerializeLine(member.LeadLineMain),
                    leadLineSecond = SerializeLine(member.LeadLineSecond)
                })
            }),
            stacks = result.Stacks.Select(stack => new
            {
                viewId = stack.ViewId,
                viewType = stack.ViewType,
                dimensionType = stack.DimensionType,
                orientation = stack.Orientation,
                directionX = stack.DirectionX,
                directionY = stack.DirectionY,
                topDirection = stack.TopDirection,
                referenceLine = SerializeLine(stack.ReferenceLine),
                alignmentApplied = stack.AlignmentApplied,
                groupingBasis = stack.GroupingBasis,
                members = stack.Members.Select(member => new
                {
                    dimensionId = member.DimensionId,
                    dimensionType = member.DimensionType,
                    orientation = member.Orientation,
                    distance = member.Distance,
                    normalizationDelta = member.NormalizationDelta,
                    normalizationStatus = member.NormalizationStatus,
                    normalizationReason = member.NormalizationReason,
                    referenceLine = SerializeLine(member.ReferenceLine),
                    planningReferenceLine = SerializeLine(member.PlanningReferenceLine),
                    alignmentClusterId = member.AlignmentClusterId,
                    alignmentAnchorDimensionId = member.AlignmentAnchorDimensionId,
                    alignmentStatus = member.AlignmentStatus,
                    alignmentReason = member.AlignmentReason
                }),
                alignmentClusters = stack.AlignmentClusters.Select(cluster => new
                {
                    clusterId = cluster.ClusterId,
                    anchorDimensionId = cluster.AnchorDimensionId,
                    anchorReferenceLine = SerializeLine(cluster.AnchorReferenceLine),
                    anchorDistance = cluster.AnchorDistance,
                    distanceSpread = cluster.DistanceSpread,
                    applied = cluster.Applied,
                    normalizationApplied = cluster.NormalizationApplied,
                    normalizationThreshold = cluster.NormalizationThreshold,
                    normalizationReason = cluster.NormalizationReason,
                    status = cluster.Status,
                    reason = cluster.Reason,
                    dimensionIds = cluster.DimensionIds,
                    members = cluster.Members.Select(member => new
                    {
                        dimensionId = member.DimensionId,
                        currentDistance = member.CurrentDistance,
                        normalizationDelta = member.NormalizationDelta
                    })
                })
            }),
            spacing = result.Spacing.Select(info => new
            {
                viewId = info.ViewId,
                viewType = info.ViewType,
                dimensionType = info.DimensionType,
                orientation = info.Orientation,
                directionX = info.DirectionX,
                directionY = info.DirectionY,
                topDirection = info.TopDirection,
                referenceLine = SerializeLine(info.ReferenceLine),
                hasOverlaps = info.HasOverlaps,
                minimumDistance = info.MinimumDistance,
                pairs = info.Pairs.Select(pair => new
                {
                    firstDimensionId = pair.FirstDimensionId,
                    secondDimensionId = pair.SecondDimensionId,
                    distance = pair.Distance,
                    isOverlap = pair.IsOverlap
                })
            }),
            plans = result.Plans.Select(plan => new
            {
                viewId = plan.ViewId,
                viewType = plan.ViewType,
                dimensionType = plan.DimensionType,
                orientation = plan.Orientation,
                directionX = plan.DirectionX,
                directionY = plan.DirectionY,
                topDirection = plan.TopDirection,
                referenceLine = SerializeLine(plan.ReferenceLine),
                targetGapPaper = plan.TargetGapPaper,
                targetGapDrawing = plan.TargetGapDrawing,
                proposalCount = plan.ProposalCount,
                hasApplicableChanges = plan.HasApplicableChanges,
                proposals = plan.Proposals.Select(proposal => new
                {
                    dimensionId = proposal.DimensionId,
                    currentDistance = proposal.CurrentDistance,
                    axisShift = proposal.AxisShift,
                    normalizationDelta = proposal.NormalizationDelta,
                    spacingDelta = proposal.SpacingDelta,
                    distanceDelta = proposal.DistanceDelta,
                    targetDistance = proposal.TargetDistance,
                    canApply = proposal.CanApply,
                    reason = proposal.Reason
                })
            })
        });
    }

    private static object SerializeMember(DimensionItem member) => new
    {
        dimensionId = member.DimensionId,
        segmentId = member.SegmentId,
        sourceKind = member.SourceKind,
        geometryKind = member.GeometryKind,
        startX = member.StartX,
        startY = member.StartY,
        endX = member.EndX,
        endY = member.EndY,
        distance = member.Distance,
        directionX = member.DirectionX,
        directionY = member.DirectionY,
        topDirection = member.TopDirection,
        sortKey = member.SortKey,
        bounds = SerializeBounds(member.Bounds),
        referenceLine = SerializeLine(member.ReferenceLine),
        leadLineMain = SerializeLine(member.LeadLineMain),
        leadLineSecond = SerializeLine(member.LeadLineSecond)
    };

    private static object SerializeGroup(DimensionGroup group) => new
    {
        viewId = group.ViewId,
        viewType = group.ViewType,
        dimensionType = group.DimensionType,
        sourceKind = group.SourceKind,
        geometryKind = group.GeometryKind,
        orientation = group.Orientation,
        topDirection = group.TopDirection,
        direction = group.Direction == null ? null : new { x = group.Direction.Value.X, y = group.Direction.Value.Y },
        referenceLine = SerializeLine(group.ReferenceLine),
        bounds = SerializeBounds(group.Bounds),
        maximumDistance = group.MaximumDistance,
        rawItemCount = group.RawItemCount,
        reducedItemCount = group.ReducedItemCount,
        members = group.Members.Select(SerializeMember)
    };

    private static object SerializeReductionItem(DimensionReductionItemDebugInfo item)
    {
        var context = item.Context;
        var layoutPolicy = item.LayoutPolicy;
        return new
        {
            status = item.Status,
            reason = item.Reason,
            packetIndex = item.PacketIndex,
            representativeDimensionId = item.RepresentativeDimensionId,
            role = context?.Role,
            hasSourceGeometry = context?.HasSourceGeometry,
            sourceDrawingObjectIds = context?.SourceDrawingObjectIds,
            sourceModelIds = context?.SourceModelIds,
            localBounds = SerializeBounds(context?.LocalBounds),
            geometryWarnings = context?.GeometryWarnings,
            relatedSourceCount = context?.RelatedSourceCount,
            associationMatchedCount = context?.AssociationMatchedCount,
            associationAmbiguousCount = context?.AssociationAmbiguousCount,
            associationNoGeometryCount = context?.AssociationNoGeometryCount,
            associationNoCandidatesCount = context?.AssociationNoCandidatesCount,
            associationWarnings = context?.AssociationWarnings,
            lineDirection = SerializeVector(context?.AnnotationLineDirection),
            normalDirection = SerializeVector(context?.AnnotationNormalDirection),
            startAlong = context?.AnnotationStartAlong,
            endAlong = context?.AnnotationEndAlong,
            geometryBand = SerializeGeometryBand(context?.AnnotationGeometry.LocalBand),
            segmentGeometryCount = context?.AnnotationSegmentGeometryCount,
            hasTextBounds = context?.AnnotationHasTextBounds,
            annotationTextBounds = SerializeBounds(context?.AnnotationTextBounds),
            annotationGeometryWarnings = context?.AnnotationGeometryWarnings,
            layoutPolicyStatus = layoutPolicy?.Status.ToString(),
            layoutPolicyReason = layoutPolicy?.Reason,
            layoutPolicyPreferredDimensionId = layoutPolicy?.PreferredDimensionId,
            layoutRecommendedAction = layoutPolicy?.RecommendedAction.ToString(),
            layoutCombineCandidate = layoutPolicy?.CombineCandidate,
            layoutCombineReason = layoutPolicy?.CombineReason,
            layoutCombineClassification = layoutPolicy?.CombineClassification.ToString(),
            layoutCombineWithDimensionIds = layoutPolicy?.CombineWithDimensionIds,
            member = new[] { SerializeMember(item.Item) }
        };
    }

    private static object? SerializeGeometryBand(DimensionGeometryBand? band) => band == null ? null : new
    {
        startAlong = band.StartAlong,
        endAlong = band.EndAlong,
        minOffset = band.MinOffset,
        maxOffset = band.MaxOffset
    };
}
