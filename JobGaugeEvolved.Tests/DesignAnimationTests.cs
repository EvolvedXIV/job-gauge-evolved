using System;
using System.Numerics;
using JobGaugeEvolved.Configuration;
using JobGaugeEvolved.Rendering;
using Xunit;

namespace JobGaugeEvolved.Tests;

public class DesignAnimationTests
{
    private static DesignAnimation Animation(int frames, float fps = 10f)
    {
        var animation = new DesignAnimation { Id = 3, Name = "Swirl", FrameRate = fps };
        for (var i = 0; i < frames; i++) {
            animation.Frames.Add(new AnimationFrame { Uld = "ui/uld/JobHudRDB1.uld", List = 2, Part = i });
        }

        return animation;
    }

    [Theory]
    [InlineData(0.0, 0)]
    [InlineData(0.09, 0)]
    [InlineData(0.1, 1)]
    [InlineData(0.39, 3)]
    [InlineData(0.4, 0)]       // four frames at 10 fps loop every 0.4 s
    [InlineData(12.25, 2)]
    public void FramesFollowTheFrameRateAndLoop(double seconds, int frame) =>
        Assert.Equal(frame, Animation(4).FrameAt(seconds));

    [Fact]
    public void WithoutFramesThereIsNothingToShow()
    {
        Assert.Equal(-1, Animation(0).FrameAt(1.0));
        Assert.Equal(0, Animation(3).FrameAt(double.NaN));
        Assert.Equal(1, Animation(4).FrameAt(-0.25));   // never a negative index
    }

    [Fact]
    public void AnAnimationIsCopiedWithItsFramesAndLooks()
    {
        var design = new GaugeDesign { Animations = { Animation(2) } };
        design.Animations[0].Frames[0].OwnLook = true;
        var copy = design.Clone();
        copy.Animations[0].Frames[0].Offset = new Vector2(5, 5);
        copy.Animations[0].Frames[0].Look.Opacity = 0.2f;
        copy.Animations[0].Look.Additive = true;
        copy.Animations[0].Frames.RemoveAt(1);

        var original = design.Animations[0];
        Assert.Equal(Vector2.Zero, original.Frames[0].Offset);
        Assert.Equal(1f, original.Frames[0].Look.Opacity);
        Assert.False(original.Look.Additive);
        Assert.Equal(2, original.Frames.Count);
    }

    [Fact]
    public void AnimationsSurviveCopyAndPaste()
    {
        var design = new GaugeDesign
        {
            Layers = { new DesignLayer { Kind = LayerKind.Animation, Animation = 3, Position = new Vector2(10, 20) } },
            Animations = { Animation(3, 24f) },
        };
        design.Animations[0].Frames[1].OwnLook = true;
        design.Animations[0].Frames[1].Look.Recolor = RecolorMode.Colourise;
        design.Animations[0].Frames[2].Offset = new Vector2(-4, 2);
        design.Sanitize();   // as the designer always has it (layers get their ids)

        var back = GaugeDesign.FromJson(design.ToJson());
        Assert.NotNull(back);
        Assert.Equal(design.ToJson(), back!.ToJson());
        Assert.Same(back.Animations[0], back.AnimationById(back.Layers[0].Animation));
        Assert.Equal(RecolorMode.Colourise, back.Animations[0].Frames[1].Look.Recolor);
        Assert.Equal(24f, back.Animations[0].FrameRate);
    }

    [Fact]
    public void DesignsFromBeforeAnimationsStillLoad()
    {
        var design = GaugeDesign.FromJson("{\"Version\":1,\"Name\":\"Old\",\"Layers\":[{\"Name\":\"Glow\",\"Kind\":\"Part\"}]}");
        Assert.NotNull(design);
        Assert.Empty(design!.Animations);
        Assert.Single(design.Layers);
    }

    [Fact]
    public void EachAnimationGetsItsOwnId()
    {
        var design = new GaugeDesign
        {
            Animations = { new DesignAnimation { Id = 2 }, new DesignAnimation { Id = 2 }, new DesignAnimation { Id = 0 } },
        };
        design.Sanitize();
        Assert.Equal(3, new System.Collections.Generic.HashSet<int>(design.Animations.ConvertAll(a => a.Id)).Count);
        Assert.All(design.Animations, a => Assert.True(a.Id > 0));
        Assert.Equal(2, design.Animations[0].Id);   // the first keeps its id: layers may refer to it
        Assert.Equal(System.Linq.Enumerable.Max(design.Animations, a => a.Id) + 1, design.NextAnimationId());
    }

