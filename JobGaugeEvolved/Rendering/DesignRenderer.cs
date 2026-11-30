using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using JobGaugeEvolved.Configuration;

namespace JobGaugeEvolved.Rendering;

/// <summary>What a gauge tells a design: which conditions hold, its colours, levels, numbers and glow pulses.</summary>
internal interface IDesignState
{
    bool Test(LayerCondition condition, int index);

    /// <summary>The colour setting behind a <see cref="ColourSource"/> (never <see cref="ColourSource.Custom"/>).</summary>
    ColorSpec Colour(ColourSource source);

    /// <summary>How full a level is, 0 to 1.</summary>
    float Fill(FillSource fill);

    /// <summary>A number to show, or null to show nothing.</summary>
    string? Text(TextSource text);

    GlowStyle? PulseStyle(PulseSource pulse);
}

/// <summary>Draws a <see cref="GaugeDesign"/>: game texture parts and numbers, in gauge units.</summary>
internal static class DesignRenderer
{
    private const float TextWidthPerHeight = 2.2f;

    // Shown while a design has nothing that resolves yet, so the overlay and the designer have a size.
    private static readonly ArtBox EmptyBounds = new(-60, -60, 120, 120);

    /// <param name="origin">Where the design's (0, 0) lands on screen.</param>
    /// <param name="scale">Screen pixels per gauge unit.</param>
    /// <param name="ignoreConditions">Draw every visible layer, whatever its condition (the designer's "show all").</param>
    public static void Draw(ImDrawListPtr drawList, GaugeDesign design, Vector2 origin, float scale, IDesignState state,
        GameTextureCache textures, GaugeText? text, double time, bool ignoreConditions = false)
    {
        foreach (var layer in design.Layers) {
            if (!layer.Visible || (!ignoreConditions && !state.Test(layer.ShowWhen, layer.Index))) {
                continue;
            }

            if (layer.Kind == LayerKind.Text) {
                if (text != null && state.Text(layer.Text) is { Length: > 0 } value) {
                    text.Draw(drawList, value, origin + layer.Position * scale, layer.TextSize * layer.Scale * scale);
                }

                continue;
            }

            DrawPart(drawList, layer, origin, scale, state, textures, time);
        }
    }

    /// <summary>Everything the design can draw, in gauge units, with room for pulses.</summary>
    public static ArtBox Bounds(GaugeDesign design, GameTextureCache textures)
    {
        ArtBox? bounds = null;
        foreach (var layer in design.Layers) {
            if (!layer.Visible) {
                continue;
            }

            var box = LayerBounds(layer, textures);
            if (box is { } b) {
                if (layer.Pulse != PulseSource.None) {
                    // A pulse grows the layer by up to the widest gap on each side.
                    const float margin = GlowStyle.MaxGap;
                    b = new ArtBox(b.X - margin, b.Y - margin, b.W + 2 * margin, b.H + 2 * margin);
                }

                bounds = bounds is { } u ? u.Union(b) : b;
            }
        }

        return bounds ?? EmptyBounds;
    }

    /// <summary>A layer's box in gauge units (rotated parts: their bounding box), or null if its part isn't known.</summary>
    public static ArtBox? LayerBounds(DesignLayer layer, GameTextureCache textures) =>
        LayerQuad(layer, textures) is { } quad ? quad.Bounds : null;

    /// <summary>A layer's outline in gauge units, unpulsed and uncropped, or null if its part isn't known.</summary>
    public static LayerQuad? LayerQuad(DesignLayer layer, GameTextureCache textures)
    {
        if (layer.Kind == LayerKind.Text) {
            var h = layer.TextSize * layer.Scale;
            var size = new Vector2(h * TextWidthPerHeight, h);
            return LayerGeometry.Quad(layer.Position, size, 1f, 0f, false, false, Vector2.Zero, Vector2.One);
        }

        if (!textures.TryGetPartSize(layer, out var partSize)) {
            return null;
        }

        return LayerGeometry.Quad(layer.Position, partSize, layer.Scale, layer.Rotation, layer.FlipX, layer.FlipY,
            Vector2.Zero, Vector2.One);
    }

    /// <summary>The front-most visible layer under a point in gauge units, or -1.</summary>
    public static int HitTest(GaugeDesign design, GameTextureCache textures, Vector2 point)
    {
        for (var i = design.Layers.Count - 1; i >= 0; i--) {
            var layer = design.Layers[i];
            if (layer.Visible && LayerQuad(layer, textures) is { } quad && quad.Contains(point)) {
                return i;
            }
        }

        return -1;
    }

    private static void DrawPart(ImDrawListPtr drawList, DesignLayer layer, Vector2 origin, float scale, IDesignState state,
        GameTextureCache textures, double time)
    {
        var colour = layer.Colour == ColourSource.Custom ? new ColorSpec(layer.CustomColour) : state.Colour(layer.Colour);
        var recolor = RecolorSettings.For(layer.Recolor, colour.A, layer.Saturation, layer.Brightness);
        if (!textures.TryGetPart(layer, recolor, out var part)) {
            return;
        }

        var alpha = layer.Opacity;
        var layerScale = layer.Scale;
        if (state.PulseStyle(layer.Pulse) is { } style) {
            var (gap, strength) = GlowPulse.At(time, style.Period, style.Gap, style.Pulse);
            alpha *= strength;
            var radius = MathF.Max(part.Size.X, part.Size.Y) * layer.Scale / 2f;
            if (radius > 0f) {
                layerScale *= 1f + MathF.Max(0f, gap) / radius;
            }
        }

        var crop = layer.Fill == FillSource.None ? 0f : 1f - Math.Clamp(state.Fill(layer.Fill), 0f, 1f);
        if (alpha <= 0.004f || crop >= 1f) {
            return;
        }

        var quad = LayerGeometry.Quad(layer.Position, part.Size, layerScale, layer.Rotation, layer.FlipX, layer.FlipY,
            part.UvMin, part.UvMax, crop).Transform(origin, scale);

        // A hue-shifted texture already has its colour; the others are multiplied by it (a gradient across the layer).
        var corners = layer.Recolor == RecolorMode.HueShift
            ? (Vector4.One, Vector4.One, Vector4.One, Vector4.One)
            : colour.Corners(0f, 1f, crop, 1f, layer.FlipX);

        var additive = layer.Additive && AdditiveBlend.Available;
        if (additive) {
            AdditiveBlend.Begin(drawList);
        }

        // Intensity above 1 draws the layer again on top of itself.
        for (var pass = 0f; pass < layer.Intensity; pass += 1f) {
            var passAlpha = alpha * MathF.Min(1f, layer.Intensity - pass);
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
