using System.Linq;
using System.Reflection;
using Tekla.Structures.Filtering;
using TeklaMcpServer.Api.Filtering;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class FilterExpressionTests
{
    private const string A = "Part|NAME|IS_EQUAL|A";
    private const string B = "Part|NAME|IS_EQUAL|B";
    private const string C = "Part|NAME|IS_EQUAL|C";

    // The item accessors are not public in the Tekla assembly.
    private static object? ReadProperty(BinaryFilterExpressionItem item, string name)
        => typeof(BinaryFilterExpressionItem)
            .GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
            .GetValue(item);

    private static BinaryFilterOperatorType OperatorOf(BinaryFilterExpressionItem item)
        => (BinaryFilterOperatorType)ReadProperty(item, "BinaryFilterItemOperatorType")!;

    [Theory]
    [InlineData("OR")]
    [InlineData("or")]
    public void PlainCriteria_OperatorLinksRuleToTheNextOne(string or)
    {
        var filter = FilterHelper.BuildFilterExpressionsWithParentheses($"{A}|{or};{B}|AND;{C}");

        Assert.Equal(3, filter.Count);
        Assert.Equal(BinaryFilterOperatorType.BOOLEAN_OR, OperatorOf(filter[0]));
        Assert.Equal(BinaryFilterOperatorType.BOOLEAN_AND, OperatorOf(filter[1]));
    }

    [Fact]
    public void ParenthesisedCriteria_SupportNestedGroups()
    {
        var filter = FilterHelper.BuildFilterExpressionsWithParentheses($"({A}|OR;({B}|AND;{C}))");

        Assert.Equal(2, filter.Count);
        Assert.Equal(BinaryFilterOperatorType.BOOLEAN_OR, OperatorOf(filter[0]));
        var nested = Assert.IsType<BinaryFilterExpressionCollection>(ReadProperty(filter[1], "FilterExpression"));
        Assert.Equal(2, nested.Count);
        Assert.Equal(BinaryFilterOperatorType.BOOLEAN_AND, OperatorOf(nested[0]));
    }

    [Fact]
    public void ParenthesisedCriteria_CombineGroups()
    {
        var filter = FilterHelper.BuildFilterExpressionsWithParentheses($"({A}|OR;{B})|and;({C})");

        Assert.Equal(2, filter.Count);
        Assert.Equal(BinaryFilterOperatorType.BOOLEAN_AND, OperatorOf(filter[0]));
    }

    [Theory]
    [InlineData("Part|CLASS|IS_EQUAL|3|AND;Part|HEA300")]
    [InlineData("Part|CLASS|LESS_THAN|3")]
    [InlineData("Part|NAME|LIKE|A")]
    [InlineData("Part|CLASS|IS_EQUAL|abc")]
    [InlineData("Object|Type|IS_EQUAL|PRAT")]
    [InlineData("Nothing|NAME|IS_EQUAL|A")]
    public void InvalidCriteria_AreRejectedInsteadOfWideningTheFilter(string criteria)
        => Assert.Throws<FilterExpressionException>(() => FilterHelper.BuildFilterExpressionsWithParentheses(criteria));

    [Theory]
    [InlineData("Template|ASSEMBLY_POS|STARTS_WITH|1")]
    [InlineData("Template|WEIGHT|GREATER_THAN|30.5")]
    [InlineData("Object|Type|IS_EQUAL|WELD")]
    [InlineData("Object|Type|IS_EQUAL|PART")]
    [InlineData("Part|CLASS|SMALLER_THAN|3")]
    [InlineData("Surface|TYPE|IS_EQUAL|A")]
    [InlineData("ConstructionObject|PHASE|IS_EQUAL|1")]
    [InlineData("Bolt|HOLE1TYPE|IS_EQUAL|A")]
    [InlineData("Part|NAME|IS_EQUAL|A;")]
    public void ValidCriteria_BuildSingleRule(string criteria)
        => Assert.Single(FilterHelper.BuildFilterExpressionsWithParentheses(criteria).Cast<object>());

    [Fact]
    public void ParenthesisedCriteria_IgnoreAnOperatorAfterTheLastRule()
    {
        var filter = FilterHelper.BuildFilterExpressionsWithParentheses($"({A}|OR;{B}|OR;)|AND;({C})");

        Assert.Equal(2, filter.Count);
        Assert.Equal(BinaryFilterOperatorType.BOOLEAN_AND, OperatorOf(filter[0]));
    }
}
