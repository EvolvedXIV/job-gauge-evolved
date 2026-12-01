using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using JobGaugeEvolved.Configuration;

namespace JobGaugeEvolved.Rendering;

/// <summary>A mask on screen: a convex outline with a positive area, and whether its inside or its outside is kept.</summary>
internal readonly record struct ScreenMask(Vector2[] Outline, bool KeepInside);

/// <summary>
/// Draws a <see cref="GaugeDesign"/>: game texture parts, shape glows, animations and numbers, in gauge units. Masks
/// (a layer's own and its groups') cut what is drawn: the polygons are clipped before they are written.
/// </summary>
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
            ignoreConditions, []);

    /// <summary>
    /// Layers placed inside <paramref name="parent"/> (a group's place, or nothing at the top). A group's layers show
    /// only while the group is shown and its condition holds, and each still needs its own condition too.
    /// </summary>
    /// <param name="masks">The masks of the groups around these layers, on screen; each layer adds its own.</param>
    private static void DrawLayers(ImDrawListPtr drawList, GaugeDesign design, List<DesignLayer> layers, Placement parent,
        Vector2 origin, float scale, IDesignState state, GameTextureCache textures, GaugeText? text, double time,
        bool ignoreConditions, ScreenMask[] masks)
    {
        foreach (var layer in layers) {
            if (!layer.Visible || (!ignoreConditions && !state.Test(layer.ShowWhen, layer.Index, layer.Threshold))) {
                continue;
            }

            var at = Place(design, layer, parent, textures, state);
            ScreenMask[] cut = layer.Mask.Active ? [.. masks, ToScreen(layer.Mask, at, origin, scale)] : masks;
            switch (layer.Kind) {
                case LayerKind.Group:
                    DrawLayers(drawList, design, layer.Children, at, origin, scale, state, textures, text, time,
                        ignoreConditions, cut);
                    break;

                case LayerKind.Text:
                    // Text isn't masked: the font draws it.
                    if (text != null && state.Text(layer.Text) is { Length: > 0 } value) {
                        text.Draw(drawList, value, origin + at.Centre * scale, layer.TextSize * layer.Scale * parent.Scale * scale);
                    }

                    break;

                case LayerKind.Animation:
                    if (design.AnimationById(layer.Animation) is { } animation && animation.FrameAt(time) is var index and >= 0) {
                        DrawFrame(drawList, animation, index, at, layer.PulseSpec(), layer.Fill, origin, scale, state,
                            textures, time, 1f, cut);
                    }

                    break;

                case LayerKind.Shape:
                    DrawShape(drawList, layer, at, origin, scale, state, time, cut);
                    break;

                default:
                    DrawPart(drawList, layer.Uld, layer.List, layer.Part, layer.HiRes, at, layer.Look(), layer.PulseSpec(),
                        layer.Fill, origin, scale, state, textures, time, cut);
                    break;
            }
        }
    }

    /// <summary>A mask placed in a layer's frame (<paramref name="at"/>), on screen.</summary>
    public static ScreenMask ToScreen(ShapeMask mask, Placement at, Vector2 origin, float scale)
    {
        var outline = MaskOutline(mask, at);
        for (var i = 0; i < outline.Length; i++) {
            outline[i] = origin + outline[i] * scale;
        }

        // A flip turns the outline the other way round; the clipping wants it one way.
        return new ScreenMask(Outline.EnsurePositive(outline), mask.Mode == MaskMode.KeepInside);
    }

    /// <summary>A mask's outline in gauge units, placed in a layer's frame (<paramref name="at"/>).</summary>
    public static Vector2[] MaskOutline(ShapeMask mask, Placement at) => mask.PlacedOutline(at);

    /// <summary>
    /// Where a layer is, inside <paramref name="parent"/>: its own place, moved onto the fill edge it follows if it does
    /// (its position is then an offset from that point). <paramref name="fill"/> overrides the target's fill level;
    /// without it, the level comes from <paramref name="state"/> (full without a state).
    /// </summary>
    public static Placement Place(GaugeDesign design, DesignLayer layer, Placement parent, GameTextureCache textures,
        IDesignState? state, float? fill = null) => Place(design, layer, parent, textures, state, fill, 0);

    private static Placement Place(GaugeDesign design, DesignLayer layer, Placement parent, GameTextureCache textures,
        IDesignState? state, float? fill, int depth)
    {
        var at = parent.Then(layer.Placement());
        if (layer.Follow != LayerFollow.FillEdge || depth > 4 || FindLayer(design, layer.FollowLayer) is not { } target ||
            ReferenceEquals(target.Layer, layer) ||
            !textures.TryGetPartSize(target.Layer.Uld, target.Layer.List, target.Layer.Part, out var size)) {
            return at;
        }

        // The target may follow something too (a chain, a few deep at most).
        var targetAt = Place(design, target.Layer, target.Parent, textures, state, fill, depth + 1);
        var level = target.Layer.Fill == FillSource.None ? 1f
            : fill ?? (state is null ? 1f : Math.Clamp(state.Fill(target.Layer.Fill), 0f, 1f));
        var edge = LayerGeometry.FillEdge(targetAt, size, level);
        var offset = parent.ToWorld(layer.Position) - parent.ToWorld(Vector2.Zero);
        return at with { Centre = edge + offset };
    }

    /// <summary>A layer by id, with the placement of the groups around it, or null.</summary>
    private static (DesignLayer Layer, Placement Parent)? FindLayer(GaugeDesign design, int id) =>
        id <= 0 ? null : FindLayer(design, design.Layers, Placement.Identity, id);

    private static (DesignLayer Layer, Placement Parent)? FindLayer(GaugeDesign design, List<DesignLayer> layers, Placement parent, int id)
    {
        foreach (var layer in layers) {
            if (layer.Id == id) {
                return (layer, parent);
            }

            if (layer.Kind == LayerKind.Group && FindLayer(design, layer.Children, parent.Then(layer.Placement()), id) is { } found) {
                return found;
            }
        }

        return null;
    }

    /// <summary>One frame of an animation, placed inside <paramref name="at"/> (its layer, or the animation's centre).</summary>
    public static void DrawFrame(ImDrawListPtr drawList, DesignAnimation animation, int index, Placement at,
        PulseSpec pulse, FillSource fill, Vector2 origin, float scale, IDesignState state, GameTextureCache textures,
        double time, float alpha = 1f, ScreenMask[]? masks = null)
    {
        if (index < 0 || index >= animation.Frames.Count) {
            return;
        }

        var frame = animation.Frames[index];
        var look = frame.OwnLook ? frame.Look.Values() : animation.Look.Values();
        DrawPart(drawList, frame.Uld, frame.List, frame.Part, frame.HiRes, FramePlacement(at, frame),
            look with { Opacity = look.Opacity * alpha }, pulse, fill, origin, scale, state, textures, time, masks ?? []);
    }

    public static Placement FramePlacement(Placement at, AnimationFrame frame) =>
        at.Then(frame.Offset, frame.Scale, frame.Rotation, frame.FlipX, frame.FlipY);

    /// <summary>Everything the design can draw, in gauge units, with room for pulses.</summary>
    public static ArtBox Bounds(GaugeDesign design, GameTextureCache textures) =>
        LayersBounds(design, design.Layers, Placement.Identity, textures, pulses: true) ?? EmptyBounds;

    /// <summary>The box around visible layers placed inside <paramref name="parent"/>, or null if none resolves.</summary>
    private static ArtBox? LayersBounds(GaugeDesign design, List<DesignLayer> layers, Placement parent,
        GameTextureCache textures, bool pulses, IDesignState? state = null)
    {
        ArtBox? bounds = null;
        foreach (var layer in layers) {
            if (!layer.Visible) {
                continue;
            }

            var box = LayerQuad(design, layer, parent, textures, state, pulses)?.Bounds;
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
    /// <remarks>
    /// A layer following a fill edge is where the <paramref name="state"/>'s level puts it; without a state, its box
    /// covers its whole travel (empty to full), so the overlay doesn't change size as the level moves.
    /// </remarks>
    public static LayerQuad? LayerQuad(GaugeDesign design, DesignLayer layer, Placement parent, GameTextureCache textures,
        IDesignState? state = null) => LayerQuad(design, layer, parent, textures, state, pulses: false);

    private static LayerQuad? LayerQuad(GaugeDesign design, DesignLayer layer, Placement parent, GameTextureCache textures,
        IDesignState? state, bool pulses)
    {
        if (layer.Follow == LayerFollow.FillEdge && state is null) {
            var empty = PlacedQuad(design, layer, parent, textures, Place(design, layer, parent, textures, null, 0f), null, pulses);
            var full = PlacedQuad(design, layer, parent, textures, Place(design, layer, parent, textures, null, 1f), null, pulses);
            return empty is { } e && full is { } f ? BoxQuad(e.Bounds.Union(f.Bounds)) : empty ?? full;
        }

        return PlacedQuad(design, layer, parent, textures, Place(design, layer, parent, textures, state), state, pulses);
    }

    /// <summary>A layer's outline once its placement (<paramref name="at"/>, followers already moved) is known.</summary>
    private static LayerQuad? PlacedQuad(GaugeDesign design, DesignLayer layer, Placement parent, GameTextureCache textures,
        Placement at, IDesignState? state, bool pulses)
    {
        switch (layer.Kind) {
            case LayerKind.Text: {
                var h = layer.TextSize * layer.Scale * parent.Scale;
                var size = new Vector2(h * TextWidthPerHeight, h);
                return LayerGeometry.Quad(at.Centre, size, 1f, 0f, false, false, Vector2.Zero, Vector2.One);
            }

            case LayerKind.Group:
                // The box around its layers (shown or hidden by their conditions), so it can be picked and dragged.
                return LayersBounds(design, layer.Children, at, textures, pulses, state) is { } b ? BoxQuad(b) : null;

            case LayerKind.Animation:
                return design.AnimationById(layer.Animation) is { } animation &&
                       AnimationBounds(animation, at, textures) is { } box
                    ? BoxQuad(box)
                    : null;

            case LayerKind.Shape: {
                // The shape and the glow outside it.
                var (min, max) = ShapeGeometry.Bounds(layer.ShapeOutline());
                var reach = GlowMesh.Reach(layer.Glow, layer.GlowWidth);
                return LayerGeometry.Quad(at, max - min + new Vector2(2f * reach), Vector2.Zero, Vector2.One);
            }

            default:
                return PartQuad(layer.Uld, layer.List, layer.Part, at, textures);
        }
    }

    /// <summary>
    /// The box around what a layer draws, in its own frame (before its place), or null if nothing resolves: what a mask
    /// fitted to it covers.
    /// </summary>
    public static ArtBox? OwnBounds(GaugeDesign design, DesignLayer layer, GameTextureCache textures)
    {
        switch (layer.Kind) {
            case LayerKind.Group:
                return LayersBounds(design, layer.Children, Placement.Identity, textures, pulses: false);
            case LayerKind.Animation:
                return design.AnimationById(layer.Animation) is { } animation
                    ? AnimationBounds(animation, Placement.Identity, textures)
                    : null;
            case LayerKind.Shape: {
                var (min, max) = ShapeGeometry.Bounds(layer.ShapeOutline());
                var reach = GlowMesh.Reach(layer.Glow, layer.GlowWidth);
                return new ArtBox(min.X - reach, min.Y - reach, max.X - min.X + 2f * reach, max.Y - min.Y + 2f * reach);
            }
            case LayerKind.Part:
                return textures.TryGetPartSize(layer.Uld, layer.List, layer.Part, out var size)
                    ? new ArtBox(-size.X / 2f, -size.Y / 2f, size.X, size.Y)
                    : null;
            default:
                return null;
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
    public static int[]? HitTest(GaugeDesign design, GameTextureCache textures, Vector2 point, IDesignState? state = null) =>
        HitTest(design, design.Layers, Placement.Identity, textures, point, state);

    private static int[]? HitTest(GaugeDesign design, List<DesignLayer> layers, Placement parent, GameTextureCache textures,
        Vector2 point, IDesignState? state)
    {
        for (var i = layers.Count - 1; i >= 0; i--) {
            var layer = layers[i];
            if (!layer.Visible || layer.Locked) {
                continue;
            }

            if (layer.Kind == LayerKind.Group) {
                if (HitTest(design, layer.Children, Place(design, layer, parent, textures, state), textures, point, state) is { } inner) {
                    return [i, .. inner];
                }

                continue;
            }

            if (LayerQuad(design, layer, parent, textures, state) is { } quad && quad.Contains(point)) {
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
        GameTextureCache textures, double time, ScreenMask[] masks)
    {
        var colour = look.Colour == ColourSource.Custom ? new ColorSpec(look.CustomColour) : state.Colour(look.Colour);
        var recolor = RecolorSettings.For(look.Recolor, colour.A, look.Saturation, look.Brightness);
        if (!textures.TryGetPart(uld, list, index, hiRes, recolor, out var part)) {
            return;
        }

        var alpha = look.Opacity;
        var (pulsing, period, maxGap) = PulseTiming(pulse, state);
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

        // Masks cut the quad once; intensity above 1 draws the part again on top of itself.
        var pieces = Cut([
            new ClipVertex(quad.TL, quad.UvTL, corners.Item1), new ClipVertex(quad.TR, quad.UvTR, corners.Item2),
            new ClipVertex(quad.BR, quad.UvBR, corners.Item3), new ClipVertex(quad.BL, quad.UvBL, corners.Item4),
        ], masks);
        drawList.PushTextureID(part.Texture.Handle);
        for (var pass = 0f; pass < look.Intensity; pass += 1f) {
            var passAlpha = alpha * MathF.Min(1f, look.Intensity - pass);
            foreach (var piece in pieces) {
                Polygon(drawList, piece, passAlpha);
            }
        }

        drawList.PopTextureID();
        if (additive) {
            AdditiveBlend.End(drawList);
        }
    }

    /// <summary>Always: the layer's own timing. A glow: its timing from the settings, if its pulse is on there.</summary>
    private static (bool Pulsing, float Period, float MaxGap) PulseTiming(PulseSpec pulse, IDesignState state) => pulse.Source switch
    {
        PulseSource.Always => (true, pulse.Period, pulse.Gap),
        PulseSource.None => (false, 0f, 0f),
        _ => state.PulseStyle(pulse.Source) is { } style ? (style.Pulse, style.Period, style.Gap) : (false, 0f, 0f),
    };

    /// <summary>
    /// A shape layer: a glow along its edge (outward, inward or both), in its colour setting (a gradient runs across the
    /// glow's box). Exploding, the glow drifts outward by the pulse's gap as it fades.
    /// </summary>
    private static void DrawShape(ImDrawListPtr drawList, DesignLayer layer, Placement at, Vector2 origin, float scale,
        IDesignState state, double time, ScreenMask[] masks)
    {
        var colour = layer.Colour == ColourSource.Custom ? new ColorSpec(layer.CustomColour) : state.Colour(layer.Colour);
        var alpha = layer.Opacity;
        var outline = layer.ShapeOutline();
        var (pulsing, period, maxGap) = PulseTiming(layer.PulseSpec(), state);
        if (pulsing && layer.PulseMode == PulseMode.Opacity) {
            alpha *= GlowPulse.Fade(time, period);
        }
        else if (pulsing) {
            var (gap, strength) = GlowPulse.At(time, period, maxGap, true);
            alpha *= strength;
            if (gap > 0f && at.Scale > 0f) {
                outline = Outline.Offset(outline, Outline.OffsetDirections(outline), gap / at.Scale);
            }
        }

        if (alpha <= 0.004f || layer.Intensity <= 0f) {
            return;
        }

        var triangles = GlowMesh.Build(outline, layer.Glow, layer.GlowWidth, layer.GlowPeak);
        if (triangles.Count == 0) {
            return;
        }

        // Colours by where each corner is in the glow's box (in the shape's own frame), then onto the screen.
        var (min, max) = ShapeGeometry.Bounds(outline);
        var reach = GlowMesh.Reach(layer.Glow, layer.GlowWidth);
        min -= new Vector2(reach);
        max += new Vector2(reach);
        var span = Vector2.Max(max - min, Vector2.One);
        var white = ImGui.GetFontTexUvWhitePixel();
        var pieces = new List<List<ClipVertex>>();
        foreach (var triangle in triangles) {
            var placed = new ClipVertex[3];
            for (var i = 0; i < 3; i++) {
                var p = triangle[i].Pos;
                var across = (p.X - min.X) / span.X;
                var down = (p.Y - min.Y) / span.Y;
                var c = colour.AtPosition(across, at.FlipY ? 1f - down : down);
                placed[i] = new ClipVertex(origin + at.ToWorld(p) * scale, white, c with { W = c.W * triangle[i].Colour.W });
            }

            pieces.AddRange(Cut(placed, masks));
        }

        var additive = layer.Additive && AdditiveBlend.Available;
        if (additive) {
            AdditiveBlend.Begin(drawList);
        }

        for (var pass = 0f; pass < layer.Intensity; pass += 1f) {
            var passAlpha = alpha * MathF.Min(1f, layer.Intensity - pass);
            foreach (var piece in pieces) {
                Polygon(drawList, piece, passAlpha);
            }
        }

        if (additive) {
            AdditiveBlend.End(drawList);
        }
    }

    /// <summary>What is left of a convex polygon (on screen) once every mask has cut it.</summary>
    private static List<List<ClipVertex>> Cut(IReadOnlyList<ClipVertex> polygon, ScreenMask[] masks)
    {
        List<List<ClipVertex>> pieces = [[.. polygon]];
        foreach (var mask in masks) {
            pieces = PolygonClip.Cut(pieces, mask.Outline, mask.KeepInside);
            if (pieces.Count == 0) {
                break;
            }
        }

        return pieces;
    }

    /// <summary>A convex polygon as a fan of triangles, in the draw list's current texture.</summary>
    private static void Polygon(ImDrawListPtr drawList, List<ClipVertex> polygon, float alpha)
    {
        var n = polygon.Count;
        if (n < 3) {
            return;
        }

        drawList.PrimReserve(3 * (n - 2), n);
        var first = drawList.VtxCurrentIdx;
        for (var i = 1; i < n - 1; i++) {
            drawList.PrimWriteIdx((ushort)first);
            drawList.PrimWriteIdx((ushort)(first + i));
            drawList.PrimWriteIdx((ushort)(first + i + 1));
        }

        foreach (var v in polygon) {
            drawList.PrimWriteVtx(v.Pos, v.Uv, ColorSpec.Pack(v.Colour, alpha));
        }
    }
}
