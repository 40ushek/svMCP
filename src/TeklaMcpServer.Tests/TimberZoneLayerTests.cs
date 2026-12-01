using TeklaMcpServer.Api.Drawing;
using Xunit;

namespace TeklaMcpServer.Tests;

// A timber layer drawing measures its own zone's parts from the layer beneath.
public sealed class TimberZoneLayerTests
{
    [Fact]
    public void ALayerDrawingMeasuresItsOwnZoneFromThePreviousOne()
    {
        var (rules, reference) = TeklaViewDimensionContextReader.ZoneLayers("2", [PartExclusionRule.ByPrefix("R")], []);

        Assert.Equal(["exclude-prefix:R", "exclude-zone-not:2"], rules.Select(rule => rule.Id));
        Assert.Equal(["1"], reference);
    }

    [Fact]
    public void TheFrameStandsAloneAndAGivenReferenceIsKept()
    {
        Assert.Empty(TeklaViewDimensionContextReader.ZoneLayers("0", [], []).ReferenceZones);
        Assert.Equal(["0"], TeklaViewDimensionContextReader.ZoneLayers("2", [], ["0"]).ReferenceZones);
    }

    [Fact]
    public void ADrawingWithoutAZoneChangesNothing()
    {
        var (rules, reference) = TeklaViewDimensionContextReader.ZoneLayers(" ", [], []);
        Assert.Empty(rules);
        Assert.Empty(reference);
    }

    [Theory]
    [InlineData("Zone = 1", "1")]
    [InlineData("zone=12", "12")]
    [InlineData("Ozone = 3", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void TheLayerIsReadFromTitle3WhenTheDrawingHasNoZoneAttribute(string? title, string? zone) =>
        Assert.Equal(zone, TeklaViewDimensionContextReader.ZoneFromTitle(title));

    [Theory]
    [InlineData("1", false)]
    [InlineData("0", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    public void APartOfAnotherReadZoneLeavesTheMeasuredLayer(string? zone, bool excluded)
    {
        var classifier = new PartRoleClassifier([PartExclusionRule.OutsideZone("1")]);
        Assert.Equal(excluded ? PartRole.Excluded : PartRole.Included,
            classifier.ClassifyProperties("T", zone: zone).Role);
    }
}
