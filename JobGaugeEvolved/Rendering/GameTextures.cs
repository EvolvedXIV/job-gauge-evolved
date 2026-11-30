using System;
using System.Collections.Generic;
using System.Numerics;

namespace JobGaugeEvolved.Rendering;

/// <summary>
/// One part of a game texture as a ULD (UI layout) file cuts it: a rectangle in the standard-resolution texture.
/// Parts are grouped in numbered lists; the game's UI nodes refer to them by list and index.
/// </summary>
internal readonly record struct UldPart(uint ListId, int Index, uint TextureId, int U, int V, int W, int H)
{
    /// <summary>"list.index", as shown on the texture explorer.</summary>
    public string Label => $"{ListId}.{Index}";

    public int Area => W * H;

    /// <summary>The rectangle in a texture <paramref name="scale"/> times the standard size (2 for "_hr1").</summary>
    public (Vector2 Min, Vector2 Max) Rect(float scale) =>
        (new Vector2(U, V) * scale, new Vector2(U + W, V + H) * scale);

    public bool Contains(Vector2 texel) => texel.X >= U && texel.Y >= V && texel.X < U + W && texel.Y < V + H;
}

/// <summary>Paths and parts of the game's UI textures. Only uses the BCL, so it is unit-tested.</summary>
internal static class GameTextures
{
    /// <summary>High-resolution textures are twice the size of the standard ones that ULD coordinates refer to.</summary>
    public const float HiResScale = 2f;

    /// <summary>The ULD file of a game addon, e.g. "JobHudRDB0" gives "ui/uld/JobHudRDB0.uld".</summary>
    public static string UldPath(string addon) => $"ui/uld/{addon}.uld";

    /// <summary>The high-resolution variant of a UI texture path: "ui/uld/X.tex" gives "ui/uld/X_hr1.tex".</summary>
    public static string HiResPath(string texturePath)
    {
        if (!texturePath.EndsWith(".tex", StringComparison.OrdinalIgnoreCase) ||
            texturePath.EndsWith("_hr1.tex", StringComparison.OrdinalIgnoreCase)) {
            return texturePath;
        }

        return texturePath[..^4] + "_hr1.tex";
    }

    /// <summary>A fixed-size, NUL-padded path from a game file as a string.</summary>
    public static string FromFixed(ReadOnlySpan<char> chars)
    {
        var end = chars.IndexOf('\0');
        return (end < 0 ? chars : chars[..end]).ToString().Trim();
    }

    /// <summary>The part under a point of the standard-resolution texture; the smallest one when parts overlap.</summary>
    public static UldPart? PartAt(IEnumerable<UldPart> parts, Vector2 texel)
    {
        UldPart? best = null;
        foreach (var part in parts) {
            if (part.Contains(texel) && (best is not { } b || part.Area < b.Area)) {
                best = part;
            }
        }

        return best;
    }

    /// <summary>A part's details on one line, for copying into a message.</summary>
    public static string Describe(string uld, UldPart part, string texturePath) =>
        $"{uld} part {part.Label}: texture {part.TextureId} ({texturePath}), U {part.U} V {part.V} W {part.W} H {part.H}";
}
