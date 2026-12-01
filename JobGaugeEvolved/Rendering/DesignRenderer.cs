using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using JobGaugeEvolved.Configuration;

namespace JobGaugeEvolved.Rendering;

/// <summary>Draws a <see cref="GaugeDesign"/>: game texture parts, animations and numbers, in gauge units.</summary>
internal static class DesignRenderer
{
    private const float TextWidthPerHeight = 2.2f;

    // Shown while a design has nothing that resolves yet, so the overlay and the designer have a size.
    private static readonly ArtBox EmptyBounds = new(-60, -60, 120, 120);

    /// <param name="origin">Where the design's (0, 0) lands on screen.</param>
    /// <param name="scale">Screen pixels per gauge unit.</param>
    /// <param name="ignoreConditions">Draw every visible layer, whatever its condition (the designer's "show all").</param>
    public static void Draw(ImDrawListPtr drawList, GaugeDesign design, Vector2 origin, float scale, IDesignState state,
        GameTextureCache textures, GaugeText? text, double time, bool ignoreConditions = false) =>
        DrawLayers(drawList, design, design.Layers, Placement.Identity, origin, scale, state, textures, text, time,
            ignoreConditions);

    /// <summary>
    /// Layers placed inside <paramref name="parent"/> (a group's place, or nothing at the top). A group's layers show
    /// only while the group is shown and its condition holds, and each still needs its own condition too.
    /// </summary>
    private static void DrawLayers(ImDrawListPtr drawList, GaugeDesign design, List<DesignLayer> layers, Placement parent,
        Vector2 origin, float scale, IDesignState state, GameTextureCache textures, GaugeText? text, double time,
        bool ignoreConditions)
    {
        foreach (var layer in layers) {
            if (!layer.Visible || (!ignoreConditions && !state.Test(layer.ShowWhen, layer.Index, layer.Threshold))) {
                continue;
            }

            switch (layer.Kind) {
                case LayerKind.Group:
                    DrawLayers(drawList, design, layer.Children, parent.Then(layer.Placement()), origin, scale, state,
                        textures, text, time, ignoreConditions);
                    break;

                case LayerKind.Text:
                    if (text != null && state.Text(layer.Text) is { Length: > 0 } value) {
                        text.Draw(drawList, value, origin + parent.ToWorld(layer.Position) * scale,
                            layer.TextSize * layer.Scale * parent.Scale * scale);
                    }

                    break;

                case LayerKind.Animation:
                    if (design.AnimationById(layer.Animation) is { } animation && animation.FrameAt(time) is var index and >= 0) {
                        DrawFrame(drawList, animation, index, parent.Then(layer.Placement()), layer.PulseSpec(), layer.Fill,
                            origin, scale, state, textures, time);
                    }

                    break;

                default:
                    DrawPart(drawList, layer.Uld, layer.List, layer.Part, layer.HiRes, parent.Then(layer.Placement()),
                        layer.Look(), layer.PulseSpec(), layer.Fill, origin, scale, state, textures, time);
                    break;
            }
        }
    }

    /// <summary>One frame of an animation, placed inside <paramref name="at"/> (its layer, or the animation's centre).</summary>
    public static void DrawFrame(ImDrawListPtr drawList, DesignAnimation animation, int index, Placement at,
        PulseSpec pulse, FillSource fill, Vector2 origin, float scale, IDesignState state, GameTextureCache textures,
        double time, float alpha = 1f)
    {
        if (index < 0 || index >= animation.Frames.Count) {
            return;
        }

        var frame = animation.Frames[index];
        var look = frame.OwnLook ? frame.Look.Values() : animation.Look.Values();
        DrawPart(drawList, frame.Uld, frame.List, frame.Part, frame.HiRes, FramePlacement(at, frame),
            look with { Opacity = look.Opacity * alpha }, pulse, fill, origin, scale, state, textures, time);
    }

    public static Placement FramePlacement(Placement at, AnimationFrame frame) =>
        at.Then(frame.Offset, frame.Scale, frame.Rotation, frame.FlipX, frame.FlipY);

    /// <summary>Everything the design can draw, in gauge units, with room for pulses.</summary>
    public static ArtBox Bounds(GaugeDesign design, GameTextureCache textures) =>
        LayersBounds(design, design.Layers, Placement.Identity, textures, pulses: true) ?? EmptyBounds;

