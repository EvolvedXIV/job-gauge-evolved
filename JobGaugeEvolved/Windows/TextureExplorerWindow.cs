#if TESTING
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using JobGaugeEvolved.Gauges;
using JobGaugeEvolved.Rendering;
using Lumina.Data.Files;

namespace JobGaugeEvolved.Windows;

/// <summary>
/// Testing builds only (<c>/jge textures</c>): shows a game UI texture with every part its ULD file cuts from it
/// outlined and numbered, so parts can be picked for the gauges without any game art leaving the player's machine.
/// Everything is read from the game's own files at runtime.
/// </summary>
internal sealed class TextureExplorerWindow : Window
{
    private static readonly uint[] Backgrounds = [0xFF1A1A1Au, 0xFF808080u, 0xFFF0F0F0u];
    private static readonly string[] BackgroundNames = ["Dark", "Grey", "Light"];

    private readonly GaugeManager gauges;
    private readonly Plugin plugin;

    private string path = string.Empty;
    private string loadedPath = string.Empty;
    private string? error;
    private (uint Id, string Path)[] textures = [];
    private UldPart[] parts = [];
    private uint[] listIds = [];

    private int textureIndex;
    private bool hiRes = true;
    private float zoom = 1f;
    private int listFilter = -1;
    private bool showLabels = true;
    private int background;
    private UldPart? selected;

    private float previewZoom = 2f;
    private Vector4 tint = Vector4.One;
    private bool additive;
    private RecolorMode recolor = RecolorMode.None;
    private float saturation = 1f;
    private float brightness = 1f;
    private float intensity = 1f;

    private static readonly string[] RecolorNames = ["Multiply (as is)", "Colourise", "Hue shift"];

