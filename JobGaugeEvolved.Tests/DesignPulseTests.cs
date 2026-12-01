using JobGaugeEvolved.Configuration;
using JobGaugeEvolved.Rendering;
using Xunit;

namespace JobGaugeEvolved.Tests;

public class DesignPulseTests
{
    [Fact]
    public void AnOpacityPulseFadesInFasterThanItFadesOut()
    {
        const float period = 2f;
        Assert.Equal(0f, GlowPulse.Fade(0, period), 0.0001f);
        Assert.Equal(1f, GlowPulse.Fade(period * GlowPulse.FadeRise, period), 0.0001f);   // full at 40% of the pulse
        Assert.Equal(0f, GlowPulse.Fade(period * 0.99999, period), 0.001f);

        // Halfway up comes sooner than halfway down.
        Assert.Equal(0.5f, GlowPulse.Fade(period * GlowPulse.FadeRise / 2, period), 0.0001f);
        Assert.Equal(0.5f, GlowPulse.Fade(period * (GlowPulse.FadeRise + (1 - GlowPulse.FadeRise) / 2), period), 0.0001f);

        // Rises, then falls, then repeats.
        var last = -1f;
        for (var t = 0.0; t <= period * GlowPulse.FadeRise; t += 0.01) {
            var v = GlowPulse.Fade(t, period);
            Assert.True(v >= last - 1e-6f);
            last = v;
        }

        Assert.Equal(GlowPulse.Fade(0.3, period), GlowPulse.Fade(0.3 + 3 * period, period), 0.0001f);
        Assert.Equal(1f, GlowPulse.Fade(1, 0f));   // no period: fully visible
    }

    [Fact]
    public void OnlyExplodingPulsesNeedRoomToGrow()
    {
        Assert.Equal(0f, new DesignLayer { Pulse = PulseSource.None }.PulseReach());
        Assert.Equal(0f, new DesignLayer { Pulse = PulseSource.Always, PulseMode = PulseMode.Opacity }.PulseReach());
        Assert.Equal(25f, new DesignLayer { Pulse = PulseSource.Always, PulseGap = 25f }.PulseReach());
        Assert.Equal(GlowStyle.MaxGap, new DesignLayer { Pulse = PulseSource.BladeGlow }.PulseReach());
    }

    [Fact]
    public void PulseSettingsAreClampedAndSaved()
    {
        var layer = new DesignLayer { Pulse = PulseSource.Always, PulseMode = (PulseMode)9, PulsePeriod = 100f, PulseGap = -5f };
        layer.Sanitize();
        Assert.Equal(PulseMode.Explode, layer.PulseMode);
        Assert.Equal(GlowStyle.MaxPeriod, layer.PulsePeriod);
        Assert.Equal(0f, layer.PulseGap);

        var design = new GaugeDesign { Layers = { new DesignLayer { Pulse = PulseSource.Always, PulseMode = PulseMode.Opacity, PulsePeriod = 1.5f } } };
        var back = GaugeDesign.FromJson(design.ToJson())!;
        Assert.Equal(PulseMode.Opacity, back.Layers[0].PulseMode);
        Assert.Equal(1.5f, back.Layers[0].PulsePeriod);
        Assert.Equal(new PulseSpec(PulseSource.Always, PulseMode.Opacity, 1.5f, 10f), back.Layers[0].PulseSpec());
    }

    [Fact]
    public void ExistingPulseValuesKeepTheirMeaning()
    {
        // Saved settings store the number: the existing values must not move.
        Assert.Equal(0, (int)PulseSource.None);
        Assert.Equal(1, (int)PulseSource.BladeGlow);
        Assert.Equal(2, (int)PulseSource.CentreGlow);
        Assert.Equal(3, (int)PulseSource.Always);
        Assert.Equal(PulseMode.Explode, new DesignLayer().PulseMode);   // as before: grow and fade
    }
}
