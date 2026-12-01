using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using JobGaugeEvolved.Configuration;
using JobGaugeEvolved.Rendering;
using Xunit;

namespace JobGaugeEvolved.Tests;

public class ShapeGeometryTests
{
    public static IEnumerable<object[]> Kinds() => Enum.GetValues<ShapeKind>().Select(k => new object[] { k });

    [Theory]
    [MemberData(nameof(Kinds))]
    public void EveryShapeIsConvexWithAPositiveArea(ShapeKind kind)
    {
        var outline = ShapeGeometry.Outline(kind, new Vector2(80, 40), 25f);
        Assert.True(Outline.SignedArea(outline) > 0f);
        for (var i = 0; i < outline.Length; i++) {
            var a = outline[i];
            var b = outline[(i + 1) % outline.Length];
            var c = outline[(i + 2) % outline.Length];
            var cross = (b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X);
            Assert.True(cross >= -1e-3f, $"{kind} turns the wrong way at point {i + 1}");
        }
    }

    [Theory]
    [InlineData(ShapeKind.Rectangle, 80f, 40f)]
    [InlineData(ShapeKind.Square, 80f, 80f)]   // a square takes the width for both
    [InlineData(ShapeKind.Circle, 80f, 40f)]   // an oval
    [InlineData(ShapeKind.SemiCircle, 80f, 40f)]
    [InlineData(ShapeKind.Rhombus, 80f, 40f)]
    public void ShapesFillTheirBoxAroundTheCentre(ShapeKind kind, float w, float h)
    {
        var (min, max) = ShapeGeometry.Bounds(ShapeGeometry.Outline(kind, new Vector2(80, 40)));
        Assert.Equal(-w / 2f, min.X, 0.01f);
        Assert.Equal(w / 2f, max.X, 0.01f);
        Assert.Equal(-h / 2f, min.Y, 0.01f);
        Assert.Equal(h / 2f, max.Y, 0.01f);
    }

    [Fact]
    public void ASemicircleIsRoundOnTopAndFlatAtTheBottom()
    {
        var outline = ShapeGeometry.Outline(ShapeKind.SemiCircle, new Vector2(80, 40));
        var bottom = outline.Where(p => MathF.Abs(p.Y - 20f) < 0.01f).ToArray();
        Assert.Equal(2, bottom.Length);
        Assert.Contains(outline, p => MathF.Abs(p.X) < 0.01f && MathF.Abs(p.Y + 20f) < 0.01f);
    }

    [Fact]
    public void ARhombusHasItsCornersAtTheMiddleOfEachSide()
    {
        var outline = ShapeGeometry.Outline(ShapeKind.Rhombus, new Vector2(80, 40));
        Assert.Equal(4, outline.Length);
        Assert.Contains(new Vector2(0, -20), outline);
        Assert.Contains(new Vector2(40, 0), outline);
        Assert.Contains(new Vector2(0, 20), outline);
        Assert.Contains(new Vector2(-40, 0), outline);
    }

    [Fact]
    public void AParallelogramLeansBySlant()
    {
        var straight = ShapeGeometry.Outline(ShapeKind.Parallelogram, new Vector2(80, 40), 0f);
        Assert.Equal(ShapeGeometry.Outline(ShapeKind.Rectangle, new Vector2(80, 40)), straight);

        // 45 degrees over a height of 40: the top moves right by 40 against the bottom, 20 each way from the centre.
        var leaning = ShapeGeometry.Outline(ShapeKind.Parallelogram, new Vector2(80, 40), 45f);
        var top = leaning.Where(p => p.Y < 0).OrderBy(p => p.X).ToArray();
        var bottom = leaning.Where(p => p.Y > 0).OrderBy(p => p.X).ToArray();
        Assert.Equal(-20f, top[0].X, 0.01f);
        Assert.Equal(60f, top[1].X, 0.01f);
        Assert.Equal(-60f, bottom[0].X, 0.01f);
        Assert.Equal(20f, bottom[1].X, 0.01f);
    }

    [Fact]
    public void TinyOrBrokenSizesStillGiveAShape()
    {
        var outline = ShapeGeometry.Outline(ShapeKind.Rectangle, new Vector2(-5, 0));
        Assert.True(Outline.SignedArea(outline) > 0f);
    }
}

