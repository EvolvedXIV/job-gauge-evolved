using System.Linq;
using System.Numerics;
using JobGaugeEvolved.Configuration;
using JobGaugeEvolved.Rendering;
using Xunit;

namespace JobGaugeEvolved.Tests;

public class FillFollowTests
{
    private static readonly Vector2 Liquid = new(80, 100);

    [Theory]
    [InlineData(0f, 50f)]      // empty: the bottom edge
    [InlineData(0.25f, 25f)]
    [InlineData(0.5f, 0f)]     // half: the middle
    [InlineData(1f, -50f)]     // full: the top edge
    [InlineData(2f, -50f)]     // clamped
    public void TheEdgeIsTheTopOfWhatTheFillLeaves(float fill, float y)
    {
        var edge = LayerGeometry.FillEdge(new Placement(Vector2.Zero, 1f, 0f, false, false), Liquid, fill);
        Assert.Equal(0f, edge.X, 0.001f);
        Assert.Equal(y, edge.Y, 0.001f);
    }

    [Fact]
    public void TheEdgeMatchesTheCroppedQuad()
    {
        var at = new Placement(new Vector2(30, -20), 1.5f, 25f, false, false);
        var quad = LayerGeometry.Quad(at, Liquid, Vector2.Zero, Vector2.One, cropTop: 1f - 0.4f);
        var edge = LayerGeometry.FillEdge(at, Liquid, 0.4f);
        var middleOfTop = (quad.TL + quad.TR) / 2f;
        Assert.Equal(middleOfTop.X, edge.X, 0.001f);
        Assert.Equal(middleOfTop.Y, edge.Y, 0.001f);
    }

    [Fact]
    public void FlipsDoNotMoveTheEdge()
    {
        var plain = new Placement(new Vector2(5, 5), 2f, 10f, false, false);
        var flipped = plain with { FlipX = true, FlipY = true };
        Assert.Equal(LayerGeometry.FillEdge(plain, Liquid, 0.3f), LayerGeometry.FillEdge(flipped, Liquid, 0.3f));
    }

    [Fact]
    public void EveryLayerGetsItsOwnIdAndKeepsIt()
    {
        var design = new GaugeDesign
        {
            Layers =
            {
                new DesignLayer { Name = "Liquid", Id = 7 },
                new DesignLayer { Name = "Copy", Id = 7 },
                new DesignLayer { Name = "Group", Kind = LayerKind.Group, Children = { new DesignLayer { Name = "Inside" } } },
            },
        };
        design.Sanitize();
        var ids = design.AllLayers().Select(l => l.Id).ToArray();
        Assert.Equal(ids.Length, ids.Distinct().Count());
        Assert.All(ids, id => Assert.True(id > 0));
        Assert.Equal(7, design.Layers[0].Id);   // the first keeps its id: followers may refer to it
        Assert.Same(design.Layers[2].Children[0], design.LayerById(design.Layers[2].Children[0].Id));
        Assert.Null(design.LayerById(0));
    }

    [Fact]
    public void FollowingIsSavedAndClamped()
    {
        var design = new GaugeDesign
        {
            Layers =
            {
                new DesignLayer { Name = "Liquid", Id = 1, Fill = FillSource.SerpentOffering },
                new DesignLayer { Name = "Surface", Id = 2, Kind = LayerKind.Animation, Follow = LayerFollow.FillEdge, FollowLayer = 1 },
            },
        };
        var back = GaugeDesign.FromJson(design.ToJson())!;
        Assert.Equal(LayerFollow.FillEdge, back.Layers[1].Follow);
        Assert.Same(back.Layers[0], back.LayerById(back.Layers[1].FollowLayer));

        var bad = new DesignLayer { Follow = (LayerFollow)9 };
        bad.Sanitize();
        Assert.Equal(LayerFollow.None, bad.Follow);
    }

    [Fact]
    public void DesignsFromBeforeGetIds()
    {
        var design = GaugeDesign.FromJson("{\"Version\":1,\"Layers\":[{\"Name\":\"A\"},{\"Name\":\"B\"}]}")!;
        Assert.Equal(new[] { 1, 2 }, design.Layers.Select(l => l.Id));
        Assert.All(design.Layers, l => Assert.Equal(LayerFollow.None, l.Follow));
    }
}
