using JobGaugeEvolved.Configuration;

namespace JobGaugeEvolved.Rendering;

/// <summary>What a gauge tells a design: which conditions hold, its colours, levels, numbers and glow pulses.</summary>
internal interface IDesignState
{
    /// <summary>Whether a layer's condition holds; <paramref name="index"/> and <paramref name="threshold"/> come from the layer.</summary>
    bool Test(LayerCondition condition, int index, int threshold);

    /// <summary>The colour setting behind a <see cref="ColourSource"/> (never <see cref="ColourSource.Custom"/>).</summary>
    ColorSpec Colour(ColourSource source);

    /// <summary>How full a level is, 0 to 1.</summary>
    float Fill(FillSource fill);

    /// <summary>A number to show, or null to show nothing.</summary>
    string? Text(TextSource text);

    GlowStyle? PulseStyle(PulseSource pulse);
}