public class PolygonClipTests
{
    // A 0..10 square whose UVs match its position / 10, red at the left, blue at the right.
    private static List<ClipVertex> Square(float size = 10f) =>
    [
        new(new Vector2(0, 0), new Vector2(0, 0), new Vector4(1, 0, 0, 1)),
        new(new Vector2(size, 0), new Vector2(1, 0), new Vector4(0, 0, 1, 1)),
        new(new Vector2(size, size), new Vector2(1, 1), new Vector4(0, 0, 1, 1)),
        new(new Vector2(0, size), new Vector2(0, 1), new Vector4(1, 0, 0, 1)),
    ];

    private static Vector2[] Box(float x0, float y0, float x1, float y1) =>
        Outline.EnsurePositive([new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1)]);

    private static float Area(IEnumerable<IReadOnlyList<ClipVertex>> pieces) => pieces.Sum(p => MathF.Abs(PolygonClip.Area(p)));

    [Fact]
    public void KeepingTheInsideLeavesTheOverlap()
    {
        var inside = PolygonClip.KeepInside(Square(), Box(2, 2, 8, 8));
        Assert.Equal(36f, MathF.Abs(PolygonClip.Area(inside)), 0.01f);
        Assert.All(inside, v => Assert.True(v.Pos.X is >= 2f - 1e-4f and <= 8f + 1e-4f));
    }

    [Fact]
    public void TextureAndColourFollowTheCut()
    {
        var inside = PolygonClip.KeepInside(Square(), Box(2, -5, 8, 15));
        Assert.All(inside, v => {
            Assert.Equal(v.Pos.X / 10f, v.Uv.X, 0.001f);
            Assert.Equal(v.Pos.Y / 10f, v.Uv.Y, 0.001f);
            Assert.Equal(1f - v.Pos.X / 10f, v.Colour.X, 0.001f);
            Assert.Equal(v.Pos.X / 10f, v.Colour.Z, 0.001f);
        });
    }

    [Fact]
    public void KeepingTheOutsideLeavesTheRest()
    {
        var outside = PolygonClip.KeepOutside(Square(), Box(2, 2, 8, 8));
        Assert.Equal(100f - 36f, Area(outside), 0.01f);

        // The pieces don't overlap: none has a corner strictly inside the mask.
        Assert.All(outside.SelectMany(p => p), v => Assert.False(v.Pos.X is > 2.001f and < 7.999f && v.Pos.Y is > 2.001f and < 7.999f));
    }

    [Theory]
    [InlineData(5f, 5f, 3f)]
    [InlineData(0f, 0f, 6f)]
    [InlineData(10f, 4f, 9f)]
    public void InsideAndOutsideMakeTheWhole(float cx, float cy, float r)
    {
        var circle = ShapeGeometry.Outline(ShapeKind.Circle, new Vector2(2 * r));
        for (var i = 0; i < circle.Length; i++) {
            circle[i] += new Vector2(cx, cy);
        }

        var inside = PolygonClip.KeepInside(Square(), circle);
        var outside = PolygonClip.KeepOutside(Square(), circle);
        Assert.Equal(100f, MathF.Abs(PolygonClip.Area(inside)) + Area(outside), 0.05f);
    }

    [Fact]
    public void AMaskAwayFromThePolygon()
    {
        var far = Box(20, 20, 30, 30);
        Assert.Empty(PolygonClip.KeepInside(Square(), far));
        Assert.Equal(100f, Area(PolygonClip.KeepOutside(Square(), far)), 0.01f);
    }

    [Fact]
    public void AMaskOverThePolygon()
    {
        var over = Box(-5, -5, 15, 15);
        Assert.Equal(100f, MathF.Abs(PolygonClip.Area(PolygonClip.KeepInside(Square(), over))), 0.01f);
        Assert.Empty(PolygonClip.KeepOutside(Square(), over));
    }

    [Fact]
    public void MasksStack()
    {
        List<List<ClipVertex>> pieces = [Square()];
        pieces = PolygonClip.Cut(pieces, Box(0, 0, 6, 10), keepInside: true);  // the left 6
        pieces = PolygonClip.Cut(pieces, Box(4, 0, 10, 10), keepInside: true); // ... and the right 6: 4 to 6
        Assert.Equal(20f, Area(pieces), 0.01f);

        pieces = PolygonClip.Cut(pieces, Box(4, 4, 6, 6), keepInside: false);  // less a 2 x 2 hole
        Assert.Equal(16f, Area(pieces), 0.01f);
    }

    [Fact]
    public void ATriangleCutsToo()
    {
        List<ClipVertex> triangle =
        [
            new(new Vector2(0, 0), Vector2.Zero, Vector4.One),
            new(new Vector2(10, 0), Vector2.Zero, Vector4.One),
            new(new Vector2(0, 10), Vector2.Zero, Vector4.One),
        ];

        // The mask covers x <= 5: what is left of the triangle is a trapezoid of 37.5.
        var inside = PolygonClip.KeepInside(triangle, Box(-1, -1, 5, 11));
        Assert.Equal(37.5f, MathF.Abs(PolygonClip.Area(inside)), 0.01f);
        Assert.Equal(12.5f, Area(PolygonClip.KeepOutside(triangle, Box(-1, -1, 5, 11))), 0.01f);
    }
}

