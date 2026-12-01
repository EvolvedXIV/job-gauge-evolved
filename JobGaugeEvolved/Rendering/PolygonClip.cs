using System;
using System.Collections.Generic;
using System.Numerics;

namespace JobGaugeEvolved.Rendering;

/// <summary>A corner of something drawn: where it is, where it reads its texture, and its colour (with alpha).</summary>
internal readonly record struct ClipVertex(Vector2 Pos, Vector2 Uv, Vector4 Colour)
{
    public static ClipVertex Lerp(ClipVertex a, ClipVertex b, float t) =>
        new(Vector2.Lerp(a.Pos, b.Pos, t), Vector2.Lerp(a.Uv, b.Uv, t), Vector4.Lerp(a.Colour, b.Colour, t));
}

/// <summary>
/// Cuts convex polygons (with texture coordinates and colours, interpolated along the cut) by a convex mask: keeping
/// what is inside it, or what is outside it. Masks stack: each one cuts the pieces the last left. Only uses the BCL, so
/// it is unit-tested.
/// </summary>
internal static class PolygonClip
{
    /// <summary>The part of a convex polygon inside a convex mask (with a positive signed area), or empty.</summary>
    public static List<ClipVertex> KeepInside(IReadOnlyList<ClipVertex> polygon, IReadOnlyList<Vector2> mask)
    {
        var result = new List<ClipVertex>(polygon);
        for (var i = 0; i < mask.Count && result.Count >= 3; i++) {
            result = HalfPlane(result, mask[i], mask[(i + 1) % mask.Count], keepInside: true);
        }

        return result.Count >= 3 ? result : [];
    }

    /// <summary>
    /// The part of a convex polygon outside a convex mask, as disjoint convex pieces: for each mask edge, what lies
    /// beyond it but inside all the edges before it.
    /// </summary>
    public static List<List<ClipVertex>> KeepOutside(IReadOnlyList<ClipVertex> polygon, IReadOnlyList<Vector2> mask)
    {
        var pieces = new List<List<ClipVertex>>();
        var rest = new List<ClipVertex>(polygon);
        for (var i = 0; i < mask.Count && rest.Count >= 3; i++) {
            var a = mask[i];
            var b = mask[(i + 1) % mask.Count];
            var beyond = HalfPlane(rest, a, b, keepInside: false);
            if (beyond.Count >= 3) {
                pieces.Add(beyond);
            }

            rest = HalfPlane(rest, a, b, keepInside: true);
        }

        return pieces;
    }

    /// <summary>Cuts pieces by one mask; <paramref name="keepInside"/> keeps the inside, otherwise the outside.</summary>
    public static List<List<ClipVertex>> Cut(IEnumerable<IReadOnlyList<ClipVertex>> pieces, IReadOnlyList<Vector2> mask,
        bool keepInside)
    {
        var result = new List<List<ClipVertex>>();
        foreach (var piece in pieces) {
            if (keepInside) {
                var inside = KeepInside(piece, mask);
                if (inside.Count >= 3) {
                    result.Add(inside);
                }
            }
            else {
                result.AddRange(KeepOutside(piece, mask));
            }
        }

        return result;
    }

    /// <summary>The signed area of a polygon, counted as <see cref="Outline.SignedArea"/> counts it.</summary>
    public static float Area(IReadOnlyList<ClipVertex> polygon)
    {
        var sum = 0f;
        for (var i = 0; i < polygon.Count; i++) {
            var p = polygon[i].Pos;
            var q = polygon[(i + 1) % polygon.Count].Pos;
            sum += p.X * q.Y - q.X * p.Y;
        }

        return sum / 2f;
    }

    // Sutherland-Hodgman against the line a->b: for a mask with a positive area, its inside is where the cross product of
    // the edge and the point (from a) is positive.
    private static List<ClipVertex> HalfPlane(List<ClipVertex> polygon, Vector2 a, Vector2 b, bool keepInside)
    {
        var result = new List<ClipVertex>(polygon.Count + 2);
        var edge = b - a;
        float Side(Vector2 p) => (edge.X * (p.Y - a.Y) - edge.Y * (p.X - a.X)) * (keepInside ? 1f : -1f);

        for (var i = 0; i < polygon.Count; i++) {
            var current = polygon[i];
            var next = polygon[(i + 1) % polygon.Count];
            var sc = Side(current.Pos);
            var sn = Side(next.Pos);
            if (sc >= 0f) {
                result.Add(current);
            }

            if ((sc >= 0f) != (sn >= 0f)) {
                var t = sc / (sc - sn);
                result.Add(ClipVertex.Lerp(current, next, Math.Clamp(t, 0f, 1f)));
            }
        }

        return result;
    }
}
