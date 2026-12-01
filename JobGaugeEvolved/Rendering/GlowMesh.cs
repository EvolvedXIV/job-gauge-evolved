using System;
using System.Collections.Generic;
using System.Numerics;
using JobGaugeEvolved.Configuration;

namespace JobGaugeEvolved.Rendering;

/// <summary>
/// The triangles of a glow along a convex outline: a soft band reaching <c>width</c> outward, inward or both, brightest
/// at <c>peak</c> (a share of the width from the edge: 0 is at the edge, fading away from it). Outward, it rounds the
/// corners, as a glow spreads round them; inward, its edges meet at a mitre. Each vertex's alpha is in its colour's W
/// (the colour itself is set later). Only uses the BCL, so it is unit-tested.
/// </summary>
internal static class GlowMesh
{
    /// <summary>The most an outward glow turns between two of its points going round a corner.</summary>
    private const float CornerStep = MathF.PI / 15f;

    public static List<ClipVertex[]> Build(IReadOnlyList<Vector2> outline, GlowDirection direction, float width, float peak)
    {
        var triangles = new List<ClipVertex[]>();
        if (outline.Count < 3 || width <= 0f) {
            return triangles;
        }

        var points = outline as Vector2[] ?? [.. outline];
        var directions = Rendering.Outline.OffsetDirections(points);
        peak = Math.Clamp(peak, 0f, 1f);

        if (direction is GlowDirection.Outward or GlowDirection.Both) {
            var (round, roundDirections) = RoundCorners(points, directions);
            Band(triangles, round, roundDirections, width, peak);
        }

        if (direction is GlowDirection.Inward or GlowDirection.Both) {
            // Inward, no further than about the middle of the shape, so it doesn't fold over itself.
            var inward = MathF.Min(width, MaxInset(points) * 0.98f);
            if (inward > 0f) {
                Band(triangles, points, directions, -inward, peak);
            }
        }

        return triangles;
    }

    /// <summary>
    /// Half the convex outline's smallest width (across from each edge to the point furthest from it): how far in an
    /// edge can move before it meets the other side. The largest circle inside a rectangle, parallelogram, rhombus,
    /// oval or half oval is about that big.
    /// </summary>
    public static float MaxInset(IReadOnlyList<Vector2> outline)
    {
        var smallest = float.MaxValue;
        for (var i = 0; i < outline.Count; i++) {
            var a = outline[i];
            var edge = outline[(i + 1) % outline.Count] - a;
            var length = edge.Length();
            if (length < 1e-4f) {
                continue;
            }

            var across = 0f;
            foreach (var p in outline) {
                across = MathF.Max(across, MathF.Abs(edge.X * (p.Y - a.Y) - edge.Y * (p.X - a.X)) / length);
            }

            smallest = MathF.Min(smallest, across);
        }

        return smallest == float.MaxValue ? 0f : smallest / 2f;
    }

    /// <summary>
    /// The outline with each corner that turns more than <see cref="CornerStep"/> repeated, its directions fanning from
    /// one edge's normal to the next: offset outward, the corner becomes an arc.
    /// </summary>
    private static (Vector2[] Points, Vector2[] Directions) RoundCorners(Vector2[] points, Vector2[] mitres)
    {
        var n = points.Length;
        var roundPoints = new List<Vector2>(n);
        var roundDirections = new List<Vector2>(n);
        for (var i = 0; i < n; i++) {
            var here = points[i];
            var n1 = Normal(points[(i + n - 1) % n], here);
            var n2 = Normal(here, points[(i + 1) % n]);
            var turn = MathF.Atan2(n1.X * n2.Y - n1.Y * n2.X, Vector2.Dot(n1, n2));
            if (n1 == Vector2.Zero || n2 == Vector2.Zero || MathF.Abs(turn) <= CornerStep) {
                roundPoints.Add(here);
                roundDirections.Add(mitres[i]);
                continue;
            }

            var steps = (int)MathF.Ceiling(MathF.Abs(turn) / CornerStep);
            for (var k = 0; k <= steps; k++) {
                var (sin, cos) = MathF.SinCos(turn * k / steps);
                roundPoints.Add(here);
                roundDirections.Add(new Vector2(n1.X * cos - n1.Y * sin, n1.X * sin + n1.Y * cos));
            }
        }

        return (roundPoints.ToArray(), roundDirections.ToArray());

        // Outward for an outline with a positive area, as Outline.OffsetDirections has it.
        static Vector2 Normal(Vector2 a, Vector2 b)
        {
            var d = b - a;
            var length = d.Length();
            return length < 1e-6f ? Vector2.Zero : new Vector2(d.Y, -d.X) / length;
        }
    }

    /// <summary>How far outside the outline a glow can reach (for bounds).</summary>
    public static float Reach(GlowDirection direction, float width) => direction == GlowDirection.Inward ? 0f : width;

    // A band from the edge to `reach` (negative: inward): 0 -> 1 up to the peak, then 1 -> 0.
    private static void Band(List<ClipVertex[]> triangles, Vector2[] points, Vector2[] directions, float reach, float peak)
    {
        var at = peak * reach;
        if (peak > 0f) {
            Strip(triangles, points, directions, 0f, at, 0f, 1f);
        }

        Strip(triangles, points, directions, at, reach, 1f, 0f);
    }

    private static void Strip(List<ClipVertex[]> triangles, Vector2[] points, Vector2[] directions, float d0, float d1,
        float a0, float a1)
    {
        if (MathF.Abs(d1 - d0) < 1e-4f) {
            return;
        }

        for (var i = 0; i < points.Length; i++) {
            var j = (i + 1) % points.Length;
            var p0 = V(points[i] + directions[i] * d0, a0);
            var p1 = V(points[j] + directions[j] * d0, a0);
            var q0 = V(points[i] + directions[i] * d1, a1);
            var q1 = V(points[j] + directions[j] * d1, a1);
            triangles.Add([p0, p1, q1]);
            triangles.Add([p0, q1, q0]);
        }

        static ClipVertex V(Vector2 pos, float alpha) => new(pos, Vector2.Zero, new Vector4(1f, 1f, 1f, alpha));
    }
}