public class GlowMeshTests
{
    private static readonly Vector2[] Square = ShapeGeometry.Outline(ShapeKind.Square, new Vector2(20, 20));

    private static IEnumerable<ClipVertex> Vertices(List<ClipVertex[]> triangles) => triangles.SelectMany(t => t);

    // How far a point is outside the 20 x 20 square (0 inside).
    private static float Outside(Vector2 p) => Vector2.Max(Vector2.Abs(p) - new Vector2(10f), Vector2.Zero).Length();

    [Fact]
    public void AnOutwardGlowStartsAtTheEdgeAndFadesOut()
    {
        var mesh = GlowMesh.Build(Square, GlowDirection.Outward, 5f, 0f);
        Assert.NotEmpty(mesh);
        foreach (var v in Vertices(mesh)) {
            Assert.True(MathF.Max(MathF.Abs(v.Pos.X), MathF.Abs(v.Pos.Y)) >= 10f - 1e-3f, "outward glows stay outside");
            var outside = Outside(v.Pos);
            Assert.Equal(outside < 0.01f ? 1f : 0f, v.Colour.W, 0.001f);

            // Its far side is the same distance from the square all round, corners included (they are rounded).
            Assert.True(outside < 0.01f || MathF.Abs(outside - 5f) < 0.01f, $"{v.Pos} is {outside} out");
        }

        var (min, max) = ShapeGeometry.Bounds(Vertices(mesh).Select(v => v.Pos).ToArray());
        Assert.Equal(-15f, min.X, 0.01f);
        Assert.Equal(15f, max.Y, 0.01f);
    }

    [Fact]
    public void AnInwardGlowStaysInside()
    {
        var mesh = GlowMesh.Build(Square, GlowDirection.Inward, 5f, 0f);
        Assert.NotEmpty(mesh);
        Assert.All(Vertices(mesh), v => Assert.True(MathF.Abs(v.Pos.X) <= 10.001f && MathF.Abs(v.Pos.Y) <= 10.001f));
        Assert.Contains(Vertices(mesh), v => MathF.Abs(v.Pos.X) < 5.01f && MathF.Abs(v.Pos.Y) < 5.01f && v.Colour.W == 0f);
    }

    [Fact]
    public void BothWaysGoesInAndOut()
    {
        var mesh = GlowMesh.Build(Square, GlowDirection.Both, 5f, 0f);
        Assert.Contains(Vertices(mesh), v => MathF.Abs(v.Pos.X) > 14f);
        Assert.Contains(Vertices(mesh), v => MathF.Abs(v.Pos.X) < 6f && MathF.Abs(v.Pos.Y) < 6f);
        Assert.Equal(GlowMesh.Build(Square, GlowDirection.Outward, 5f, 0f).Count + GlowMesh.Build(Square, GlowDirection.Inward, 5f, 0f).Count,
            mesh.Count);
    }