    public TextureExplorerWindow(Plugin plugin) : base("Game textures (testing build)###JobGaugeEvolvedTextures")
    {
        this.plugin = plugin;
        gauges = plugin.Gauges;
        Size = new Vector2(1100, 760);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void OnOpen()
    {
        // Start on the current job's gauge, if nothing was picked yet.
        if (path.Length == 0 && (gauges.Current ?? gauges.Gauges.FirstOrDefault()) is { } gauge) {
            Load(GameTextures.UldPath(gauge.GameAddons[0]));
        }
    }

    public override void Draw()
    {
        DrawSource();
        if (error is not null) {
            ImGui.TextColored(new Vector4(1f, 0.45f, 0.4f, 1f), error);
        }

        if (textures.Length == 0) {
            return;
        }

        DrawOptions();
        ImGui.Separator();

        var texture = textures[Math.Clamp(textureIndex, 0, textures.Length - 1)];
        var texturePath = hiRes ? GameTextures.HiResPath(texture.Path) : texture.Path;
        var scale = hiRes && texturePath != texture.Path ? GameTextures.HiResScale : 1f;
        var shown = parts.Where(p => p.TextureId == texture.Id && (listFilter < 0 || p.ListId == listIds[listFilter])).ToArray();

        if (!Service.TextureProvider.GetFromGame(texturePath).TryGetWrap(out var wrap, out var exception)) {
            ImGui.TextColored(new Vector4(1f, 0.45f, 0.4f, 1f),
                exception is null ? $"Loading {texturePath}…" : $"Could not load {texturePath}: {exception.Message}");
            return;
        }

        var side = 360f * ImGuiHelpersScale();
        using (var view = ImRaii.Child("##texture", new Vector2(-side, 0), true, ImGuiWindowFlags.HorizontalScrollbar)) {
            if (view) {
                DrawTexture(wrap.Handle, wrap.Size, scale, shown);
            }
        }

        ImGui.SameLine();
        using (var details = ImRaii.Child("##details", Vector2.Zero, true)) {
            if (details) {
                DrawDetails(wrap.Handle, wrap.Size, scale, texturePath, shown);
            }
        }
    }

    private static float ImGuiHelpersScale() => Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale;

    private void DrawSource()
    {
        ImGui.TextUnformatted("Layout (ULD) of:");
        foreach (var gauge in gauges.Gauges) {
            for (var i = 0; i < gauge.GameAddons.Count; i++) {
                ImGui.SameLine();
                var uld = GameTextures.UldPath(gauge.GameAddons[i]);
                var name = i < gauge.GameGaugeNames.Count ? gauge.GameGaugeNames[i] : gauge.GameAddons[i];
                if (ImGui.Button($"{gauge.Name}: {name}##{uld}")) {
                    Load(uld);
                }
            }
        }

        ImGui.SetNextItemWidth(420f * ImGuiHelpersScale());
        var enter = ImGui.InputText("##path", ref path, 260, ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.SameLine();
        if (ImGui.Button("Load") || enter) {
            Load(path.Trim());
        }

        ImGui.SameLine();
        ImGui.TextDisabled("any game .uld (all its textures and parts) or .tex (texture only)");
    }

    private void DrawOptions()
    {
        ImGui.SetNextItemWidth(360f * ImGuiHelpersScale());
        var current = textures[Math.Clamp(textureIndex, 0, textures.Length - 1)];
        using (var combo = ImRaii.Combo("Texture", $"#{current.Id}  {current.Path}")) {
            if (combo) {
                for (var i = 0; i < textures.Length; i++) {
                    if (ImGui.Selectable($"#{textures[i].Id}  {textures[i].Path}##{i}", i == textureIndex)) {
                        textureIndex = i;
                        selected = null;
                    }
                }
            }
        }

        ImGui.SameLine();
        ImGui.Checkbox("High resolution (_hr1)", ref hiRes);

        ImGui.SetNextItemWidth(160f * ImGuiHelpersScale());
        ImGui.SliderFloat("Zoom", ref zoom, 0.25f, 4f, "%.2fx");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(140f * ImGuiHelpersScale());
        using (var combo = ImRaii.Combo("Parts list", listFilter < 0 ? "All" : $"List {listIds[listFilter]}")) {
            if (combo) {
                if (ImGui.Selectable("All", listFilter < 0)) {
                    listFilter = -1;
                }

                for (var i = 0; i < listIds.Length; i++) {
                    if (ImGui.Selectable($"List {listIds[i]}", i == listFilter)) {
                        listFilter = i;
                    }
                }
            }
        }

        ImGui.SameLine();
        ImGui.Checkbox("Numbers", ref showLabels);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(90f * ImGuiHelpersScale());
        ImGui.Combo("Background", ref background, BackgroundNames, BackgroundNames.Length);
    }

    private void DrawTexture(ImTextureID handle, Vector2 size, float scale, UldPart[] shown)
    {
        var drawList = ImGui.GetWindowDrawList();
        var origin = ImGui.GetCursorScreenPos();
        var drawn = size * zoom;
        drawList.AddRectFilled(origin, origin + drawn, Backgrounds[background]);
        drawList.AddImage(handle, origin, origin + drawn);
        ImGui.InvisibleButton("##texture-hit", Vector2.Max(drawn, Vector2.One));

        // ULD coordinates are in the standard-resolution texture.
        var pixel = zoom * scale;
        UldPart? hovered = null;
        if (ImGui.IsItemHovered()) {
            hovered = GameTextures.PartAt(shown, (ImGui.GetMousePos() - origin) / pixel);
            if (hovered is { } h && ImGui.IsMouseClicked(ImGuiMouseButton.Left)) {
                selected = h;
            }
        }

        foreach (var part in shown) {
            var (min, max) = part.Rect(pixel);
            var colour = part == selected ? 0xFFFFD040u : part == hovered ? 0xFFFFFFFFu : 0xC040E0FFu;
            drawList.AddRect(origin + min, origin + max, colour, 0f, ImDrawFlags.None, part == selected ? 2f : 1f);
            if (showLabels) {
                var at = origin + min + new Vector2(2, 1);
                var textSize = ImGui.CalcTextSize(part.Label);
                drawList.AddRectFilled(at - new Vector2(1, 0), at + textSize + new Vector2(1, 0), 0xB0000000u);
                drawList.AddText(at, colour | 0xFF000000u, part.Label);
            }
        }

        if (hovered is { } tip) {
            ImGui.SetTooltip($"Part {tip.Label}\nU {tip.U}  V {tip.V}  W {tip.W}  H {tip.H}\nClick to select");
        }
    }

    private void DrawDetails(ImTextureID handle, Vector2 size, float scale, string texturePath, UldPart[] shown)
    {
        ImGui.TextWrapped(loadedPath);
        ImGui.TextUnformatted($"{texturePath}  ({size.X:0}×{size.Y:0})");
        ImGui.TextUnformatted($"{shown.Length} parts on this texture");
        ImGui.Separator();

        if (selected is not { } part) {
            ImGui.TextWrapped("Click a part on the texture, or in the list below, to see it on its own.");
        }
        else {
            ImGui.TextUnformatted($"Part {part.Label}   U {part.U}  V {part.V}  W {part.W}  H {part.H}");
            if (ImGui.Button("Copy details")) {
                ImGui.SetClipboardText(GameTextures.Describe(loadedPath, part, texturePath));
            }

            ImGui.SameLine();
            ImGui.TextDisabled("to paste into a message");

            if (loadedPath.EndsWith(".uld", StringComparison.OrdinalIgnoreCase)) {
                if (ImGui.Button("Add to design")) {
                    plugin.Designer.AddPart(loadedPath, part);
                }

                ImGui.SameLine();
                if (ImGui.Button("Add as animation frame")) {
                    plugin.Designer.AddFrame(loadedPath, part);
                }

                Widgets.HelpMarker("Adds it as the next frame of the animation selected in the designer's Animations " +
                                   "tab (a new animation if there is none).");

                using (ImRaii.Disabled(!plugin.Designer.HasSelection)) {
                    if (ImGui.Button("Replace the designer's selected layer or frame")) {
                        plugin.Designer.ReplacePart(loadedPath, part);
                    }
                }
            }

            ImGui.SetNextItemWidth(160f * ImGuiHelpersScale());
            ImGui.SliderFloat("Preview zoom", ref previewZoom, 0.5f, 8f, "%.1fx");
            var mode = (int)recolor;
            ImGui.SetNextItemWidth(160f * ImGuiHelpersScale());
            if (ImGui.Combo("Colour mode", ref mode, RecolorNames, RecolorNames.Length)) {
                recolor = (RecolorMode)mode;
            }

            Widgets.HelpMarker("Multiply only keeps colour the texture already has (a teal glow can't turn red).\n" +
                               "Colourise turns it into brightness first, so any colour works.\n" +
                               "Hue shift turns its hues to the colour's hue, keeping its own variation.\n" +
                               "The first frames after a change show nothing while the copy is made.");
            ImGui.ColorEdit4(recolor == RecolorMode.HueShift ? "Target colour" : "Tint (multiplied)", ref tint,
                ImGuiColorEditFlags.NoInputs);
            ImGui.SameLine();
            ImGui.Checkbox("Additive", ref additive);
            if (recolor == RecolorMode.HueShift) {
                ImGui.SetNextItemWidth(160f * ImGuiHelpersScale());
                ImGui.SliderFloat("Saturation", ref saturation, 0f, 2f, "%.2fx");
                ImGui.SetNextItemWidth(160f * ImGuiHelpersScale());
                ImGui.SliderFloat("Brightness", ref brightness, 0f, 2f, "%.2fx");
            }

            ImGui.SetNextItemWidth(160f * ImGuiHelpersScale());
            ImGui.SliderFloat("Intensity", ref intensity, 0f, 4f, "%.2f");

            var (min, max) = part.Rect(scale);
            var uv0 = min / size;
            var uv1 = max / size;
            var drawSize = new Vector2(part.W, part.H) * previewZoom;
            var drawList = ImGui.GetWindowDrawList();
            var at = ImGui.GetCursorScreenPos();
            drawList.AddRectFilled(at, at + drawSize, Backgrounds[background]);

            var settings = RecolorSettings.For(recolor, tint, saturation, brightness);
            var colour = recolor == RecolorMode.HueShift ? new Vector4(1f, 1f, 1f, tint.W) : tint;
            if (gauges.Textures.TryGetTexture(texturePath, settings, out var recoloured)) {
                var useAdditive = additive && AdditiveBlend.Available;
                if (useAdditive) {
                    AdditiveBlend.Begin(drawList);
                }

                for (var pass = 0f; pass < intensity; pass += 1f) {
                    var passColour = colour with { W = colour.W * MathF.Min(1f, intensity - pass) };
                    drawList.AddImage(recoloured.Handle, at, at + drawSize, uv0, uv1, ImGui.ColorConvertFloat4ToU32(passColour));
                }

                if (useAdditive) {
                    AdditiveBlend.End(drawList);
                }
            }
            else {
                drawList.AddText(at + new Vector2(6, 6), 0xFFFFFFFFu, "Recolouring…");
            }

            ImGui.Dummy(drawSize);
        }

        ImGui.Separator();
        using var table = ImRaii.Table("##parts", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.BordersInnerV);
        if (!table) {
            return;
        }

        ImGui.TableSetupColumn("Part");
        ImGui.TableSetupColumn("U, V");
        ImGui.TableSetupColumn("W × H");
        ImGui.TableHeadersRow();
        foreach (var p in shown) {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            if (ImGui.Selectable($"{p.Label}##row", p == selected, ImGuiSelectableFlags.SpanAllColumns)) {
                selected = p;
            }

            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{p.U}, {p.V}");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{p.W} × {p.H}");
        }
    }

    private void Load(string requested)
    {
        path = requested;
        loadedPath = requested;
        error = null;
        textures = [];
        parts = [];
        listIds = [];
        textureIndex = 0;
        listFilter = -1;
        selected = null;

        try {
            if (requested.EndsWith(".tex", StringComparison.OrdinalIgnoreCase)) {
                textures = [(0u, requested)];
                return;
            }

            var uld = Service.DataManager.GetFile<UldFile>(requested);
            if (uld == null) {
                error = $"{requested} was not found in the game's files.";
                return;
            }

            textures = uld.AssetData.Select(a => (a.Id, GameTextures.FromFixed(a.Path))).Where(t => t.Item2.Length > 0).ToArray();
            var found = new List<UldPart>();
            foreach (var list in uld.Parts) {
                for (var i = 0; i < list.Parts.Length; i++) {
                    var p = list.Parts[i];
                    found.Add(new UldPart(list.Id, i, p.TextureId, p.U, p.V, p.W, p.H));
                }
            }

            parts = found.ToArray();
            listIds = uld.Parts.Select(l => l.Id).Distinct().OrderBy(id => id).ToArray();
            if (textures.Length == 0) {
                error = $"{requested} lists no textures.";
            }
        }
        catch (Exception e) {
            error = $"Could not read {requested}: {e.Message}";
            Service.Log.Error(e, "Texture explorer: reading {Path} failed", requested);
        }
    }
}
#endif
