using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JobGaugeEvolved.Configuration;

/// <summary>
/// Named designs saved as files (one readable JSON file each) in a folder, e.g. the plugin's
/// <c>designs/Viper/</c>. Files live apart from the settings, so they survive any plugin version, including one that
/// doesn't know designs. Only uses the BCL, so it is unit-tested.
/// </summary>
internal sealed class DesignLibrary(string folder)
{
    public const int MaxNameLength = 60;
    private const string Extension = ".json";

    public string Folder { get; } = folder;

    /// <summary>A name made safe to be a file name: no path or reserved characters, trimmed, not too long.</summary>
    public static string CleanName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) {
            return string.Empty;
        }

        var invalid = Path.GetInvalidFileNameChars().Concat(['/', '\\', ':', '*', '?', '"', '<', '>', '|']).ToHashSet();
        var chars = name.Trim().Select(c => invalid.Contains(c) || char.IsControl(c) ? '_' : c).ToArray();
        var clean = new string(chars).Trim().TrimEnd('.').Trim();
        return clean.Length > MaxNameLength ? clean[..MaxNameLength].Trim() : clean;
    }

    /// <summary>The saved designs' names, sorted.</summary>
    public IReadOnlyList<string> Names()
    {
        if (!Directory.Exists(Folder)) {
            return [];
        }

        return Directory.EnumerateFiles(Folder, "*" + Extension)
            .Select(Path.GetFileNameWithoutExtension)
            .OfType<string>()
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public bool Exists(string name) => CleanName(name) is { Length: > 0 } clean && File.Exists(PathOf(clean));

    /// <summary>Saves (or overwrites) a design under a name; returns the name used, or null if the name is empty.</summary>
    public string? Save(string name, GaugeDesign design)
    {
        var clean = CleanName(name);
        if (clean.Length == 0) {
            return null;
        }

        Directory.CreateDirectory(Folder);
        var copy = design.Clone();
        copy.Name = clean;

        // Written next to it first, then moved over it, so a crash never leaves half a file.
        var path = PathOf(clean);
        var temp = path + ".tmp";
        File.WriteAllText(temp, copy.ToJson(indented: true));
        File.Move(temp, path, overwrite: true);
        return clean;
    }

    /// <summary>A saved design, or null if it doesn't exist or isn't a design.</summary>
    public GaugeDesign? Load(string name)
    {
        var clean = CleanName(name);
        if (clean.Length == 0 || !File.Exists(PathOf(clean))) {
            return null;
        }

        var design = GaugeDesign.FromJson(File.ReadAllText(PathOf(clean)));
        if (design != null) {
            design.Name = clean;
        }

        return design;
    }

    public bool Delete(string name)
    {
        var clean = CleanName(name);
        if (clean.Length == 0 || !File.Exists(PathOf(clean))) {
            return false;
        }

        File.Delete(PathOf(clean));
        return true;
    }

    private string PathOf(string cleanName) => Path.Combine(Folder, cleanName + Extension);
}