    [Fact]
    public void AnInwardGlowWiderThanTheShapeStopsBeforeTheMiddle()
    {
        var circle = ShapeGeometry.Outline(ShapeKind.Circle, new Vector2(20, 20));
        var mesh = GlowMesh.Build(circle, GlowDirection.Inward, 50f, 0f);
        Assert.All(Vertices(mesh), v => Assert.True(v.Pos.Length() > 0.05f));
    }

    [Theory]
    [InlineData(ShapeKind.Rectangle, 80f, 40f, 20f)]
    [InlineData(ShapeKind.Square, 50f, 50f, 25f)]
    [InlineData(ShapeKind.Circle, 80f, 40f, 20f)]
    [InlineData(ShapeKind.SemiCircle, 80f, 40f, 20f)]
    public void TheInsetIsHalfTheSmallestWidth(ShapeKind kind, float w, float h, float expected)
    {
        Assert.Equal(expected, GlowMesh.MaxInset(ShapeGeometry.Outline(kind, new Vector2(w, h))), 0.05f);
    }

    [Fact]
    public void AnInwardGlowOnAThinSlantedShapeDoesNotFoldOver()
    {
        // Leaning 75 degrees, the long sides are only about 20.7 apart.
        var outline = ShapeGeometry.Outline(ShapeKind.Parallelogram, new Vector2(80, 40), 75f);
        Assert.Equal(10.35f, GlowMesh.MaxInset(outline), 0.1f);

        // The inner edge of the glow (where it has faded out) still goes round the same way, inside the shape.
        var mesh = GlowMesh.Build(outline, GlowDirection.Inward, 50f, 0f);
        var inner = mesh.Where((_, i) => i % 2 == 0).Select(t => t[2].Pos).ToArray();
        Assert.True(Outline.SignedArea(inner) >= 0f);
        Assert.All(inner, p => Assert.True(Inside(outline, p)));
    }

    private static bool Inside(Vector2[] convex, Vector2 p)
    {
        for (var i = 0; i < convex.Length; i++) {
            var a = convex[i];
            var edge = convex[(i + 1) % convex.Length] - a;
            if (edge.X * (p.Y - a.Y) - edge.Y * (p.X - a.X) < -1e-3f) {
                return false;
            }
        }

        return true;
    }

    [Fact]
    public void ThePeakCanSitInsideTheGlow()
    {
        var mesh = GlowMesh.Build(Square, GlowDirection.Outward, 10f, 0.5f);
        foreach (var v in Vertices(mesh)) {
            var outside = Outside(v.Pos);
            var expected = outside < 0.01f ? 0f : MathF.Abs(outside - 5f) < 0.01f ? 1f : 0f;
            Assert.Equal(expected, v.Colour.W, 0.001f);
        }
    }

    [Fact]
    public void NoWidthNoGlow()
    {
        Assert.Empty(GlowMesh.Build(Square, GlowDirection.Both, 0f, 0f));
        Assert.Equal(0f, GlowMesh.Reach(GlowDirection.Inward, 12f));
        Assert.Equal(12f, GlowMesh.Reach(GlowDirection.Both, 12f));
    }
}

public class ShapeLayerModelTests
{
    [Fact]
    public void NewKindsAreAppended()
    {
        Assert.Equal(4, (int)LayerKind.Shape);
        Assert.Equal(0, (int)MaskMode.None);
    }

    [Fact]
    public void OlderDesignsLoadWithoutMasks()
    {
        var design = GaugeDesign.FromJson("""{"Version":1,"Name":"Old","Layers":[{"Name":"Blade","Uld":"ui/uld/x.uld","List":1,"Part":2}]}""");
        Assert.NotNull(design);
        var layer = design!.Layers[0];
        Assert.Equal(LayerKind.Part, layer.Kind);
        Assert.NotNull(layer.Mask);
        Assert.False(layer.Mask.Active);
    }