    [Fact]
    public void PastedAnimationValuesAreClamped()
    {
        var design = GaugeDesign.FromJson(
            "{\"Version\":1,\"Animations\":[{\"Id\":1,\"FrameRate\":500,\"Frames\":[{\"Scale\":0,\"Look\":{\"Opacity\":3}}, null]}]}");
        Assert.NotNull(design);
        var animation = Assert.Single(design!.Animations);
        Assert.Equal(DesignAnimation.MaxFrameRate, animation.FrameRate);
        var frame = Assert.Single(animation.Frames);
        Assert.Equal(DesignLayer.MinScale, frame.Scale);
        Assert.Equal(1f, frame.Look.Opacity);
    }
}

public class PlacementTests
{
    [Fact]
    public void AChildAtTheIdentityIsTheParent()
    {
        var parent = new Placement(new Vector2(5, 6), 2f, 30f, true, false);
        Assert.Equal(parent, parent.Then(Vector2.Zero, 1f, 0f, false, false));
    }

    [Fact]
    public void OffsetsFollowTheParentsScaleAndRotation()
    {
        var parent = new Placement(new Vector2(100, 100), 2f, 90f, false, false);
        var child = parent.Then(new Vector2(10, 0), 1.5f, 15f, false, false);
        Assert.Equal(100f, child.Centre.X, 0.001f);   // turned a quarter clockwise: right becomes down
        Assert.Equal(120f, child.Centre.Y, 0.001f);
        Assert.Equal(3f, child.Scale, 0.001f);
        Assert.Equal(105f, child.Rotation, 0.001f);
    }

    [Fact]
    public void AMirroredParentMirrorsTheChild()
    {
        var parent = new Placement(Vector2.Zero, 1f, 0f, true, false);
        var child = parent.Then(new Vector2(10, 4), 1f, 20f, false, false);
        Assert.Equal(new Vector2(-10, 4), child.Centre);
        Assert.Equal(-20f, child.Rotation);
        Assert.True(child.FlipX);

        // Flipped twice is not flipped.
        Assert.False(parent.Then(Vector2.Zero, 1f, 0f, true, false).FlipX);
    }
}

public class PlacementInverseTests
{
    private static void Same(Placement a, Placement b)
    {
        Assert.Equal(a.Centre.X, b.Centre.X, 0.001f);
        Assert.Equal(a.Centre.Y, b.Centre.Y, 0.001f);
        Assert.Equal(a.Scale, b.Scale, 0.001f);
        Assert.Equal(((a.Rotation % 360f) + 360f) % 360f, ((b.Rotation % 360f) + 360f) % 360f, 0.01f);
        Assert.Equal(a.FlipX, b.FlipX);
        Assert.Equal(a.FlipY, b.FlipY);
    }

    [Theory]
    [InlineData(0f, 0f, 1f, 0f, false, false)]
    [InlineData(40f, -10f, 2f, 30f, false, false)]
    [InlineData(-25f, 60f, 0.5f, -75f, true, false)]
    [InlineData(5f, 5f, 1.5f, 120f, false, true)]
    [InlineData(5f, 5f, 1.5f, 200f, true, true)]
    public void MovingIntoAGroupKeepsALayerWhereItIs(float gx, float gy, float gs, float gr, bool gfx, bool gfy)
    {
        var group = new Placement(new Vector2(gx, gy), gs, gr, gfx, gfy);
        var world = new Placement(new Vector2(130, -45), 1.25f, 15f, true, false);
        Same(world, group.Then(group.Relative(world)));
    }

    [Fact]
    public void PointsGoInAndOut()
    {
        var group = new Placement(new Vector2(10, 20), 2f, 90f, true, false);
        var world = new Vector2(-3, 44);
        var back = group.ToWorld(group.ToLocal(world));
        Assert.Equal(world.X, back.X, 0.001f);
        Assert.Equal(world.Y, back.Y, 0.001f);
        Assert.Equal(Placement.Identity.ToLocal(world), world);
    }
}
