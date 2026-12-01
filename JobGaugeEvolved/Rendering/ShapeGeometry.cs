using System;
using System.Collections.Generic;
using System.Numerics;
using JobGaugeEvolved.Configuration;

namespace JobGaugeEvolved.Rendering;

/// <summary>
/// Outlines of the designer's geometric shapes, centred on (0, 0), always convex and with a positive signed area (as
/// <see cref="Outline.SignedArea"/> counts it). Only uses the BCL, so it is unit-tested.
/// </summary>
internal static class ShapeGeometry
{
    /// <summary>Points around a full circle; a semicircle uses half as many on its arc.</summary>
    public const int CircleSegments = 64;

    /// <param name="size">Width and height (a square uses the width for both).</param>
    /// <param name="slant">For a parallelogram: how far the sides lean, in degrees (positive leans right at the top).</param>
    public static Vector2[] Outline(ShapeKind kind, Vector2 size, float slant = 0f)
    {
        var w = MathF.Max(1f, size.X);
        var h = MathF.Max(1f, kind == ShapeKind.Square ? size.X : size.Y);
        var hw = w / 2f;
        var hh = h / 2f;
        Vector2[] points = kind switch
        {
            ShapeKind.Square or ShapeKind.Rectangle => [new(-hw, -hh), new(hw, -hh), new(hw, hh), new(-hw, hh)],
            ShapeKind.Parallelogram => Parallelogram(hw, hh, slant),
            ShapeKind.Rhombus => [new(0, -hh), new(hw, 0), new(0, hh), new(-hw, 0)],
            ShapeKind.Circle => Arc(hw, hh, 0f, MathF.Tau, CircleSegments, closed: true),
            ShapeKind.SemiCircle => SemiCircle(hw, hh),
            _ => [new(-hw, -hh), new(hw, -hh), new(hw, hh), new(-hw, hh)],
        };

        return Rendering.Outline.EnsurePositive(points);
    }

    private static Vector2[] Parallelogram(float hw, float hh, float slant)
    {
        // The top edge moves right and the bottom edge left by half the total lean each, keeping it centred.
        var lean = MathF.Tan(Math.Clamp(slant, -75f, 75f) * MathF.PI / 180f) * hh;
        return [new(-hw + lean, -hh), new(hw + lean, -hh), new(hw - lean, hh), new(-hw - lean, hh)];
    }

    /// <summary>A half disc: the round side up, the flat side down, filling the width and height.</summary>
    private static Vector2[] SemiCircle(float hw, float hh)
    {
        // The arc spans the full height (radius h) above a flat base, centred in its box.
        var arc = Arc(hw, 2f * hh, MathF.PI, MathF.Tau, CircleSegments / 2, closed: false);
        for (var i = 0; i < arc.Length; i++) {
            arc[i] += new Vector2(0, hh);
        }

        return arc;
    }

    private static Vector2[] Arc(float rx, float ry, float from, float to, int segments, bool closed)
    {
        var count = closed ? segments : segments + 1;
        var points = new Vector2[count];
        for (var i = 0; i < count; i++) {
            var angle = from + (to - from) * i / segments;
            points[i] = new Vector2(MathF.Cos(angle) * rx, MathF.Sin(angle) * ry);
        }

        return points;
    }

    /// <summary>The box around an outline.</summary>
    public static (Vector2 Min, Vector2 Max) Bounds(IReadOnlyList<Vector2> points)
    {
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        foreach (var p in points) {
            min = Vector2.Min(min, p);
            max = Vector2.Max(max, p);
        }

        return (min, max);
    }
}