    [Fact]
    public void ShapesAndMasksRoundTrip()
    {
        var design = new GaugeDesign();
        design.Layers.Add(new DesignLayer
        {
            Name = "Ring", Kind = LayerKind.Shape, Shape = ShapeKind.SemiCircle, ShapeSize = new Vector2(90, 45),
            Glow = GlowDirection.Both, GlowWidth = 20f, GlowPeak = 0.25f,
            Mask = new ShapeMask { Mode = MaskMode.KeepOutside, Shape = ShapeKind.Parallelogram, Size = new Vector2(30, 70), Slant = -15f, Offset = new Vector2(4, -6), Rotation = 30f },
        });

        var copy = GaugeDesign.FromJson(design.ToJson())!;
        var layer = copy.Layers[0];
        Assert.Equal(LayerKind.Shape, layer.Kind);
        Assert.Equal(ShapeKind.SemiCircle, layer.Shape);
        Assert.Equal(new Vector2(90, 45), layer.ShapeSize);
        Assert.Equal(GlowDirection.Both, layer.Glow);
        Assert.Equal(20f, layer.GlowWidth);
        Assert.Equal(0.25f, layer.GlowPeak);
        Assert.Equal(MaskMode.KeepOutside, layer.Mask.Mode);
        Assert.Equal(ShapeKind.Parallelogram, layer.Mask.Shape);
        Assert.Equal(new Vector2(30, 70), layer.Mask.Size);
        Assert.Equal(-15f, layer.Mask.Slant);
        Assert.Equal(new Vector2(4, -6), layer.Mask.Offset);
        Assert.Equal(30f, layer.Mask.Rotation);
    }

    [Fact]
    public void SanitizeKeepsShapesSane()
    {
        var layer = new DesignLayer
        {
            Kind = LayerKind.Shape, Shape = (ShapeKind)99, Glow = (GlowDirection)99, ShapeSize = new Vector2(-4, float.NaN),
            Slant = 300f, GlowWidth = -3f, GlowPeak = 7f, Mask = null!,
        };
        layer.Sanitize();
        Assert.Equal(ShapeKind.Rectangle, layer.Shape);
        Assert.Equal(GlowDirection.Outward, layer.Glow);
        Assert.Equal(new Vector2(80, 40), layer.ShapeSize);
        Assert.Equal(DesignLayer.MaxSlant, layer.Slant);
        Assert.Equal(0f, layer.GlowWidth);
        Assert.Equal(1f, layer.GlowPeak);
        Assert.NotNull(layer.Mask);

        layer.Mask = new ShapeMask { Mode = (MaskMode)9, Size = new Vector2(0, 5000), Offset = new Vector2(float.PositiveInfinity, 1) };
        layer.Sanitize();
        Assert.Equal(MaskMode.None, layer.Mask.Mode);
        Assert.Equal(new Vector2(1, DesignLayer.MaxShapeSize), layer.Mask.Size);
        Assert.Equal(Vector2.Zero, layer.Mask.Offset);
    }

    [Fact]
    public void ClonesHaveTheirOwnMask()
    {
        var layer = new DesignLayer { Mask = new ShapeMask { Mode = MaskMode.KeepInside } };
        var copy = layer.Clone();
        copy.Mask.Mode = MaskMode.KeepOutside;
        Assert.Equal(MaskMode.KeepInside, layer.Mask.Mode);
    }

    [Fact]
    public void AMaskMovesTurnsAndScalesWithItsLayer()
    {
        var mask = new ShapeMask { Shape = ShapeKind.Rectangle, Size = new Vector2(10, 10), Offset = new Vector2(10, 0) };

        // The layer at (100, 50), twice the size, turned 90 degrees clockwise: the mask's centre is 20 below it.
        var outline = mask.PlacedOutline(new Placement(new Vector2(100, 50), 2f, 90f, false, false));
        var centre = outline.Aggregate(Vector2.Zero, (a, p) => a + p) / outline.Length;
        Assert.Equal(100f, centre.X, 0.01f);
        Assert.Equal(70f, centre.Y, 0.01f);
        var (min, max) = ShapeGeometry.Bounds(outline);
        Assert.Equal(20f, max.X - min.X, 0.01f);

        // Mirrored, its offset is mirrored too.
        var mirrored = mask.PlacedOutline(new Placement(Vector2.Zero, 1f, 0f, true, false));
        Assert.Equal(-10f, mirrored.Average(p => p.X), 0.01f);
    }
}
