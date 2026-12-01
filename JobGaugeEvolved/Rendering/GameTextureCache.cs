using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using JobGaugeEvolved.Configuration;
using Lumina.Data.Files;

namespace JobGaugeEvolved.Rendering;

/// <summary>A design layer's part, ready to draw: its texture and where the part is in it.</summary>
internal readonly record struct ResolvedPart(IDalamudTextureWrap Texture, Vector2 UvMin, Vector2 UvMax, Vector2 Size);

/// <summary>
/// Game UI textures for gauge designs, read from the player's install at runtime: ULD part lists, the textures, and
/// recoloured copies of them (colourised or hue-shifted, built once per setting from the texture's pixels).
/// </summary>
internal sealed class GameTextureCache : IDisposable
{
    // B8G8R8A8, as the outline tracing reads textures back too.
    private const int ReadbackFormat = 87;

    // Recoloured copies kept; beyond this the least recently used ones are released.
    private const int MaxVariants = 48;

    private readonly object gate = new();
    private readonly Dictionary<string, UldData> ulds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, SourcePixels> sources = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> pendingSources = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> failedSources = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Path, RecolorSettings Settings), Variant> variants = new();
    private readonly HashSet<(string Path, RecolorSettings Settings)> pendingVariants = new();
    private readonly HashSet<(string Path, RecolorSettings Settings)> failedVariants = new();
    private readonly List<(IDalamudTextureWrap Wrap, long Frame)> retired = new();
    private long frame;
    private bool disposed;

    private sealed record UldData(Dictionary<uint, string> Textures, Dictionary<(uint List, int Part), UldPart> Parts);

    private sealed record SourcePixels(RawImageSpecification Spec, byte[] Pixels, bool Bgra, float DominantHue);

    private sealed class Variant(IDalamudTextureWrap wrap)
    {
        public IDalamudTextureWrap Wrap { get; } = wrap;
        public long LastUsed { get; set; }
    }

    /// <summary>Call once per frame: releases textures retired a few frames ago, when no draw list uses them any more.</summary>
    public void Tick()
    {
        lock (gate) {
            frame++;
            for (var i = retired.Count - 1; i >= 0; i--) {
                if (frame - retired[i].Frame > 3) {
                    retired[i].Wrap.Dispose();
                    retired.RemoveAt(i);
                }
            }
        }
    }

    /// <summary>Resolves a layer's part, recoloured as asked. False while something is still loading, or if it doesn't exist.</summary>
    public bool TryGetPart(string uldPath, uint list, int index, bool hiRes, RecolorSettings recolor, out ResolvedPart part)
    {
        part = default;
        if (Uld(uldPath) is not { } uld || !uld.Parts.TryGetValue((list, index), out var p) ||
            !uld.Textures.TryGetValue(p.TextureId, out var basePath)) {
            return false;
        }

        var path = hiRes ? GameTextures.HiResPath(basePath) : basePath;
        var scale = path != basePath ? GameTextures.HiResScale : 1f;
        if (!TryGetTexture(path, recolor, out var texture)) {
            return false;
        }

        var (min, max) = p.Rect(scale);
        var size = texture.Size;
        if (size.X <= 0 || size.Y <= 0) {
            return false;
        }

        part = new ResolvedPart(texture, min / size, max / size, new Vector2(p.W, p.H));
        return true;
    }

    /// <summary>The part's size in gauge units, without loading its texture; false if the part doesn't exist.</summary>
    public bool TryGetPartSize(string uldPath, uint list, int index, out Vector2 size)
    {
        size = default;
        if (Uld(uldPath) is not { } uld || !uld.Parts.TryGetValue((list, index), out var p)) {
            return false;
        }

        size = new Vector2(p.W, p.H);
        return true;
    }

    /// <summary>A game texture, as it is or recoloured. False while loading or recolouring (a few frames).</summary>
    public bool TryGetTexture(string path, RecolorSettings recolor, out IDalamudTextureWrap texture)
    {
        texture = null!;
        if (recolor.Mode == RecolorMode.None) {
            if (!Service.TextureProvider.GetFromGame(path).TryGetWrap(out var plain, out _) || plain is null) {
                return false;
            }

            texture = plain;
            return true;
        }

        var key = (path, recolor);
        lock (gate) {
            if (disposed) {
                return false;
            }

            if (variants.TryGetValue(key, out var variant)) {
                variant.LastUsed = frame;
                texture = variant.Wrap;
                return true;
            }

            if (failedSources.Contains(path) || pendingVariants.Contains(key) || failedVariants.Contains(key)) {
                return false;
            }

            if (!sources.TryGetValue(path, out var source)) {
                RequestSource(path);
                return false;
            }

            pendingVariants.Add(key);
            _ = BuildVariant(key, source);
            return false;
        }
    }

    public void Dispose()
    {
        lock (gate) {
            disposed = true;
            foreach (var variant in variants.Values) {
                variant.Wrap.Dispose();
            }

            foreach (var (wrap, _) in retired) {
                wrap.Dispose();
            }

            variants.Clear();
            retired.Clear();
            sources.Clear();
        }
    }

    private UldData? Uld(string path)
    {
        if (string.IsNullOrEmpty(path)) {
            return null;
        }

        lock (gate) {
            if (ulds.TryGetValue(path, out var cached)) {
                return cached;
            }
        }

        UldData data;
        try {
            var file = Service.DataManager.GetFile<UldFile>(path);
            var textures = new Dictionary<uint, string>();
            var parts = new Dictionary<(uint, int), UldPart>();
            if (file != null) {
                foreach (var asset in file.AssetData) {
                    var texturePath = GameTextures.FromFixed(asset.Path);
                    if (texturePath.Length > 0) {
                        textures[asset.Id] = texturePath;
                    }
                }

                foreach (var list in file.Parts) {
                    for (var i = 0; i < list.Parts.Length; i++) {
                        var p = list.Parts[i];
                        parts[(list.Id, i)] = new UldPart(list.Id, i, p.TextureId, p.U, p.V, p.W, p.H);
                    }
                }
            }

            data = new UldData(textures, parts);
        }
        catch (Exception e) {
            Service.Log.Error(e, "Reading {Path} failed", path);
            data = new UldData(new Dictionary<uint, string>(), new Dictionary<(uint, int), UldPart>());
        }

        lock (gate) {
            ulds[path] = data;
        }

        return data;
    }

    // Called under the lock.
    private void RequestSource(string path)
    {
        if (!pendingSources.Add(path)) {
            return;
        }

        _ = Task.Run(async () =>
        {
            try {
                // Rented, so the shared texture stays alive while it is read back.
                using var wrap = await Service.TextureProvider.GetFromGame(path).RentAsync();
                RawImageSpecification spec;
                byte[] pixels;
                try {
                    (spec, pixels) = await Service.TextureReadbackProvider.GetRawImageAsync(
                        wrap, new TextureModificationArgs { DxgiFormat = ReadbackFormat }, leaveWrapOpen: true);
                }
                catch (Exception e) {
                    Service.Log.Debug(e, "Reading {Path} back as B8G8R8A8 failed; trying its own format", path);
                    (spec, pixels) = await Service.TextureReadbackProvider.GetRawImageAsync(
                        wrap, new TextureModificationArgs(), leaveWrapOpen: true);
                }

                var bgra = spec.DxgiFormat is 87 or 91;
                var rgba = spec.DxgiFormat is 28 or 29;
                if (!bgra && !rgba) {
                    throw new NotSupportedException($"texture format {spec.DxgiFormat} is not 32-bit colour");
                }

                var hue = Recolor.DominantHue(pixels, bgra);
                lock (gate) {
                    sources[path] = new SourcePixels(spec, pixels, bgra, hue);
                }
            }
            catch (Exception e) {
                Service.Log.Error(e, "Could not read {Path} to recolour it", path);
                lock (gate) {
                    failedSources.Add(path);
                }
            }
            finally {
                lock (gate) {
                    pendingSources.Remove(path);
                }
            }
        });
    }

    private async Task BuildVariant((string Path, RecolorSettings Settings) key, SourcePixels source)
    {
        try {
            var settings = key.Settings;
            var pixels = await Task.Run(() =>
            {
                var copy = (byte[])source.Pixels.Clone();
                Recolor.Apply(copy, source.Bgra, settings.Mode, Recolor.ShiftBetween(source.DominantHue, settings.TargetHue),
                    settings.Saturation / 100f, settings.Brightness / 100f);
                return copy;
            });

            var wrap = await Service.TextureProvider.CreateFromRawAsync(source.Spec, pixels, $"JobGaugeEvolved {key.Path} {settings}");
            lock (gate) {
                if (disposed) {
                    wrap.Dispose();
                    return;
                }

                variants[key] = new Variant(wrap) { LastUsed = frame };
                while (variants.Count > MaxVariants) {
                    var oldest = variants.MinBy(v => v.Value.LastUsed);
                    variants.Remove(oldest.Key);
                    retired.Add((oldest.Value.Wrap, frame));
                }
            }
        }
        catch (Exception e) {
            Service.Log.Error(e, "Recolouring {Path} failed", key.Path);
            lock (gate) {
                failedVariants.Add(key);
            }
        }
        finally {
            lock (gate) {
                pendingVariants.Remove(key);
            }
        }
    }
}