    /// <summary>The box around visible layers placed inside <paramref name="parent"/>, or null if none resolves.</summary>
    private static ArtBox? LayersBounds(GaugeDesign design, List<DesignLayer> layers, Placement parent,
        GameTextureCache textures, bool pulses)
    {
        ArtBox? bounds = null;
        foreach (var layer in layers) {
            if (!layer.Visible) {
                continue;
            }

            var box = layer.Kind == LayerKind.Group
                ? LayersBounds(design, layer.Children, parent.Then(layer.Placement()), textures, pulses)
                : LayerQuad(design, layer, parent, textures)?.Bounds;
            if (box is { } b) {
                // An exploding pulse grows the layer by up to its gap on each side.
                var margin = pulses ? layer.PulseReach() * parent.Scale : 0f;
                if (margin > 0f) {
                    b = new ArtBox(b.X - margin, b.Y - margin, b.W + 2 * margin, b.H + 2 * margin);
                }

                bounds = bounds is { } u ? u.Union(b) : b;
            }
        }

        return bounds;
    }

    /// <summary>
    /// A layer's outline in gauge units, unpulsed and uncropped, or null if its part isn't known. An animation's is the
    /// box around all its frames, so it doesn't change size as it plays.
    /// </summary>
    public static LayerQuad? LayerQuad(GaugeDesign design, DesignLayer layer, Placement parent, GameTextureCache textures)
    {
        switch (layer.Kind) {
            case LayerKind.Text: {
                var h = layer.TextSize * layer.Scale * parent.Scale;
                var size = new Vector2(h * TextWidthPerHeight, h);
                return LayerGeometry.Quad(parent.ToWorld(layer.Position), size, 1f, 0f, false, false, Vector2.Zero, Vector2.One);
            }

            case LayerKind.Group:
                // The box around its layers (shown or hidden by their conditions), so it can be picked and dragged.
                return LayersBounds(design, layer.Children, parent.Then(layer.Placement()), textures, pulses: false) is { } b
                    ? BoxQuad(b)
                    : null;

            case LayerKind.Animation:
                return design.AnimationById(layer.Animation) is { } animation &&
                       AnimationBounds(animation, parent.Then(layer.Placement()), textures) is { } box
                    ? BoxQuad(box)
                    : null;

            default:
                return PartQuad(layer.Uld, layer.List, layer.Part, parent.Then(layer.Placement()), textures);
        }
    }

    /// <summary>The box around all of an animation's frames placed at <paramref name="at"/>, or null if none resolves.</summary>
    public static ArtBox? AnimationBounds(DesignAnimation animation, Placement at, GameTextureCache textures)
    {
        ArtBox? bounds = null;
        foreach (var frame in animation.Frames) {
            if (FrameQuad(frame, at, textures) is { } quad) {
                bounds = bounds is { } u ? u.Union(quad.Bounds) : quad.Bounds;
            }
        }

        return bounds;
    }

    /// <summary>A frame's outline at its place inside <paramref name="at"/>, or null if its part isn't known.</summary>
    public static LayerQuad? FrameQuad(AnimationFrame frame, Placement at, GameTextureCache textures) =>
        PartQuad(frame.Uld, frame.List, frame.Part, FramePlacement(at, frame), textures);

    /// <summary>
    /// The front-most visible, unlocked layer under a point in gauge units, as its path (indices from the top list
    /// into groups), or null. Inside a group it is the layer under the point, not the group; a hidden or locked group
    /// hides or locks its layers too.
    /// </summary>
    public static int[]? HitTest(GaugeDesign design, GameTextureCache textures, Vector2 point) =>
        HitTest(design, design.Layers, Placement.Identity, textures, point);

    private static int[]? HitTest(GaugeDesign design, List<DesignLayer> layers, Placement parent, GameTextureCache textures,
        Vector2 point)
    {
        for (var i = layers.Count - 1; i >= 0; i--) {
            var layer = layers[i];
            if (!layer.Visible || layer.Locked) {
                continue;
            }

            if (layer.Kind == LayerKind.Group) {
                if (HitTest(design, layer.Children, parent.Then(layer.Placement()), textures, point) is { } inner) {
                    return [i, .. inner];
                }

                continue;
            }

            if (LayerQuad(design, layer, parent, textures) is { } quad && quad.Contains(point)) {
                return [i];
            }
        }

        return null;
    }

    private static LayerQuad? PartQuad(string uld, uint list, int part, Placement at, GameTextureCache textures) =>
        textures.TryGetPartSize(uld, list, part, out var size)
            ? LayerGeometry.Quad(at, size, Vector2.Zero, Vector2.One)
            : null;

