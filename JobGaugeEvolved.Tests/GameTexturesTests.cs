using System.Numerics;
using JobGaugeEvolved.Rendering;
using Xunit;

namespace JobGaugeEvolved.Tests;

public class GameTexturesTests
{
    [Fact]
    public void PathsFollowTheGamesNaming()
    {
        Assert.Equal("ui/uld/JobHudRDB0.uld", GameTextures.UldPath("JobHudRDB0"));
        Assert.Equal("ui/uld/JobHudRDB0_hr1.tex", GameTextures.HiResPath("ui/uld/JobHudRDB0.tex"));
        Assert.Equal("ui/uld/JobHudRDB0_hr1.tex", GameTextures.HiResPath("ui/uld/JobHudRDB0_hr1.tex"));
        Assert.Equal("ui/icon/000000/000001.png", GameTextures.HiResPath("ui/icon/000000/000001.png"));
    }

    [Fact]
    public void FixedPathsLoseTheirPadding()
    {
        Assert.Equal("ui/uld/JobHudRDB0.tex", GameTextures.FromFixed("ui/uld/JobHudRDB0.tex\0\0\0\0".ToCharArray()));
        Assert.Equal("abc", GameTextures.FromFixed("abc".ToCharArray()));
        Assert.Equal(string.Empty, GameTextures.FromFixed("\0\0".ToCharArray()));
    }

    [Fact]
    public void RectanglesScaleWithTheTexture()
    {
        var part = new UldPart(3, 2, 1, 10, 20, 30, 40);
        Assert.Equal("3.2", part.Label);
        Assert.Equal((new Vector2(10, 20), new Vector2(40, 60)), part.Rect(1f));
        Assert.Equal((new Vector2(20, 40), new Vector2(80, 120)), part.Rect(GameTextures.HiResScale));
    }

    [Fact]
    public void TheSmallestPartUnderThePointWins()
    {
        var big = new UldPart(0, 0, 1, 0, 0, 100, 100);
        var small = new UldPart(0, 1, 1, 10, 10, 20, 20);
        var other = new UldPart(1, 0, 1, 200, 0, 10, 10);
        var parts = new[] { big, small, other };

        Assert.Equal(small, GameTextures.PartAt(parts, new Vector2(15, 15)));
        Assert.Equal(big, GameTextures.PartAt(parts, new Vector2(50, 50)));
        Assert.Equal(other, GameTextures.PartAt(parts, new Vector2(205, 5)));
        Assert.Null(GameTextures.PartAt(parts, new Vector2(150, 150)));
        Assert.Null(GameTextures.PartAt(parts, new Vector2(30, 30) + new Vector2(70, 70)));   // the right/bottom edge is outside
    }

    [Fact]
    public void ADescriptionNamesEverythingNeededToFindThePartAgain()
    {
        var text = GameTextures.Describe("ui/uld/JobHudRDB0.uld", new UldPart(3, 2, 1, 10, 20, 30, 40), "ui/uld/JobHudRDB0_hr1.tex");
        Assert.Equal("ui/uld/JobHudRDB0.uld part 3.2: texture 1 (ui/uld/JobHudRDB0_hr1.tex), U 10 V 20 W 30 H 40", text);
    }
}
