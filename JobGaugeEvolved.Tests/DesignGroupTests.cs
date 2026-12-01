using System.Linq;
using System.Numerics;
using JobGaugeEvolved.Configuration;
using Xunit;

namespace JobGaugeEvolved.Tests;

public class DesignGroupTests
{
    private static DesignLayer Part(string name) => new() { Name = name, Uld = "ui/uld/JobHudRDB1.uld", List = 1, Part = 1 };

    private static GaugeDesign Nested() => new()
    {
        Layers =
        {
            Part("Background"),
            new DesignLayer
            {
                Name = "Frame", Kind = LayerKind.Group, Position = new Vector2(10, 0), ShowWhen = LayerCondition.Reawakened,
                Children =
                {
                    Part("Ring"),
                    new DesignLayer { Name = "Gems", Kind = LayerKind.Group, Children = { Part("Gem 1"), Part("Gem 2") } },
                },
            },
        },
    };

    [Fact]
    public void GroupsAreCopiedWithEverythingInThem()
    {
        var design = Nested();
        var copy = design.Clone();
        copy.Layers[1].Children[1].Children[0].Name = "Changed";
        copy.Layers[1].Children.RemoveAt(0);
        Assert.Equal("Gem 1", design.Layers[1].Children[1].Children[0].Name);
        Assert.Equal(2, design.Layers[1].Children.Count);
    }

    [Fact]
    public void GroupsSurviveCopyAndPaste()
    {
        var design = Nested();
        design.Sanitize();   // as the designer always has it (layers get their ids)
        var back = GaugeDesign.FromJson(design.ToJson());
        Assert.NotNull(back);
        Assert.Equal(design.ToJson(), back!.ToJson());
        Assert.Equal(new[] { "Background", "Frame", "Ring", "Gems", "Gem 1", "Gem 2" }, back.AllLayers().Select(l => l.Name));
        Assert.Equal(LayerCondition.Reawakened, back.Layers[1].ShowWhen);
    }

    [Fact]
    public void OnlyGroupsHoldLayers()
    {
        var design = GaugeDesign.FromJson(
            "{\"Version\":1,\"Layers\":[{\"Name\":\"Part\",\"Kind\":\"Part\",\"Children\":[{\"Name\":\"Stray\"}]},{\"Name\":\"G\",\"Kind\":\"Group\",\"Children\":[null,{\"Name\":\"Kept\"}]}]}");
        Assert.NotNull(design);
        Assert.Empty(design!.Layers[0].Children);
        Assert.Equal("Kept", Assert.Single(design.Layers[1].Children).Name);
    }

    [Fact]
    public void GroupsGoOnlySoDeep()
    {
        var root = new DesignLayer { Kind = LayerKind.Group };
        var current = root;
        for (var i = 0; i < DesignLayer.MaxDepth + 3; i++) {
            var next = new DesignLayer { Kind = LayerKind.Group, Name = $"Level {i + 1}" };
            current.Children.Add(next);
            current = next;
        }

        root.Sanitize();
        var depth = 0;
        for (var layer = root; layer.Children.Count > 0; layer = layer.Children[0]) {
            depth++;
        }

        Assert.Equal(DesignLayer.MaxDepth, depth);
    }

    [Fact]
    public void AnimationLayersInsideGroupsStillCount()
    {
        var design = Nested();
        design.Layers[1].Children.Add(new DesignLayer { Kind = LayerKind.Animation, Animation = 4 });
        Assert.Single(design.AllLayers(), l => l.Kind == LayerKind.Animation && l.Animation == 4);
    }

    [Fact]
    public void DesignsWithoutGroupsLoadAsBefore()
    {
        var design = GaugeDesign.FromJson("{\"Version\":1,\"Layers\":[{\"Name\":\"Glow\",\"Kind\":\"Part\"}]}");
        Assert.NotNull(design);
        Assert.Empty(design!.Layers[0].Children);
        Assert.Equal(3, (int)LayerKind.Group);   // appended after Part, Text and Animation: saved designs keep their kinds' numbers
    }
}

public class LayerTreeTests
{
    // The list shows the front at the top: a higher index in the same list is above.
    [Fact]
    public void ALayerFromAboveGoesOnTopOfTheGroup() =>
        Assert.Equal(3, LayerTree.IndexForMoveInto([5], [2], childCount: 3));

    [Fact]
    public void ALayerFromBelowGoesAtTheBottomOfTheGroup() =>
        Assert.Equal(0, LayerTree.IndexForMoveInto([1], [2], childCount: 3));

    [Fact]
    public void AboveAndBelowAreDecidedWhereThePathsPart()
    {
        // A layer inside another group, which is above the target group: on top.
        Assert.Equal(4, LayerTree.IndexForMoveInto([3, 0, 1], [2], childCount: 4));

        // A layer at the top level, below a group nested in a group above it: at the bottom.
        Assert.Equal(0, LayerTree.IndexForMoveInto([1], [4, 2], childCount: 2));

        // Siblings inside the same group.
        Assert.Equal(2, LayerTree.IndexForMoveInto([0, 3], [0, 1], childCount: 2));
        Assert.Equal(0, LayerTree.IndexForMoveInto([0, 0], [0, 1], childCount: 2));
    }

    [Fact]
    public void ALayerAlreadyInsideStaysAboveThePartItCameFrom()
    {
        // From group 2's sub-group at 1, into group 2 itself: just above that sub-group.
        Assert.Equal(2, LayerTree.IndexForMoveInto([2, 1, 0], [2], childCount: 3));
        Assert.Equal(3, LayerTree.IndexForMoveInto([2, 2, 4], [2], childCount: 3));
    }
}
