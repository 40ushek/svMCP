using TeklaMcpServer.Api.Drawing;
using TeklaMcpServer.Api.Drawing.ViewLayout;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class DrawingLayoutScorerTests
{
    private static readonly DrawingLayoutScorer Scorer = new();

    [Fact]
    public void Evaluate_RejectsViewOutsideUsableSheetBounds()
    {
        var candidate = CreateCandidate(CandidateView(7, "DetailView", new ReservedRect(95, 40, 115, 60), "Detail"));
        candidate.ReservedLayout = new DrawingReservedLayoutContext { Margin = 10 };

        var evaluation = Scorer.Evaluate(candidate);

        Assert.False(evaluation.IsFeasible);
        Assert.Equal(1, evaluation.Validation.OutOfBoundsCount);
        Assert.Contains(evaluation.Validation.Diagnostics, item => item.Contains("score:view-out-of-bounds:view=7"));
    }

    [Fact]
    public void Score_UsesBoundingBox_WhenAvailable()
    {
        var breakdown = Scorer.Score(CreateContext(200, 100,
            [CreateView(1, "BaseProjected", 20, 100, 100, 80, 40, new ReservedRect(10, 20, 30, 50))])).Breakdown;

        Assert.Equal(1, breakdown.ScoredViewCount);
        Assert.Equal(1, breakdown.BBoxRectCount);
        Assert.Equal(0, breakdown.FallbackRectCount);
        Assert.Equal(600, breakdown.TotalViewArea, 3);
    }

    [Fact]
    public void Score_FallsBackToOriginAndSize_WhenBoundingBoxIsMissing()
    {
        var breakdown = Scorer.Score(CreateContext(200, 100, [CreateView(1, "BaseProjected", 20, 50, 40, 20, 10)])).Breakdown;

        Assert.Equal(1, breakdown.ScoredViewCount);
        Assert.Equal(0, breakdown.BBoxRectCount);
        Assert.Equal(1, breakdown.FallbackRectCount);
        Assert.Equal(200, breakdown.TotalViewArea, 3);
    }

    [Fact]
    public void Score_UsesUnionArea_ForReservedLayoutInFillRatio()
    {
        var breakdown = Scorer.Score(CreateContext(100, 100,
            [CreateView(1, "BaseProjected", 20, 35, 25, 70, 50, new ReservedRect(0, 0, 70, 50))],
            [new ReservedRect(0, 0, 20, 100), new ReservedRect(10, 0, 30, 100)])).Breakdown;

        Assert.Equal(10_000, breakdown.SheetArea, 3);
        Assert.Equal(3_000, breakdown.ReservedAreaUnion, 3);
        Assert.Equal(7_000, breakdown.AvailableSheetArea, 3);
        Assert.Equal(3_500, breakdown.TotalViewArea, 3);
        Assert.Equal(0.5, breakdown.FillRatioRaw, 3);
        Assert.Equal(0.5, breakdown.FillRatioScore, 3);
    }

    [Fact]
    public void Score_ExcludesDetailViews_FromUniformScale()
    {
        var breakdown = Scorer.Score(CreateContext(200, 100,
        [
            CreateView(1, "BaseProjected", 10, 10, 10, 20, 20, new ReservedRect(0, 0, 20, 20)),
            CreateView(2, "Section", 10, 40, 10, 20, 20, new ReservedRect(30, 0, 50, 20)),
            CreateView(3, "Detail", 2, 70, 10, 20, 20, new ReservedRect(60, 0, 80, 20))
        ])).Breakdown;

        Assert.Equal(2, breakdown.NonDetailViewCount);
        Assert.Equal(1.0, breakdown.UniformScaleScore, 6);
    }

    [Fact]
    public void Score_Detects_ViewAndReservedOverlaps()
    {
        var breakdown = Scorer.Score(CreateContext(100, 100,
            [
                CreateView(1, "BaseProjected", 10, 20, 20, 30, 30, new ReservedRect(10, 10, 40, 40)),
                CreateView(2, "BaseProjected", 10, 35, 35, 30, 30, new ReservedRect(25, 25, 55, 55))
            ],
            [new ReservedRect(0, 0, 15, 15), new ReservedRect(5, 5, 20, 20)])).Breakdown;

        Assert.Equal(1, breakdown.ViewOverlapCount);
        Assert.Equal(225, breakdown.ViewOverlapArea, 3);
        Assert.Equal(1, breakdown.ReservedOverlapCount);
        Assert.Equal(100, breakdown.ReservedOverlapArea, 3);
        Assert.True(breakdown.ViewOverlapPenalty > 0);
        Assert.True(breakdown.ReservedOverlapPenalty > 0);
    }

    [Fact]
    public void Evaluate_Ignores_ViewOverlap_WhenModel3DIsInvolved()
    {
        var evaluation = Scorer.Evaluate(CreateCandidate(
            CandidateView(1, "", new ReservedRect(10, 10, 50, 50)),
            CandidateView(2, "", new ReservedRect(30, 30, 70, 70), "Model3D")));

        Assert.True(evaluation.IsFeasible);
        Assert.Equal(0, evaluation.Validation.ViewOverlapCount);
        Assert.Equal(0, evaluation.Validation.ViewOverlapArea);
    }

    [Fact]
    public void Score_PenalizesViewsTouchingUsableEdge()
    {
        var centered = CreateContext(100, 100,
            [CreateView(1, "BaseProjected", 20, 50, 50, 30, 30, new ReservedRect(35, 35, 65, 65))], reservedMargin: 10);
        var touching = CreateContext(100, 100,
            [CreateView(1, "BaseProjected", 20, 25, 50, 30, 30, new ReservedRect(10, 35, 40, 65))], reservedMargin: 10);

        AssertPenalized(Scorer.Score(centered), Scorer.Score(touching), score => score.Breakdown.EdgeMarginPenalty);
    }

    [Fact]
    public void Score_PenalizesCandidatePreferredSideMismatch()
    {
        var strictScore = Scorer.Score(SectionPlacedAt("Top"));
        var fallbackScore = Scorer.Score(SectionPlacedAt("Left"));

        Assert.Equal(0.0, strictScore.Breakdown.PreferredSidePenalty, 6);
        Assert.Equal(1.0, fallbackScore.Breakdown.PreferredSidePenalty, 6);
        Assert.True(strictScore.TotalScore > fallbackScore.TotalScore);

        static DrawingLayoutCandidate SectionPlacedAt(string actualSide) => CreateCandidate(
            CandidateView(1, "FrontView", new ReservedRect(35, 35, 65, 65)),
            CandidateView(2, "SectionView", new ReservedRect(40, 70, 60, 80), "Section", "Top", actualSide));
    }

    [Fact]
    public void Score_PenalizesLessCompactCandidate()
    {
        var compact = CreateCandidateWithRects(new ReservedRect(20, 20, 40, 40), new ReservedRect(45, 20, 65, 40));
        var spread = CreateCandidateWithRects(new ReservedRect(5, 5, 25, 25), new ReservedRect(75, 75, 95, 95));

        AssertPenalized(Scorer.Score(compact), Scorer.Score(spread), score => score.Breakdown.CompactnessPenalty);
    }

    [Fact]
    public void Score_PenalizesCandidateFallbackStackOrderInversions()
    {
        var orderedScore = Scorer.Score(CreateCandidateWithStackOrder([10, 20], [10, 20]));
        var invertedScore = Scorer.Score(CreateCandidateWithStackOrder([10, 20], [20, 10]));

        Assert.Equal(0.0, orderedScore.Breakdown.StackOrderPenalty, 6);
        Assert.Equal(1.0, invertedScore.Breakdown.StackOrderPenalty, 6);
        Assert.True(orderedScore.TotalScore > invertedScore.TotalScore);
        Assert.Contains(invertedScore.Diagnostics, item => item.Contains("score:stack-order"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // without a front view the top view is the axis the others are held to
    public void Score_PenalizesProjectedMainViewsOffAxis(bool withFront)
    {
        var alignedScore = Scorer.Score(ProjectedViews(center: 50));
        var shiftedScore = Scorer.Score(ProjectedViews(center: 80));

        Assert.Equal(0.0, alignedScore.Breakdown.ProjectedAxisPenalty, 6);
        AssertPenalized(alignedScore, shiftedScore, score => score.Breakdown.ProjectedAxisPenalty);

        DrawingLayoutCandidate ProjectedViews(double center) => withFront
            ? CreateCandidate(
                CandidateView(1, "FrontView", new ReservedRect(40, 40, 60, 60)),
                CandidateView(2, "TopView", new ReservedRect(center - 10, 70, center + 10, 80), preferredSide: "Top"),
                CandidateView(3, "BackView", new ReservedRect(20, center - 10, 30, center + 10), preferredSide: "Left"))
            : CreateCandidate(
                CandidateView(2, "TopView", new ReservedRect(40, 70, 60, 80), preferredSide: "Top"),
                CandidateView(3, "BottomView", new ReservedRect(center - 10, 20, center + 10, 30), preferredSide: "Bottom"));
    }

    [Fact]
    public void Score_ReportsMissingViewRect_WhenWorkspaceCannotBuildLayoutRect()
    {
        var score = Scorer.Score(CreateContext(100, 100, [CreateView(1, "BaseProjected", 10, 20, 20, 0, 30)]));

        Assert.Equal(0, score.Breakdown.ScoredViewCount);
        Assert.Contains("score:view-rect-missing:view=1", score.Diagnostics);
    }

    [Fact]
    public void Score_AcceptsLayoutCandidate()
    {
        var score = Scorer.Score(CreateCandidate(CandidateView(1, "FrontView", new ReservedRect(5, 5, 35, 35))));

        Assert.Equal(1, score.Breakdown.ScoredViewCount);
        Assert.Equal(900, score.Breakdown.TotalViewArea, 3);
    }

    [Fact]
    public void Evaluate_ReportsCandidateFeasibilityDiagnostics()
    {
        var candidate = CreateCandidate(
            CandidateView(1, "FrontView", new ReservedRect(10, 10, 40, 40)),
            CandidateView(2, "TopView", new ReservedRect(25, 25, 55, 55)),
            CandidateView(3, "SectionView", null, "Section"));
        candidate.ReservedLayout = new DrawingReservedLayoutContext { Areas = [new ReservedRect(0, 0, 20, 20)] };
        candidate.Diagnostics = ["candidate:source=test"];

        var evaluation = Scorer.Evaluate(candidate);

        Assert.False(evaluation.IsFeasible);
        Assert.Equal(candidate, evaluation.Candidate);
        Assert.Equal(1, evaluation.Validation.MissingRectCount);
        Assert.Equal(1, evaluation.Validation.ViewOverlapCount);
        Assert.Equal(1, evaluation.Validation.ReservedOverlapCount);
        Assert.Contains("candidate:source=test", evaluation.Validation.Diagnostics);
        Assert.Contains("score:view-rect-missing:view=3", evaluation.Validation.Diagnostics);
    }

    private static void AssertPenalized(
        DrawingLayoutScore better, DrawingLayoutScore worse, Func<DrawingLayoutScore, double> penalty)
    {
        Assert.True(penalty(worse) > penalty(better));
        Assert.True(better.TotalScore > worse.TotalScore);
    }

    private static DrawingContext CreateContext(
        double sheetWidth,
        double sheetHeight,
        List<DrawingViewInfo> views,
        List<ReservedRect>? reservedAreas = null,
        double reservedMargin = 0.0) => new()
    {
        Sheet = new DrawingSheetContext { Width = sheetWidth, Height = sheetHeight },
        Views = views,
        ReservedLayout = new DrawingReservedLayoutContext { Margin = reservedMargin, Areas = reservedAreas ?? [] }
    };

    private static DrawingViewInfo CreateView(
        int id,
        string semanticKind,
        double scale,
        double originX,
        double originY,
        double width,
        double height,
        ReservedRect? bbox = null) => new()
    {
        Id = id,
        ViewType = "FrontView",
        SemanticKind = semanticKind,
        Name = $"view-{id}",
        OriginX = originX,
        OriginY = originY,
        Scale = scale,
        Width = width,
        Height = height,
        BBoxMinX = bbox?.MinX,
        BBoxMinY = bbox?.MinY,
        BBoxMaxX = bbox?.MaxX,
        BBoxMaxY = bbox?.MaxY
    };

    private static DrawingLayoutCandidate CreateCandidate(params DrawingLayoutCandidateView[] views) => new()
    {
        Name = "candidate",
        Sheet = new DrawingSheetContext { Width = 100, Height = 100 },
        Views = views.ToList()
    };

    /// <summary>A view standing on its preferred side unless <paramref name="actualSide"/> says otherwise.</summary>
    private static DrawingLayoutCandidateView CandidateView(
        int id,
        string viewType,
        ReservedRect? rect,
        string semanticKind = "BaseProjected",
        string preferredSide = "",
        string? actualSide = null) => new()
    {
        Id = id,
        ViewType = viewType,
        SemanticKind = semanticKind,
        Scale = 20,
        Width = rect?.Width ?? 0,
        Height = rect?.Height ?? 30,
        LayoutRect = rect,
        PreferredPlacementSide = preferredSide,
        ActualPlacementSide = actualSide ?? preferredSide
    };

    private static DrawingLayoutCandidate CreateCandidateWithRects(params ReservedRect[] rects) =>
        CreateCandidate(rects.Select((rect, index) => CandidateView(index + 1, "FrontView", rect)).ToArray());

    private static DrawingLayoutCandidate CreateCandidateWithStackOrder(List<int> expectedViewIds, List<int> actualViewIds)
    {
        var candidate = CreateCandidateWithRects(
            new ReservedRect(35, 35, 65, 65),
            new ReservedRect(10, 70, 30, 80),
            new ReservedRect(10, 50, 30, 60));

        candidate.StackOrderGroups.Add(new DrawingLayoutCandidateStackOrderGroup
        {
            PreferredPlacementSide = "Top",
            ActualPlacementSide = "Left",
            ViewType = "SectionView",
            ExpectedViewIds = expectedViewIds,
            ActualViewIds = actualViewIds
        });

        return candidate;
    }
}
