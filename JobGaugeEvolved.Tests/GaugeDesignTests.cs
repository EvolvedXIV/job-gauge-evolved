using System;
using System.Numerics;
using JobGaugeEvolved.Configuration;
using JobGaugeEvolved.Rendering;
using Xunit;

namespace JobGaugeEvolved.Tests;

public class GaugeDesignTests
{
    private static GaugeDesign Sample() => new()
    {
        Name = "Viper test",
        Layers =
        {
            new DesignLayer
            {
                Name = "Frame glow", Uld = "ui/uld/JobHudRDB1.uld", List = 1, Part = 1, Position = new Vector2(-12.5f, 40f),
                Scale = 1.25f, Rotation = 15f, FlipX = true, Additive = true, Intensity = 1.8f,
                Recolor = RecolorMode.HueShift, Colour = ColourSource.Centre, CustomColour = new Vector4(1, 0, 0, 1),
                ShowWhen = LayerCondition.TributeLit, Index = 3, Pulse = PulseSource.CentreGlow,
            },
            new DesignLayer { Name = "Value", Kind = LayerKind.Text, Text = TextSource.ReawakenTimer, TextSize = 22f },
        },
    };

    [Fact]
    public void ADesignSurvivesCopyAndPaste()
    {
        var sample = Sample();
        sample.Sanitize();   // as the designer always has it (layers get their ids)
        var text = sample.ToJson();
        Assert.DoesNotContain("\n", text);           // one line, to paste into a message
        Assert.Contains("\"HueShift\"", text);       // enums by name, readable and stable

        var back = GaugeDesign.FromJson(text);
        Assert.NotNull(back);
        Assert.Equal(text, back!.ToJson());
        Assert.Equal(new Vector2(-12.5f, 40f), back.Layers[0].Position);
        Assert.Equal(LayerCondition.TributeLit, back.Layers[0].ShowWhen);
        Assert.Equal("1.1", back.Layers[0].PartLabel());
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"Version\":99,\"Layers\":[]}")]
    [InlineData("[1,2,3]")]
    public void TextThatIsNotADesignIsRefused(string text) => Assert.Null(GaugeDesign.FromJson(text));

    [Fact]
    public void PastedValuesAreClamped()
    {
        var design = GaugeDesign.FromJson(
            "{\"Version\":1,\"Layers\":[{\"Scale\":100,\"Opacity\":-2,\"Intensity\":50,\"Index\":0,\"ShowWhen\":\"CoilLit\",\"Position\":[1,2]}, null]}");
        Assert.NotNull(design);
        var layer = Assert.Single(design!.Layers);
        Assert.Equal(DesignLayer.MaxScale, layer.Scale);
        Assert.Equal(0f, layer.Opacity);
        Assert.Equal(DesignLayer.MaxIntensity, layer.Intensity);
        Assert.Equal(1, layer.Index);
        Assert.Equal(new Vector2(1, 2), layer.Position);
    }

    [Fact]
    public void ClonesAreIndependent()
    {
        var design = Sample();
        var copy = design.Clone();
        copy.Layers[0].Position = Vector2.One;
        copy.Layers.RemoveAt(1);
        Assert.Equal(new Vector2(-12.5f, 40f), design.Layers[0].Position);
        Assert.Equal(2, design.Layers.Count);
    }
}

public class LayerGeometryTests
{
    private static readonly Vector2 Uv0 = new(0.25f, 0f);
    private static readonly Vector2 Uv1 = new(0.5f, 0.2f);

    [Fact]
    public void APlainLayerIsCentredOnItsPosition()
    {
        var q = LayerGeometry.Quad(new Vector2(100, 50), new Vector2(40, 20), 1f, 0f, false, false, Uv0, Uv1);
        Assert.Equal(new Vector2(80, 40), q.TL);
        Assert.Equal(new Vector2(120, 60), q.BR);
        Assert.Equal(Uv0, q.UvTL);
        Assert.Equal(Uv1, q.UvBR);
        Assert.Equal(new ArtBox(80, 40, 40, 20), q.Bounds);
    }

    [Fact]
    public void ScaleRotationAndFlipsMoveTheCornersAndUvs()
    {
        var q = LayerGeometry.Quad(Vector2.Zero, new Vector2(40, 20), 2f, 90f, true, false, Uv0, Uv1);
        // 80x40 turned a quarter clockwise: the top left corner goes to the top right.
        Assert.Equal(20f, q.TL.X, 0.001f);
        Assert.Equal(-40f, q.TL.Y, 0.001f);
        Assert.Equal(new ArtBox(-20, -40, 40, 80), q.Bounds with { X = MathF.Round(q.Bounds.X), Y = MathF.Round(q.Bounds.Y), W = MathF.Round(q.Bounds.W), H = MathF.Round(q.Bounds.H) });
        Assert.Equal(new Vector2(Uv1.X, Uv0.Y), q.UvTL);   // flipped: the left corner reads the right of the part
    }

    [Fact]
    public void ACropKeepsTheBottom()
    {
        var q = LayerGeometry.Quad(Vector2.Zero, new Vector2(40, 100), 1f, 0f, false, false, Vector2.Zero, Vector2.One, cropTop: 0.25f);
        Assert.Equal(new Vector2(-20, -25), q.TL);
        Assert.Equal(new Vector2(20, 50), q.BR);
        Assert.Equal(new Vector2(0, 0.25f), q.UvTL);
        Assert.Equal(Vector2.One, q.UvBR);
    }

    [Fact]
    public void HitTestingFollowsTheRotation()
    {
        var q = LayerGeometry.Quad(Vector2.Zero, new Vector2(100, 10), 1f, 45f, false, false, Vector2.Zero, Vector2.One);
        Assert.True(q.Contains(new Vector2(30, 30)));    // along the turned bar
        Assert.False(q.Contains(new Vector2(30, -30)));  // across it
        Assert.True(q.Transform(new Vector2(500, 500), 2f).Contains(new Vector2(560, 560)));
    }
}
