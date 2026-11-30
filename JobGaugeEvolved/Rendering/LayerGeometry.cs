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

/// <summary>Where a design layer lands. Only uses the BCL, so it is unit-tested.</summary>
internal static class LayerGeometry
{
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
