using System;
using System.IO;
using System.Numerics;
using JobGaugeEvolved.Configuration;
using Xunit;

namespace JobGaugeEvolved.Tests;

public sealed class DesignLibraryTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "jge-designs-" + Guid.NewGuid().ToString("N"), "Viper");

    public void Dispose()
    {
        var root = Path.GetDirectoryName(folder)!;
        if (Directory.Exists(root)) {
            Directory.Delete(root, recursive: true);
        }
    }

    private static GaugeDesign Design(float x) => new()
    {
        Layers = { new DesignLayer { Name = "Glow", Uld = "ui/uld/JobHudRDB1.uld", List = 1, Part = 1, Position = new Vector2(x, 0) } },
    };

    [Fact]
    public void SavedDesignsAreListedAndLoadBackTheSame()
    {
        var library = new DesignLibrary(folder);
        Assert.Empty(library.Names());   // the folder doesn't exist yet

        Assert.Equal("Red frame", library.Save("Red frame", Design(5)));
        Assert.Equal("blue frame", library.Save("blue frame", Design(7)));

        Assert.Equal(new[] { "blue frame", "Red frame" }, library.Names());   // sorted, ignoring case
        var loaded = library.Load("Red frame");
        Assert.NotNull(loaded);
        Assert.Equal("Red frame", loaded!.Name);
        Assert.Equal(new Vector2(5, 0), loaded.Layers[0].Position);

        // Readable files, one per design.
        Assert.Contains("\n", File.ReadAllText(Path.Combine(folder, "Red frame.json")));
        Assert.Empty(Directory.GetFiles(folder, "*.tmp"));
    }

    [Fact]
    public void SavingUnderAnExistingNameOverwritesIt()
    {
        var library = new DesignLibrary(folder);
        library.Save("Test", Design(1));
        Assert.True(library.Exists("Test"));
        library.Save("Test", Design(2));
        Assert.Single(library.Names());
        Assert.Equal(new Vector2(2, 0), library.Load("Test")!.Layers[0].Position);
    }

    [Fact]
    public void SavingDoesNotRenameTheWorkingDesign()
    {
        var library = new DesignLibrary(folder);
        var design = Design(1);
        design.Name = "Working";
        library.Save("Copy", design);
        Assert.Equal("Working", design.Name);
    }

    [Theory]
    [InlineData("  Red / blue: v2?  ", "Red _ blue_ v2_")]
    [InlineData("..\\..\\escape", ".._.._escape")]
    [InlineData("ends with dots...", "ends with dots")]
    [InlineData("   ", "")]
    public void NamesAreMadeSafe(string name, string clean) => Assert.Equal(clean, DesignLibrary.CleanName(name));

    [Fact]
    public void LongNamesAreCut() => Assert.Equal(DesignLibrary.MaxNameLength, DesignLibrary.CleanName(new string('a', 200)).Length);

    [Fact]
    public void EmptyNamesAndMissingDesignsAreRefused()
    {
        var library = new DesignLibrary(folder);
        Assert.Null(library.Save("  ", Design(1)));
        Assert.Null(library.Load("nothing"));
        Assert.False(library.Delete("nothing"));
    }

    [Fact]
    public void DeletingRemovesTheFile()
    {
        var library = new DesignLibrary(folder);
        library.Save("Gone", Design(1));
        Assert.True(library.Delete("Gone"));
        Assert.Empty(library.Names());
    }

    [Fact]
    public void ABrokenFileIsNotLoaded()
    {
        var library = new DesignLibrary(folder);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "Broken.json"), "{ not json");
        Assert.Contains("Broken", library.Names());
        Assert.Null(library.Load("Broken"));
    }
}
