using System;
using System.Numerics;

namespace JobGaugeEvolved.Rendering;

/// <summary>A layer's quad: its corners (top left, top right, bottom right, bottom left before rotation) and UVs.</summary>
internal readonly record struct LayerQuad(Vector2 TL, Vector2 TR, Vector2 BR, Vector2 BL, Vector2 UvTL, Vector2 UvTR, Vector2 UvBR, Vector2 UvBL)
{
    public ArtBox Bounds
    {
        get
        {
            var min = Vector2.Min(Vector2.Min(TL, TR), Vector2.Min(BR, BL));
            var max = Vector2.Max(Vector2.Max(TL, TR), Vector2.Max(BR, BL));
            return new ArtBox(min.X, min.Y, max.X - min.X, max.Y - min.Y);
        }
    }

    /// <summary>Whether a point is inside the (possibly rotated) quad.</summary>
    public bool Contains(Vector2 p)
    {
        var a = Cross(TR - TL, p - TL);
        var b = Cross(BR - TR, p - TR);
        var c = Cross(BL - BR, p - BR);
        var d = Cross(TL - BL, p - BL);
        return (a >= 0 && b >= 0 && c >= 0 && d >= 0) || (a <= 0 && b <= 0 && c <= 0 && d <= 0);

        static float Cross(Vector2 u, Vector2 v) => u.X * v.Y - u.Y * v.X;
    }

    public LayerQuad Transform(Vector2 origin, float scale) => this with
    {
        TL = origin + TL * scale, TR = origin + TR * scale, BR = origin + BR * scale, BL = origin + BL * scale,
    };
}

/// <summary>Where something is placed: its centre, scale, clockwise rotation in degrees and flips.</summary>
public readonly record struct Placement(Vector2 Centre, float Scale, float Rotation, bool FlipX, bool FlipY)
{
    /// <summary>
    /// A child placed inside this one: <paramref name="offset"/> is in this placement's own (scaled, rotated, flipped)
    /// frame, so an animation frame follows its layer. A mirrored parent mirrors the child's offset and rotation.
    /// </summary>
    public Placement Then(Vector2 offset, float scale, float rotation, bool flipX, bool flipY)
    {
        var local = new Vector2(FlipX ? -offset.X : offset.X, FlipY ? -offset.Y : offset.Y) * Scale;
        var (sin, cos) = MathF.SinCos(Rotation * MathF.PI / 180f);
        var centre = Centre + new Vector2(local.X * cos - local.Y * sin, local.X * sin + local.Y * cos);
        var mirrored = FlipX ^ FlipY;
        return new Placement(centre, Scale * scale, Rotation + (mirrored ? -rotation : rotation), FlipX ^ flipX, FlipY ^ flipY);
    }

    public Placement Then(Placement local) => Then(local.Centre, local.Scale, local.Rotation, local.FlipX, local.FlipY);

    /// <summary>A point given in this placement's own frame, on the outside (the inverse of <see cref="ToLocal"/>).</summary>
    public Vector2 ToWorld(Vector2 local) => Then(local, 1f, 0f, false, false).Centre;

    /// <summary>A point from outside, in this placement's own (scaled, rotated, flipped) frame.</summary>
    public Vector2 ToLocal(Vector2 world)
    {
        var (sin, cos) = MathF.SinCos(-Rotation * MathF.PI / 180f);
        var d = world - Centre;
        var unrotated = new Vector2(d.X * cos - d.Y * sin, d.X * sin + d.Y * cos) / (Scale == 0f ? 1f : Scale);
        return new Vector2(FlipX ? -unrotated.X : unrotated.X, FlipY ? -unrotated.Y : unrotated.Y);
    }

    /// <summary>
    /// The placement inside this one that lands on <paramref name="world"/>: <c>Then(Relative(world)) == world</c>.
    /// Moving a layer into a group with it keeps it where it is.
    /// </summary>
    public Placement Relative(Placement world)
    {
        var mirrored = FlipX ^ FlipY;
        var rotation = world.Rotation - Rotation;
        return new Placement(ToLocal(world.Centre), world.Scale / (Scale == 0f ? 1f : Scale),
            mirrored ? -rotation : rotation, world.FlipX ^ FlipX, world.FlipY ^ FlipY);
    }

    public static readonly Placement Identity = new(Vector2.Zero, 1f, 0f, false, false);
}

