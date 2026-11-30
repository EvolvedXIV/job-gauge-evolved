using JobGaugeEvolved.Configuration;
using JobGaugeEvolved.Gauges.Viper;
using Xunit;

namespace JobGaugeEvolved.Tests;

public class ViperDesignStateTests
{
    private static readonly ViperConfig Config = new();

    private static ViperDesignState State(uint combo = 0, ViperVenom venom = ViperVenom.None, bool steel = false,
        int offering = 0, float reawakened = 0f, int tributes = 0, int coils = 0, int level = 100)
    {
        var snapshot = new ViperSnapshot(level, combo, combo == 0 ? 0f : 20f, steel, false, venom, reawakened, offering, tributes, coils);
        return new ViperDesignState(snapshot, ViperLogic.Evaluate(snapshot), Config);
    }

    private static bool Holds(ViperDesignState state, LayerCondition condition, int index = 1, int threshold = 50) =>
        state.Test(condition, index, threshold);

    [Fact]
    public void EachBladeColourStateHasItsOwnCondition()
    {
        var recommended = State(steel: true);   // step 1, Honed Steel: left blade, recommended
        Assert.True(Holds(recommended, LayerCondition.LeftRecommended));
        Assert.False(Holds(recommended, LayerCondition.LeftFlank));
        Assert.True(Holds(recommended, LayerCondition.RightNotLit));

        var flank = State(ViperIds.HuntersSting, ViperVenom.Flanksbane);   // flank finisher: centre + right blade
        Assert.True(Holds(flank, LayerCondition.RightFlank));
        Assert.False(Holds(flank, LayerCondition.RightRear));
        Assert.True(Holds(flank, LayerCondition.LeftNotLit));

        var rear = State(ViperIds.SwiftskinsSting, ViperVenom.Hindstung);   // rear finisher: centre + left blade
        Assert.True(Holds(rear, LayerCondition.LeftRear));
        Assert.False(Holds(rear, LayerCondition.LeftRecommended));
    }

    [Fact]
    public void TheCentreSaysWhichFinisher()
    {
        var flank = State(ViperIds.HuntersSting, ViperVenom.Flankstung);
        Assert.True(Holds(flank, LayerCondition.CentreLit));
        Assert.True(Holds(flank, LayerCondition.CentreFlank));
        Assert.False(Holds(flank, LayerCondition.CentreRear));

        var rear = State(ViperIds.SwiftskinsSting);
        Assert.True(Holds(rear, LayerCondition.CentreRear));
        Assert.False(Holds(rear, LayerCondition.CentreFlank));

        Assert.False(Holds(State(steel: true), LayerCondition.CentreFlank));
        Assert.True(Holds(State(steel: true), LayerCondition.CentreNotLit));
    }

    [Theory]
    [InlineData(0, true, false)]
    [InlineData(49, true, false)]
    [InlineData(50, false, true)]    // enough to Reawaken counts as "at or above"
    [InlineData(100, false, true)]
    public void TheSerpentOfferingIsComparedWithTheLayersValue(int offering, bool below, bool atLeast)
    {
        var state = State(offering: offering);
        Assert.Equal(below, Holds(state, LayerCondition.OfferingBelow));
        Assert.Equal(atLeast, Holds(state, LayerCondition.OfferingAtLeast));
        Assert.True(Holds(state, LayerCondition.OfferingAtLeast, threshold: 0));
    }

    [Fact]
    public void TributesAndCoilsCountFromOne()
    {
        var state = State(reawakened: 20f, tributes: 3, coils: 2, level: 100);
        Assert.True(Holds(state, LayerCondition.TributeLit, 3));
        Assert.False(Holds(state, LayerCondition.TributeLit, 4));
        Assert.True(Holds(state, LayerCondition.TributeSlot, 5));
        Assert.True(Holds(state, LayerCondition.CoilLit, 2));
        Assert.False(Holds(state, LayerCondition.CoilLit, 3));
        Assert.False(Holds(State(tributes: 3), LayerCondition.TributeLit));   // only while Reawakened
        Assert.False(Holds(State(level: 85), LayerCondition.TributeSlot));    // no tributes before level 90
    }

    [Fact]
    public void SettingsColoursAreTheSettingsThemselves()
    {
        var state = State();
        Assert.Same(Config.RecommendColor, state.Colour(ColourSource.Recommended));
        Assert.Same(Config.FlankColor, state.Colour(ColourSource.FlankBlade));
        Assert.Same(Config.FlankCenterColor, state.Colour(ColourSource.FlankCentre));
        Assert.Same(Config.RearColor, state.Colour(ColourSource.RearBlade));
        Assert.Same(Config.RearCenterColor, state.Colour(ColourSource.RearCentre));
        Assert.Same(Config.LiquidColor, state.Colour(ColourSource.Liquid));

        // The followed colours change with the gauge.
        Assert.Same(Config.RearColor, State(ViperIds.SwiftskinsSting, ViperVenom.Hindstung).Colour(ColourSource.LeftBlade));
        Assert.Same(Config.FlankCenterColor, State(ViperIds.HuntersSting).Colour(ColourSource.Centre));
    }

    [Fact]
    public void NewThresholdsAreClamped()
    {
        var layer = new DesignLayer { Threshold = 250 };
        layer.Sanitize();
        Assert.Equal(100, layer.Threshold);
        Assert.Equal(50, new DesignLayer().Threshold);
    }
}
