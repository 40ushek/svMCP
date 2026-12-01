using System.Text.Json;
using TeklaMcpServer.Api.Drawing;
using Xunit;

namespace TeklaMcpServer.Tests;

// The EW.1 front view as the plant reads it (exclusions R,S,M), with the facts the agent asks there.
// The case lives in the local, untracked corpus (cases/); without it these tests check nothing, like
// the other corpus tests.
public sealed class DimensionFactsTests
{
    private const string Case = "026102ef-651b-4dd1-8ffe-dd701d5ee510_12447_84775129.json";

    [Fact]
    public void BottomLocationIsContainedInTopLocationButNotTheOtherWay()
    {
        if (CasePath() == null) return;
        var (provider, context, plan) = Panel();
        var answers = Ask(provider, context, plan,
            """[{"ask":"contained","chain":"Bottom-location","in":"Top-location"},{"ask":"contained","chain":"Top-location","in":"Bottom-location"}]""");
        Assert.True(answers[0].GetProperty("contained").GetBoolean());
        Assert.False(answers[1].GetProperty("contained").GetBoolean());
        Assert.Single(answers[1].GetProperty("missing").EnumerateArray());
    }

    [Fact]
    public void TheFirst45OfTheBottomChainIsTheWidthOfOneStud()
    {
        if (CasePath() == null) return;
        var (provider, context, plan) = Panel();
        var answer = Ask(provider, context, plan, """[{"ask":"partSize","chain":"Bottom-location","segment":0}]""")[0];
        Assert.Equal(45, answer.GetProperty("span").GetDouble());
        Assert.Contains(answer.GetProperty("sameParts").EnumerateArray(), part => part.GetProperty("equalsSpan").GetBoolean());
    }

    [Fact]
    public void CoversNamesTheDimensionsANewSelectionWouldLose()
    {
        if (CasePath() == null) return;
        // The old dimensions are the Top and Left location chains as they stand.
        var source = ViewDimensionContextCaseStore.Load(CasePath()!).ToContext();
        var (provider, context, plan) = Panel(Existing(Chain(source, "Top-location", 'X'), Chain(source, "Left-location", 'Y')));
        var keep = Ask(provider, context, plan, """[{"ask":"covers","chains":["Top-location","Left-location"]}]""")[0];
        Assert.True(keep.GetProperty("covered").GetBoolean());
        var lose = Ask(provider, context, plan, """[{"ask":"covers","chains":["Left-location"]}]""")[0];
        Assert.False(lose.GetProperty("covered").GetBoolean());
        Assert.Equal("X", Assert.Single(lose.GetProperty("lost").EnumerateArray()).GetProperty("axis").GetString());
    }

    [Fact]
    public void TheViewQuestionGivesEveryRuleFactInOneAnswer()
    {
        if (CasePath() == null) return;
        var (provider, context, plan) = Panel();
        var view = Ask(provider, context, plan, """[{"ask":"view"}]""")[0];

        var chains = view.GetProperty("chains").EnumerateArray().ToDictionary(c => c.GetProperty("key").GetString()!);
        var bottom = chains["Bottom-location"];
        Assert.Equal(45, bottom.GetProperty("partSizeSegments")[0].GetProperty("span").GetDouble());
        Assert.True(bottom.GetProperty("pointIds").GetArrayLength() > 2);
        var contained = view.GetProperty("contained").EnumerateArray().ToArray();
        Assert.Contains(contained, c => c.GetProperty("chain").GetString() == "Bottom-location"
            && c.GetProperty("in").GetString() == "Top-location" && c.GetProperty("contained").GetBoolean());
        Assert.DoesNotContain(contained, c => c.GetProperty("in").GetString()!.EndsWith("overall"));
        Assert.Empty(view.GetProperty("replaceAllLoses").EnumerateArray());
        // An overall always stays: it is never offered as a part-size span.
        Assert.All(chains.Values.Where(c => c.GetProperty("kind").GetString() == "overall"),
            c => Assert.Empty(c.GetProperty("partSizeSegments").EnumerateArray()));
    }

    [Fact]
    public void AnUnknownQuestionIsAnsweredWithTheSupportedOnes()
    {
        if (CasePath() == null) return;
        var (provider, context, plan) = Panel();
        var answer = Ask(provider, context, plan, """[{"ask":"studFamily","chain":"Top-location"}]""")[0];
        Assert.Contains("supported", answer.GetProperty("error").GetString());
    }

    private static (ViewDimensionContextProvider, ViewDimensionContext, string) Panel(GetDimensionsResult? sheet = null)
    {
        var context = ViewDimensionContextCaseStore.Load(CasePath()!).ToContext();
        var provider = new ViewDimensionContextProvider(() => "drawing-a", (_, _) => context, () => { },
            (_, _) => new CreateDimensionResult(), readDimensions: _ => sheet ?? new GetDimensionsResult(),
            validateAttributes: _ => { });
        provider.Get(context.ViewId);
        var plan = context.Query("chainDetails", ruleSet: "panel").GetProperty("previewPlanId").GetString()!;
        return (provider, context, plan);
    }

    private static JsonElement[] Ask(ViewDimensionContextProvider provider, ViewDimensionContext context, string plan, string questions) =>
        provider.Facts(context.ViewId, context.ContextId, plan, questions).GetProperty("answers").EnumerateArray().ToArray();

    private static (string Type, double[] At) Chain(ViewDimensionContext context, string key, char axis)
    {
        var chain = context.Query("chainDetails", ruleSet: "panel").GetProperty("chainPreview").EnumerateArray()
            .SelectMany(row => row.GetProperty("chains").EnumerateArray()).Single(c => c.GetProperty("key").GetString() == key);
        var ids = chain.GetProperty("pointIds").EnumerateArray().Select(id => id.GetString()!).ToArray();
        var points = context.ResolvePointIds(ids, chain.GetProperty("direction").GetString()!);
        return (axis == 'X' ? "Horizontal" : "Vertical",
            Enumerable.Range(0, ids.Length).Select(i => points[3 * i + (axis == 'X' ? 0 : 1)]).ToArray());
    }

    // Dimensions on the sheet given by their positions along their own axis; the other coordinate
    // does not take part in coverage.
    private static GetDimensionsResult Existing(params (string Type, double[] At)[] dimensions) => new() {
        Groups = dimensions.Select((dimension, index) => new DimensionGroupInfo {
            DimensionType = dimension.Type,
            Items = [new DimensionItemInfo {
                Id = 100 + index, DimensionType = dimension.Type,
                PointList = dimension.At.Select((at, i) => new DrawingPointInfo {
                    X = dimension.Type == "Horizontal" ? at : 0, Y = dimension.Type == "Horizontal" ? 0 : at, Order = i
                }).ToList()
            }]
        }).ToList()
    };

    private static string? CasePath()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "cases", "dimension_context_cases", Case);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }
}