/// <summary>Where a design layer lands. Only uses the BCL, so it is unit-tested.</summary>
internal static class LayerGeometry
{
    /// <summary>
    /// How far to move a layer, in its parent's frame, once its scale, rotation or flips have changed from
    /// <paramref name="before"/> to <paramref name="after"/>, so that <paramref name="pivot"/> (a point in its own frame,
    /// such as the middle of a group's layers) stays where it was: it turns, scales and flips in place around it.
    /// </summary>
    public static Vector2 KeepInPlace(Placement parent, Placement before, Placement after, Vector2 pivot) =>
        parent.ToLocal(before.ToWorld(pivot)) - parent.ToLocal(after.ToWorld(pivot));

    /// <summary>
    /// The middle of a part's fill line: the top edge of what is left when <paramref name="fill"/> (0 to 1) of it shows,
    /// filling from the bottom, as the crop in <see cref="Quad(Placement, Vector2, Vector2, Vector2, float)"/> leaves it.
    /// Flips don't move it: they only mirror the texture inside the same quad.
    /// </summary>
    public static Vector2 FillEdge(Placement at, Vector2 size, float fill) =>
        (at with { FlipX = false, FlipY = false })
            .ToWorld(new Vector2(0f, -size.Y / 2f + size.Y * (1f - Math.Clamp(fill, 0f, 1f))));

    /// <summary>A part of <paramref name="size"/> at a <see cref="Placement"/>.</summary>
    public static LayerQuad Quad(Placement at, Vector2 size, Vector2 uvMin, Vector2 uvMax, float cropTop = 0f) =>
        Quad(at.Centre, size, at.Scale, at.Rotation, at.FlipX, at.FlipY, uvMin, uvMax, cropTop);

    /// <param name="centre">The layer's centre in gauge units.</param>
    /// <param name="size">Its unscaled size in gauge units (the part's W and H).</param>
    /// <param name="uvMin">The part's top-left UV in its texture.</param>
    /// <param name="uvMax">The part's bottom-right UV.</param>
    /// <param name="rotation">Clockwise degrees around the centre.</param>
    /// <param name="cropTop">Fraction left out at the top, before rotation (a level filling from the bottom).</param>
    public static LayerQuad Quad(Vector2 centre, Vector2 size, float scale, float rotation, bool flipX, bool flipY,
        Vector2 uvMin, Vector2 uvMax, float cropTop = 0f)
    {
        cropTop = Math.Clamp(cropTop, 0f, 1f);
        var half = size * scale / 2f;
        var top = -half.Y + 2f * half.Y * cropTop;

        // Flipping swaps which side of the texture each corner reads; a crop always keeps the bottom of the layer.
        var (u0, u1) = flipX ? (uvMax.X, uvMin.X) : (uvMin.X, uvMax.X);
        var (vTop, vBottom) = flipY ? (uvMax.Y, uvMin.Y) : (uvMin.Y, uvMax.Y);
        var v0 = vTop + (vBottom - vTop) * cropTop;

        var radians = rotation * MathF.PI / 180f;
        var (sin, cos) = MathF.SinCos(radians);
        Vector2 Place(float x, float y) => centre + new Vector2(x * cos - y * sin, x * sin + y * cos);

        return new LayerQuad(
            Place(-half.X, top), Place(half.X, top), Place(half.X, half.Y), Place(-half.X, half.Y),
            new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, vBottom), new Vector2(u0, vBottom));
    }
}