    private static LayerQuad BoxQuad(ArtBox b) => new(
        new Vector2(b.X, b.Y), new Vector2(b.Right, b.Y), new Vector2(b.Right, b.Bottom), new Vector2(b.X, b.Bottom),
        Vector2.Zero, Vector2.UnitX, Vector2.One, Vector2.UnitY);

    private static void DrawPart(ImDrawListPtr drawList, string uld, uint list, int index, bool hiRes, Placement at,
        LookValues look, PulseSpec pulse, FillSource fill, Vector2 origin, float scale, IDesignState state,
        GameTextureCache textures, double time)
    {
        var colour = look.Colour == ColourSource.Custom ? new ColorSpec(look.CustomColour) : state.Colour(look.Colour);
        var recolor = RecolorSettings.For(look.Recolor, colour.A, look.Saturation, look.Brightness);
        if (!textures.TryGetPart(uld, list, index, hiRes, recolor, out var part)) {
            return;
        }

        var alpha = look.Opacity;

        // Always: the layer's own timing. A glow: its timing from the settings, if its pulse is on there.
        var (pulsing, period, maxGap) = pulse.Source switch
        {
            PulseSource.Always => (true, pulse.Period, pulse.Gap),
            PulseSource.None => (false, 0f, 0f),
            _ => state.PulseStyle(pulse.Source) is { } style ? (style.Pulse, style.Period, style.Gap) : (false, 0f, 0f),
        };

        if (pulsing && pulse.Mode == PulseMode.Opacity) {
            alpha *= GlowPulse.Fade(time, period);
        }
        else if (pulsing) {
            var (gap, strength) = GlowPulse.At(time, period, maxGap, true);
            alpha *= strength;
            var radius = MathF.Max(part.Size.X, part.Size.Y) * at.Scale / 2f;
            if (radius > 0f) {
                at = at with { Scale = at.Scale * (1f + MathF.Max(0f, gap) / radius) };
            }
        }

        var crop = fill == FillSource.None ? 0f : 1f - Math.Clamp(state.Fill(fill), 0f, 1f);
        if (alpha <= 0.004f || crop >= 1f) {
            return;
        }

        var quad = LayerGeometry.Quad(at, part.Size, part.UvMin, part.UvMax, crop).Transform(origin, scale);

        // A hue-shifted texture already has its colour; the others are multiplied by it (a gradient across the part).
        var corners = look.Recolor == RecolorMode.HueShift
            ? (Vector4.One, Vector4.One, Vector4.One, Vector4.One)
            : colour.Corners(0f, 1f, crop, 1f, at.FlipX);

        var additive = look.Additive && AdditiveBlend.Available;
        if (additive) {
            AdditiveBlend.Begin(drawList);
        }

        // Intensity above 1 draws the part again on top of itself.
        for (var pass = 0f; pass < look.Intensity; pass += 1f) {
            var passAlpha = alpha * MathF.Min(1f, look.Intensity - pass);
            Quad(drawList, part.Texture.Handle, quad, corners, passAlpha);
        }

        if (additive) {
            AdditiveBlend.End(drawList);
        }
    }

    private static void Quad(ImDrawListPtr drawList, ImTextureID texture, LayerQuad q,
        (Vector4 TL, Vector4 TR, Vector4 BR, Vector4 BL) colours, float alpha)
    {
        drawList.PushTextureID(texture);
        drawList.PrimReserve(6, 4);
        var index = drawList.VtxCurrentIdx;
        drawList.PrimWriteIdx((ushort)index);
        drawList.PrimWriteIdx((ushort)(index + 1));
        drawList.PrimWriteIdx((ushort)(index + 2));
        drawList.PrimWriteIdx((ushort)index);
        drawList.PrimWriteIdx((ushort)(index + 2));
        drawList.PrimWriteIdx((ushort)(index + 3));
        drawList.PrimWriteVtx(q.TL, q.UvTL, ColorSpec.Pack(colours.TL, alpha));
        drawList.PrimWriteVtx(q.TR, q.UvTR, ColorSpec.Pack(colours.TR, alpha));
        drawList.PrimWriteVtx(q.BR, q.UvBR, ColorSpec.Pack(colours.BR, alpha));
        drawList.PrimWriteVtx(q.BL, q.UvBL, ColorSpec.Pack(colours.BL, alpha));
        drawList.PopTextureID();
    }
}
