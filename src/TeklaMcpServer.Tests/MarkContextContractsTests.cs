using TeklaMcpServer.Api.Drawing;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class MarkContextContractsTests
{
    [Fact]
    public void MarksViewContext_IsEmpty_DependsOnlyOnMarks()
    {
        var context = new MarksViewContext();
        context.Warnings.Add("warn");

        Assert.True(context.IsEmpty);

        context.Marks.Add(new MarkContext { MarkId = 1 });

        Assert.False(context.IsEmpty);
    }

    [Fact]
    public void MarkContext_Flags_AreSimpleRuntimeFields()
    {
        var context = new MarkContext
        {
            MarkId = 7,
            HasLeaderLine = true,
            CanMove = true,
        };

        Assert.True(context.HasLeaderLine);
        Assert.True(context.CanMove);

        context.HasLeaderLine = false;
        context.CanMove = false;

        Assert.False(context.HasLeaderLine);
        Assert.False(context.CanMove);
    }
}
