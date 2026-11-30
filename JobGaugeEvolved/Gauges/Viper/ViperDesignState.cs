using System;
using JobGaugeEvolved.Configuration;
using JobGaugeEvolved.Rendering;

namespace JobGaugeEvolved.Gauges.Viper;

/// <summary>The Viper gauge's state as a design sees it: lit blades and centre, tributes, coils, the liquid level.</summary>
internal sealed class ViperDesignState(ViperSnapshot snapshot, ViperHighlights highlights, ViperConfig config) : IDesignState
{
    public bool Test(LayerCondition condition, int index, int threshold) => condition switch
    {
        LayerCondition.Always => true,
        LayerCondition.LeftLit => highlights.Left != BladeGlow.None,
        LayerCondition.RightLit => highlights.Right != BladeGlow.None,
        LayerCondition.CentreLit => highlights.Center,
        LayerCondition.AnyLit => highlights.Left != BladeGlow.None || highlights.Right != BladeGlow.None || highlights.Center,
        LayerCondition.LeftNotLit => highlights.Left == BladeGlow.None,
        LayerCondition.RightNotLit => highlights.Right == BladeGlow.None,
        LayerCondition.CentreNotLit => !highlights.Center,
        LayerCondition.Reawakened => snapshot.Reawakened,
        LayerCondition.NotReawakened => !snapshot.Reawakened,
        LayerCondition.TributeSlot => index <= ViperLogic.TributeMax(snapshot.Level),
        LayerCondition.TributeLit => snapshot.Reawakened && index <= Math.Min(snapshot.AnguineTribute, ViperLogic.TributeMax(snapshot.Level)),
        LayerCondition.CoilSlot => index <= ViperLogic.CoilMax(snapshot.Level),
        LayerCondition.CoilLit => index <= Math.Min(snapshot.RattlingCoils, ViperLogic.CoilMax(snapshot.Level)),
        LayerCondition.LeftRecommended => highlights.Left == BladeGlow.Recommended,
        LayerCondition.LeftFlank => highlights.Left == BladeGlow.Flank,
        LayerCondition.LeftRear => highlights.Left == BladeGlow.Rear,
        LayerCondition.RightRecommended => highlights.Right == BladeGlow.Recommended,
        LayerCondition.RightFlank => highlights.Right == BladeGlow.Flank,
        LayerCondition.RightRear => highlights.Right == BladeGlow.Rear,
        LayerCondition.CentreFlank => highlights.Center && highlights.Step == ViperStep.FlankFinisher,
        LayerCondition.CentreRear => highlights.Center && highlights.Step == ViperStep.RearFinisher,
        LayerCondition.OfferingBelow => snapshot.SerpentOffering < threshold,
        LayerCondition.OfferingAtLeast => snapshot.SerpentOffering >= threshold,
        _ => false,
    };

    public ColorSpec Colour(ColourSource source) => source switch
    {
        ColourSource.LeftBlade => Blade(highlights.Left),
        ColourSource.RightBlade => Blade(highlights.Right),
        ColourSource.Centre => highlights.Step == ViperStep.FlankFinisher ? config.FlankCenterColor : config.RearCenterColor,
        ColourSource.Liquid => config.LiquidColor,
        ColourSource.Tributes => config.TributeColor,
        ColourSource.Coils => config.CoilColor,
        ColourSource.FlankBlade => config.FlankColor,
        ColourSource.FlankCentre => config.FlankCenterColor,
        ColourSource.RearBlade => config.RearColor,
        ColourSource.RearCentre => config.RearCenterColor,
        _ => config.RecommendColor,
    };

    public float Fill(FillSource fill) => fill switch
    {
        FillSource.SerpentOffering => snapshot.SerpentOffering / (float)ViperIds.SerpentOfferingMax,
        _ => 1f,
    };

    public string? Text(TextSource text) => text switch
    {
        TextSource.SerpentOffering when ViperLogic.HasSerpentOfferings(snapshot.Level) => snapshot.SerpentOffering.ToString(),
        TextSource.ReawakenTimer when snapshot.Reawakened => MathF.Ceiling(snapshot.ReawakenedTime).ToString("0"),
        _ => null,
    };

    public GlowStyle? PulseStyle(PulseSource pulse) => pulse switch
    {
        PulseSource.BladeGlow => config.Glow,
        PulseSource.CentreGlow => config.CenterGlow,
        _ => null,
    };

    // An unlit blade still has a colour, so a layer can show it dimmed or in the designer.
    private ColorSpec Blade(BladeGlow glow) => glow switch
    {
        BladeGlow.Flank => config.FlankColor,
        BladeGlow.Rear => config.RearColor,
        _ => config.RecommendColor,
    };
}
