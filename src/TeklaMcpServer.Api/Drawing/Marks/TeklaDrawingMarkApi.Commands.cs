using System;
using System.Collections.Generic;
using System.Linq;
using Tekla.Structures.Drawing;
using Tekla.Structures.DrawingInternal;
using Tekla.Structures.Geometry3d;

namespace TeklaMcpServer.Api.Drawing;

public sealed partial class TeklaDrawingMarkApi
{
    public MoveMarkResult MoveMark(int markId, double insertionX, double insertionY)
    {
        var activeDrawing = new DrawingHandler().GetActiveDrawing();
        if (activeDrawing == null)
            throw new DrawingNotOpenException();

        var previousAutoFetch = DrawingEnumeratorBase.AutoFetch;
        DrawingEnumeratorBase.AutoFetch = false;
        try
        {
            Mark? targetMark = null;
            var drawingObjects = activeDrawing.GetSheet().GetAllObjects();
            while (drawingObjects.MoveNext())
            {
                if (drawingObjects.Current is not Mark mark)
                    continue;

                if (mark.GetIdentifier().ID != markId)
                    continue;

                targetMark = mark;
                break;
            }

            if (targetMark == null)
                throw new Exception($"Mark {markId} not found");

            targetMark.InsertionPoint = new Point(insertionX, insertionY, 0);
            if (!targetMark.Modify())
                throw new Exception($"Mark {markId} modify failed");

            activeDrawing.CommitChanges("(MCP) MoveMark");

            return new MoveMarkResult
            {
                Moved = true,
                MarkId = markId,
                InsertionX = insertionX,
                InsertionY = insertionY
            };
        }
        finally
        {
            DrawingEnumeratorBase.AutoFetch = previousAutoFetch;
        }
    }

    public CreateMarksResult CreatePartMarks(string contentAttributesCsv, string markAttributesFile, string frameType, string arrowheadType)
    {
        var activeDrawing = new DrawingHandler().GetActiveDrawing();
        if (activeDrawing == null)
            throw new DrawingNotOpenException();

        var contentAttrs = (contentAttributesCsv ?? string.Empty)
            .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim())
            .Where(x => !string.IsNullOrEmpty(x))
            .ToList();

        if (contentAttrs.Count == 0 && string.IsNullOrWhiteSpace(markAttributesFile))
            contentAttrs.Add("ASSEMBLY_POS");

        var unsupported = contentAttrs.Where(static attr => CreatePropertyElement(attr) == null).ToList();
        contentAttrs.RemoveAll(unsupported.Contains);
        if (unsupported.Count > 0 && contentAttrs.Count == 0)
            throw new ArgumentException($"Unsupported content attributes: {string.Join(", ", unsupported)}");

        var contentExplicit = contentAttrs.Count > 0;

