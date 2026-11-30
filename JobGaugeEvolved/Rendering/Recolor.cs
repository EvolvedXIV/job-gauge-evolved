using System;
using System.Numerics;

namespace JobGaugeEvolved.Rendering;

/// <summary>How a game texture's own colours are changed before it is drawn.</summary>
public enum RecolorMode
{
    /// <summary>As it is; the layer's colour multiplies it (only keeps colour the texture already has).</summary>
    None,

    /// <summary>Brightness only (each pixel's strongest channel), then tinted with the layer's colour: any colour works.</summary>
    Colourise,

    /// <summary>The texture's hues turned to the layer colour's hue, keeping its own saturation and brightness.</summary>
    HueShift,
}

/// <summary>A recolouring to apply to a whole texture; quantised so slider drags don't create endless variants.</summary>
internal readonly record struct RecolorSettings(RecolorMode Mode, int TargetHue = 0, int Saturation = 100, int Brightness = 100)
{
    public static RecolorSettings For(RecolorMode mode, Vector4 colour, float saturation, float brightness)
    {
        switch (mode) {
            case RecolorMode.HueShift: {
                // A grey or white target has no hue to turn to: it takes the colour out instead.
                var (hue, targetSaturation, _) = Recolor.ToHsv(colour.X, colour.Y, colour.Z);
                var s = targetSaturation < 0.05f ? 0f : Math.Clamp(saturation, 0f, 2f);
                return new RecolorSettings(mode, (int)MathF.Round(hue) % 360, (int)MathF.Round(s * 100f),
                    (int)MathF.Round(Math.Clamp(brightness, 0f, 2f) * 100f));
            }

            case RecolorMode.Colourise:
                return new RecolorSettings(mode);
            default:
                return new RecolorSettings(RecolorMode.None);
        }
    }
}

/// <summary>
/// Per-pixel recolouring of 32-bit textures (B8G8R8A8 or R8G8B8A8). Only uses the BCL, so it is unit-tested.
/// </summary>
internal static class Recolor
{
    /// <summary>Recolours <paramref name="pixels"/> in place. <paramref name="hueShift"/> is in degrees.</summary>
    public static void Apply(Span<byte> pixels, bool bgra, RecolorMode mode, float hueShift = 0f, float saturation = 1f,
        float brightness = 1f)
    {
        if (mode == RecolorMode.None) {
            return;
        }

        var (ri, bi) = bgra ? (2, 0) : (0, 2);
        for (var i = 0; i + 3 < pixels.Length; i += 4) {
            if (pixels[i + 3] == 0) {
                continue;
            }

            var r = pixels[i + ri] / 255f;
            var g = pixels[i + 1] / 255f;
            var b = pixels[i + bi] / 255f;
            if (mode == RecolorMode.Colourise) {
                var v = MathF.Max(r, MathF.Max(g, b));
                (r, g, b) = (v, v, v);
            }
            else {
                var (h, s, val) = ToHsv(r, g, b);
                (r, g, b) = FromHsv(h + hueShift, Math.Clamp(s * saturation, 0f, 1f), Math.Clamp(val * brightness, 0f, 1f));
            }

            pixels[i + ri] = ToByte(r);
            pixels[i + 1] = ToByte(g);
            pixels[i + bi] = ToByte(b);
        }
    }

    /// <summary>
    /// The hue (degrees) most of the texture has: a circular mean weighted by how visible and how colourful each
    /// pixel is. NaN when the texture has no colour (all grey or transparent).
    /// </summary>
    public static float DominantHue(ReadOnlySpan<byte> pixels, bool bgra)
    {
        var (ri, bi) = bgra ? (2, 0) : (0, 2);
        double x = 0, y = 0;
        for (var i = 0; i + 3 < pixels.Length; i += 4) {
            var a = pixels[i + 3] / 255f;
            if (a <= 0f) {
                continue;
            }

            var (h, s, v) = ToHsv(pixels[i + ri] / 255f, pixels[i + 1] / 255f, pixels[i + bi] / 255f);
            var weight = a * s * v;
            if (weight <= 0f) {
                continue;
            }

            var radians = h * Math.PI / 180.0;
            x += Math.Cos(radians) * weight;
            y += Math.Sin(radians) * weight;
        }

        if (x * x + y * y < 1e-9) {
            return float.NaN;
        }

        var degrees = (float)(Math.Atan2(y, x) * 180.0 / Math.PI);
        return degrees < 0f ? degrees + 360f : degrees;
    }

    /// <summary>The hue of a colour in degrees (0 for greys).</summary>
    public static float HueOf(Vector4 colour) => ToHsv(colour.X, colour.Y, colour.Z).H;

    /// <summary>How far to turn hues so <paramref name="from"/> lands on <paramref name="to"/>, in -180 to 180 degrees.</summary>
    public static float ShiftBetween(float from, float to)
    {
        if (float.IsNaN(from)) {
            return 0f;
        }

        var shift = (to - from) % 360f;
        return shift > 180f ? shift - 360f : shift < -180f ? shift + 360f : shift;
    }

    public static (float H, float S, float V) ToHsv(float r, float g, float b)
    {
        var max = MathF.Max(r, MathF.Max(g, b));
        var min = MathF.Min(r, MathF.Min(g, b));
        var delta = max - min;
        if (delta <= 1e-6f) {
            return (0f, 0f, max);
        }

        float h;
        if (max == r) {
            h = 60f * ((g - b) / delta % 6f);
        }
        else if (max == g) {
            h = 60f * ((b - r) / delta + 2f);
        }
        else {
            h = 60f * ((r - g) / delta + 4f);
        }

        if (h < 0f) {
            h += 360f;
        }

        return (h, max <= 0f ? 0f : delta / max, max);
    }

    public static (float R, float G, float B) FromHsv(float h, float s, float v)
    {
        h %= 360f;
        if (h < 0f) {
            h += 360f;
        }

        var c = v * s;
        var x = c * (1f - MathF.Abs(h / 60f % 2f - 1f));
        var m = v - c;
        var (r, g, b) = h switch
        {
            < 60f => (c, x, 0f),
            < 120f => (x, c, 0f),
            < 180f => (0f, c, x),
            < 240f => (0f, x, c),
            < 300f => (x, 0f, c),
            _ => (c, 0f, x),
        };

        return (r + m, g + m, b + m);
    }

    private static byte ToByte(float value) => (byte)MathF.Round(Math.Clamp(value, 0f, 1f) * 255f);
}
