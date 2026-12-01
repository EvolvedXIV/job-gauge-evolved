using System.Numerics;
using JobGaugeEvolved.Rendering;
using Xunit;

namespace JobGaugeEvolved.Tests;

public class TurnInPlaceTests
{
    private static void Near(Vector2 expected, Vector2 actual)
    {
        Assert.Equal(expected.X, actual.X, 0.01f);
        Assert.Equal(expected.Y, actual.Y, 0.01f);
    }

    /// <summary>A group's placement after a change, moved by <see cref="LayerGeometry.KeepInPlace"/>.</summary>
    private static Placement Turned(Placement parent, Placement local, Placement changed, Vector2 pivot)
    {
        var before = parent.Then(local);
        var delta = LayerGeometry.KeepInPlace(parent, before, parent.Then(changed), pivot);
        return parent.Then(changed with { Centre = changed.Centre + delta });
    }

    [Fact]
    public void AGroupTurnsAroundTheMiddleOfItsLayers()
    {
        // A new group sits at (0, 0); its layers are up and to the right, around (100, -50).
        var group = Placement.Identity;
        var pivot = new Vector2(100, -50);
        var turned = Turned(Placement.Identity, group, group with { Rotation = 90f }, pivot);

        Near(pivot, turned.ToWorld(pivot));

        // A layer 20 to the right of the middle ends up 20 below it (clockwise).
        Near(new Vector2(100, -30), turned.ToWorld(new Vector2(120, -50)));
    }

    [Fact]
    public void WithoutMovingItWouldSwingAroundTheOrigin()
    {
        var swung = Placement.Identity with { Rotation = 90f };
        Near(new Vector2(50, 100), swung.ToWorld(new Vector2(100, -50)));
    }

    [Fact]
    public void ScalingAndFlippingStayInPlaceToo()
    {
        var pivot = new Vector2(40, 30);
        var group = new Placement(new Vector2(10, 5), 1f, 0f, false, false);
        var world = group.ToWorld(pivot);

        Near(world, Turned(Placement.Identity, group, group with { Scale = 2.5f }, pivot).ToWorld(pivot));
        Near(world, Turned(Placement.Identity, group, group with { FlipX = true }, pivot).ToWorld(pivot));
        Near(world, Turned(Placement.Identity, group, group with { FlipY = true, Rotation = -35f }, pivot).ToWorld(pivot));
    }

    [Fact]
    public void InsideATurnedScaledMirroredGroup()
    {
        var parent = new Placement(new Vector2(-30, 70), 1.5f, 40f, true, false);
        var group = new Placement(new Vector2(12, -8), 0.8f, 15f, false, true);
        var pivot = new Vector2(-25, 60);
        var world = parent.Then(group).ToWorld(pivot);

        var turned = Turned(parent, group, group with { Rotation = 100f, Scale = 1.3f, FlipX = true }, pivot);
        Near(world, turned.ToWorld(pivot));
        Assert.Equal(parent.Then(group with { Rotation = 100f, Scale = 1.3f, FlipX = true }).Rotation, turned.Rotation, 0.001f);
    }

    [Fact]
    public void APartAlreadyTurnsAroundItsCentre()
    {
        var at = new Placement(new Vector2(5, 5), 1f, 0f, false, false);
        Assert.Equal(Vector2.Zero, LayerGeometry.KeepInPlace(Placement.Identity, at, at with { Rotation = 60f }, Vector2.Zero));
    }
}