        var previousAutoFetch = DrawingEnumeratorBase.AutoFetch;
        DrawingEnumeratorBase.AutoFetch = false;
        try
        {
            var createdIds = new List<int>();
            var modifyFailedIds = new List<int>();
            var skipped = 0;
            bool? attributesLoaded = null;

            foreach (var view in DrawingViewLookup.Enumerate(activeDrawing))
            {
                var seenModelIds = new HashSet<int>();
                var partEnum = view.GetAllObjects(typeof(Tekla.Structures.Drawing.Part));
                while (partEnum.MoveNext())
                {
                    var part = partEnum.Current as Tekla.Structures.Drawing.Part;
                    if (part == null)
                        continue;

                    var modelId = part.ModelIdentifier.ID;
                    if (!seenModelIds.Add(modelId))
                    {
                        skipped++;
                        continue;
                    }

                    var mark = new Mark(part);
                    mark.Placing = new LeaderLinePlacing(new Point(0, 0, 0));

                    if (contentExplicit)
                        SetContent(mark, contentAttrs);

                    if (mark.Insert())
                    {
                        if (!string.IsNullOrWhiteSpace(markAttributesFile))
                        {
                            var loaded = mark.Attributes.LoadAttributes(markAttributesFile);
                            if (attributesLoaded == null)
                                attributesLoaded = loaded;
                        }

                        // Loading an attribute file replaces the content, so apply it again.
                        if (contentExplicit)
                            SetContent(mark, contentAttrs);

                        if (!string.IsNullOrWhiteSpace(frameType) &&
                            Enum.TryParse<FrameTypes>(frameType, ignoreCase: true, out var parsedFrame))
                        {
                            mark.Attributes.Frame.Type = parsedFrame;
                        }

                        if (!string.IsNullOrWhiteSpace(arrowheadType) &&
                            Enum.TryParse<ArrowheadTypes>(arrowheadType, ignoreCase: true, out var parsedArrow))
                        {
                            mark.Attributes.ArrowHead.Head = parsedArrow;
                        }

                        if (mark.Placing is LeaderLinePlacing lp)
                            mark.InsertionPoint = new Point(lp.StartPoint.X, lp.StartPoint.Y, 0);

                        var createdId = mark.GetIdentifier().ID;
                        createdIds.Add(createdId);
                        if (!mark.Modify())
                            modifyFailedIds.Add(createdId);
                    }
                    else
                    {
                        skipped++;
                    }
                }
            }

            if (createdIds.Count > 0)
                activeDrawing.CommitChanges("(MCP) CreatePartMarks");

            return new CreateMarksResult
            {
                UnsupportedAttributes = unsupported,
                CreatedCount = createdIds.Count,
                SkippedCount = skipped,
                CreatedMarkIds = createdIds,
                ModifyFailedMarkIds = modifyFailedIds,
                AttributesLoaded = attributesLoaded
            };
        }
        finally
        {
            DrawingEnumeratorBase.AutoFetch = previousAutoFetch;
        }
    }

    private static void SetContent(Mark mark, IEnumerable<string> contentAttributes)
    {
        var content = mark.Attributes.Content;
        content.Clear();
        foreach (var attribute in contentAttributes)
            content.Add(CreatePropertyElement(attribute));
    }

    public DeleteAllMarksResult DeleteAllMarks()
    {
        var activeDrawing = new DrawingHandler().GetActiveDrawing();
        if (activeDrawing == null)
            throw new DrawingNotOpenException();

        var deletedCount = 0;
        var viewEnum = activeDrawing.GetSheet().GetViews();
        while (viewEnum.MoveNext())
        {
            if (viewEnum.Current is not View view)
                continue;

            var markEnum = view.GetAllObjects(typeof(Mark));
            while (markEnum.MoveNext())
            {
                if (markEnum.Current is not Mark mark)
                    continue;

                if (mark.Delete())
                    deletedCount++;
            }
        }

        if (deletedCount > 0)
            activeDrawing.CommitChanges("(MCP) DeleteAllMarks");

        return new DeleteAllMarksResult
        {
            DeletedCount = deletedCount
        };
    }

    public SetMarkContentResult SetMarkContent(SetMarkContentRequest request)
    {
        var activeDrawing = new DrawingHandler().GetActiveDrawing();
        if (activeDrawing == null)
            throw new DrawingNotOpenException();

        var result = new SetMarkContentResult();
        var targetIds = new HashSet<int>(request.TargetIds ?? Array.Empty<int>());
        var requestedContentElements = request.RequestedContentElements ?? Array.Empty<string>();
        if (request.UpdateFontColor && !Enum.IsDefined(typeof(DrawingColors), request.FontColorValue))
        {
            return new SetMarkContentResult
            {
                Errors = { $"Invalid FontColorValue: {request.FontColorValue}" }
            };
        }

        var parsedColor = (DrawingColors)request.FontColorValue;
        var previousAutoFetch = DrawingEnumeratorBase.AutoFetch;
        DrawingEnumeratorBase.AutoFetch = false;
        try
        {
            var drawingObjects = activeDrawing.GetSheet().GetAllObjects();
            while (drawingObjects.MoveNext())
            {
                if (drawingObjects.Current is not Mark mark)
                    continue;

                var drawingId = mark.GetIdentifier().ID;
                var matches = targetIds.Contains(drawingId);

                if (!matches)
                {
                    var related = mark.GetRelatedObjects();
                    while (related.MoveNext())
                    {
                        if (related.Current is Tekla.Structures.Drawing.ModelObject relatedModelObject &&
                            targetIds.Contains(relatedModelObject.ModelIdentifier.ID))
                        {
                            matches = true;
                            break;
                        }
                    }
                }

                if (!matches)
                    continue;

                try
                {
                    if (request.UpdateContent)
                    {
                        if (!TryReplaceContent(mark, drawingId, requestedContentElements, request, parsedColor, result))
                            continue;
                    }
                    else
                    {
                        var existingElements = mark.Attributes.Content.GetEnumerator();
                        while (existingElements.MoveNext())
                        {
                            if (existingElements.Current is PropertyElement element)
                                element.Font = CreateRequestedFont(element.Font, request, parsedColor);
                        }
                    }

                    if (mark.Modify())
                        result.UpdatedObjectIds.Add(drawingId);
                    else
                        result.FailedObjectIds.Add(drawingId);
                }
                catch (Exception markEx)
                {
                    result.FailedObjectIds.Add(drawingId);
                    result.Errors.Add($"Object {drawingId}: {markEx.Message}");
                }
            }

            if (result.UpdatedObjectIds.Count > 0)
                activeDrawing.CommitChanges("(MCP) SetMarkContent");

            return result;
        }
        finally
        {
            DrawingEnumeratorBase.AutoFetch = previousAutoFetch;
        }
    }

    private static bool TryReplaceContent(
        Mark mark,
        int drawingId,
        IReadOnlyCollection<string> requestedContentElements,
        SetMarkContentRequest request,
        DrawingColors color,
        SetMarkContentResult result)
    {
        var elements = new List<PropertyElement>();
        foreach (var attribute in requestedContentElements)
        {
            var element = CreatePropertyElement(attribute);
            if (element == null)
                result.Errors.Add($"Object {drawingId}: unsupported content attribute '{attribute}'.");
            else
                elements.Add(element);
        }

        // Keep the existing content when nothing valid was requested.
        if (elements.Count == 0)
        {
            result.FailedObjectIds.Add(drawingId);
            return false;
        }

        var content = mark.Attributes.Content;
        var contentEnumerator = content.GetEnumerator();
        var existingFont = contentEnumerator.MoveNext() && contentEnumerator.Current is PropertyElement existing
            ? existing.Font
            : null;

        content.Clear();
        foreach (var element in elements)
        {
            element.Font = CreateRequestedFont(existingFont, request, color);
            content.Add(element);
        }

        return true;
    }

    private static FontAttributes CreateRequestedFont(
        FontAttributes? existingFont,
        SetMarkContentRequest request,
        DrawingColors color)
    {
        var font = existingFont != null ? (FontAttributes)existingFont.Clone() : new FontAttributes();
        if (request.UpdateFontName)
            font.Name = request.FontName;
        if (request.UpdateFontHeight)
            font.Height = request.FontHeight;
        if (request.UpdateFontColor)
            font.Color = color;
        return font;
    }
}
