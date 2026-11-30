using System;
using System.Numerics;
using JobGaugeEvolved.Rendering;
using Xunit;

namespace JobGaugeEvolved.Tests;

public class RecolorTests
{
    // A teal glow pixel like the Serpent Offerings frame's, fully opaque, as B8G8R8A8 (blue first).
    private static byte[] Teal() => [255, 220, 0, 255];

    [Fact]
    public void HsvRoundTrips()
    {
        foreach (var (r, g, b) in new[] { (1f, 0f, 0f), (0f, 0.86f, 1f), (0.3f, 0.6f, 0.2f), (0.5f, 0.5f, 0.5f) }) {
            var (h, s, v) = Recolor.ToHsv(r, g, b);
            var back = Recolor.FromHsv(h, s, v);
            Assert.Equal(r, back.R, 0.002f);
            Assert.Equal(g, back.G, 0.002f);
            Assert.Equal(b, back.B, 0.002f);
        }

        Assert.Equal(0f, Recolor.HueOf(new Vector4(1, 0, 0, 1)), 0.01f);
        Assert.Equal(120f, Recolor.HueOf(new Vector4(0, 1, 0, 1)), 0.01f);
    }

    [Fact]
    public void ColourisingKeepsTheStrongestChannelSoRedGetsFullIntensity()
    {
        var pixels = Teal();
        Recolor.Apply(pixels, bgra: true, RecolorMode.Colourise);
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, pixels);   // then multiplied by red: full red

        // Why multiplying the original fails: teal has no red to keep.
        Assert.Equal(0, Teal()[2]);
    }

    [Fact]
    public void HueShiftTurnsTealIntoAVividRed()
    {
        var pixels = Teal();
        var teal = Recolor.DominantHue(pixels, bgra: true);
        Assert.InRange(teal, 185f, 195f);

        Recolor.Apply(pixels, bgra: true, RecolorMode.HueShift, Recolor.ShiftBetween(teal, 0f));
        Assert.Equal(255, pixels[2]);     // red at full strength
        Assert.InRange((int)pixels[1], 0, 3);
        Assert.InRange((int)pixels[0], 0, 40);
        Assert.Equal(255, pixels[3]);     // alpha untouched
    }

    [Fact]
    public void SaturationAndBrightnessScale()
    {
        var pixels = Teal();
        Recolor.Apply(pixels, bgra: true, RecolorMode.HueShift, 0f, saturation: 0f, brightness: 0.5f);
        Assert.Equal(new byte[] { 128, 128, 128, 255 }, pixels);
    }

    [Fact]
    public void ChannelOrderIsRespected()
    {
        byte[] rgba = [0, 220, 255, 255];   // the same teal as R8G8B8A8
        Assert.Equal(Recolor.DominantHue(Teal(), true), Recolor.DominantHue(rgba, false), 0.01f);
    }

    [Fact]
    public void TransparentAndGreyPixelsAreLeftAlone()
    {
        byte[] pixels = [10, 200, 30, 0, 90, 90, 90, 255];
        Recolor.Apply(pixels, true, RecolorMode.HueShift, 120f);
        Assert.Equal(new byte[] { 10, 200, 30, 0, 90, 90, 90, 255 }, pixels);
        Assert.True(float.IsNaN(Recolor.DominantHue(new byte[] { 90, 90, 90, 255 }, true)));
    }

    [Fact]
    public void ShiftsTakeTheShortWayRound()
    {
        Assert.Equal(-170f, Recolor.ShiftBetween(190f, 20f), 0.01f);
        Assert.Equal(170f, Recolor.ShiftBetween(20f, 190f), 0.01f);
        Assert.Equal(-20f, Recolor.ShiftBetween(10f, 350f), 0.01f);
        Assert.Equal(0f, Recolor.ShiftBetween(float.NaN, 90f));
    }

    [Fact]
    public void SettingsAreQuantised()
    {
        var a = RecolorSettings.For(RecolorMode.HueShift, new Vector4(1, 0, 0, 1), 1.0001f, 0.9999f);
        var b = RecolorSettings.For(RecolorMode.HueShift, new Vector4(1, 0.001f, 0, 1), 1f, 1f);
        Assert.Equal(a, b);
        Assert.Equal(new RecolorSettings(RecolorMode.Colourise), RecolorSettings.For(RecolorMode.Colourise, Vector4.One, 0.3f, 2f));

        // Turning towards white or grey takes the colour out rather than turning it red (grey's hue reads as 0).
        Assert.Equal(0, RecolorSettings.For(RecolorMode.HueShift, Vector4.One, 1.5f, 1f).Saturation);
        Assert.Equal(150, RecolorSettings.For(RecolorMode.HueShift, new Vector4(1, 0, 0, 1), 1.5f, 1f).Saturation);
    }
}
