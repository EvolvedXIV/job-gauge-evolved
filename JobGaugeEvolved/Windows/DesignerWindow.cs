#if TESTING
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using JobGaugeEvolved.Configuration;
using JobGaugeEvolved.Gauges;
using JobGaugeEvolved.Rendering;

namespace JobGaugeEvolved.Windows;

/// <summary>
/// Testing builds only (<c>/jge design</c>): compose a gauge from game texture parts. Layers are added from the
/// texture explorer, placed by dragging, stacked front to back, recoloured and tied to the gauge's state. The design
/// is saved in the settings and can be copied as text, to become a built-in look.
/// </summary>
internal sealed class DesignerWindow : Window
{
    private static readonly uint[] Backgrounds = [0xFF1A1A1Au, 0xFF606060u, 0xFFD8D8D8u, 0x00000000u];
    private static readonly string[] BackgroundNames = ["Dark", "Grey", "Light", "None (see the game)"];

    private static readonly (LayerCondition, string)[] Conditions =
    [
        (LayerCondition.Always, "Always"),
        (LayerCondition.LeftLit, "Left blade lit (any colour)"),
        (LayerCondition.LeftRecommended, "Left blade: recommended button"),
        (LayerCondition.LeftFlank, "Left blade: flank"),
        (LayerCondition.LeftRear, "Left blade: rear"),
        (LayerCondition.LeftNotLit, "Left blade not lit"),
        (LayerCondition.RightLit, "Right blade lit (any colour)"),
        (LayerCondition.RightRecommended, "Right blade: recommended button"),
        (LayerCondition.RightFlank, "Right blade: flank"),
        (LayerCondition.RightRear, "Right blade: rear"),
        (LayerCondition.RightNotLit, "Right blade not lit"),
        (LayerCondition.CentreLit, "Centre lit (flank or rear)"),
        (LayerCondition.CentreFlank, "Centre: flank"),
        (LayerCondition.CentreRear, "Centre: rear"),
        (LayerCondition.CentreNotLit, "Centre not lit"),
        (LayerCondition.AnyLit, "Anything lit"),
        (LayerCondition.OfferingBelow, "Serpent Offering below the value"),
        (LayerCondition.OfferingAtLeast, "Serpent Offering at or above the value"),
        (LayerCondition.Reawakened, "Reawakened"),
        (LayerCondition.NotReawakened, "Not Reawakened"),
        (LayerCondition.TributeSlot, "Tribute N exists at your level"),
        (LayerCondition.TributeLit, "Tribute N lit"),
        (LayerCondition.CoilSlot, "Coil N exists at your level"),
        (LayerCondition.CoilLit, "Coil N held"),
    ];

    private static readonly (ColourSource, string)[] ColourSources =
    [
        (ColourSource.Custom, "Its own colour"),
        (ColourSource.Recommended, "Setting: Recommended button"),
        (ColourSource.FlankBlade, "Setting: Flank: blade"),
        (ColourSource.FlankCentre, "Setting: Flank: centre"),
        (ColourSource.RearBlade, "Setting: Rear: blade"),
        (ColourSource.RearCentre, "Setting: Rear: centre"),
        (ColourSource.Liquid, "Setting: Liquid"),
        (ColourSource.Tributes, "Setting: Anguine Tributes"),
        (ColourSource.Coils, "Setting: Coils"),
        (ColourSource.LeftBlade, "Follows the left blade (its colour right now)"),
        (ColourSource.RightBlade, "Follows the right blade (its colour right now)"),
        (ColourSource.Centre, "Follows the centre (flank or rear, right now)"),
    ];

    private static readonly (RecolorMode, string)[] RecolorModes =
    [
        (RecolorMode.None, "Multiply (as is)"),
        (RecolorMode.Colourise, "Colourise"),
        (RecolorMode.HueShift, "Hue shift"),
    ];

    private static readonly (FillSource, string)[] FillSources =
    [
        (FillSource.None, "No"),
        (FillSource.SerpentOffering, "Serpent Offering (fills from the bottom)"),
    ];

    private static readonly (PulseSource, string)[] PulseSources =
    [
        (PulseSource.None, "Nothing"),
        (PulseSource.Always, "Always (its own timing)"),
        (PulseSource.BladeGlow, "Blade and stone glow (its settings)"),
        (PulseSource.CentreGlow, "Centre glow (its settings)"),
    ];

    private static readonly (PulseMode, string)[] PulseModes =
    [
        (PulseMode.Explode, "Explode (grows out and fades)"),
        (PulseMode.Opacity, "Opacity (fades in and out)"),
    ];

    private static readonly (ShapeKind, string)[] ShapeKinds =
    [
        (ShapeKind.Square, "Square"),
        (ShapeKind.Rectangle, "Rectangle"),
        (ShapeKind.Parallelogram, "Parallelogram"),
        (ShapeKind.Circle, "Circle / oval"),
        (ShapeKind.SemiCircle, "Semicircle"),
        (ShapeKind.Rhombus, "Rhombus"),
    ];

    private static readonly (GlowDirection, string)[] GlowDirections =
    [
        (GlowDirection.Outward, "Outward"),
        (GlowDirection.Inward, "Inward"),
        (GlowDirection.Both, "Both ways"),
    ];

    private static readonly (MaskMode, string)[] MaskModes =
    [
        (MaskMode.None, "No mask"),
        (MaskMode.KeepInside, "Keep inside (cut what is outside)"),
        (MaskMode.KeepOutside, "Keep outside (cut what is inside)"),
    ];

    private static readonly (LayerFollow, string)[] Follows =
    [
        (LayerFollow.None, "Nothing (its own position)"),
        (LayerFollow.FillEdge, "Top edge of a layer's fill level"),
    ];

    private static readonly (TextSource, string)[] TextSources =
    [
        (TextSource.SerpentOffering, "Serpent Offering value"),
        (TextSource.ReawakenTimer, "Reawaken timer"),
    ];

    private readonly Plugin plugin;
    private readonly GaugeManager gauges;

    // The selected layer, as indices from the top list into groups (empty: none).
    private int[] selection = [];
    private int previewState = -1;   // -1: the game now; -2: cycle through all; otherwise that made-up state
    private bool showAll;
    private float zoom = 1.5f;
    private Vector2 pan;
    private int background;
    private bool dragging;
    private string? status;
    private bool unsaved;

    // Undo: one step per change (a whole drag or slider move), recorded when it is let go.
    private const int MaxUndo = 30;
    private readonly UndoHistory<GaugeDesign> history = new(MaxUndo);
    private GaugeDesign? tracked;      // the design the history belongs to
    private GaugeDesign? committed;    // a copy of it as of the last recorded step
    private bool pendingCommit;
    private DesignLayer? renamingLayer;
    private bool focusRename;
    private bool scrollToSelected;

    // Animations tab.
    private bool animationsTab;
    private bool selectAnimationsTab;
    private int selectedAnimation = -1;
    private int selectedFrame = -1;
    private bool playing = true;
    private bool onionSkin = true;
    private Vector2 animationPan;
    private bool frameDragging;

    // Saved designs (files), per gauge.
    private readonly Dictionary<string, DesignLibrary> libraries = new();
    private IReadOnlyList<string>? savedNames;
    private bool libraryDirty;        // the working design changed since it was last saved or loaded
    private string saveAsName = string.Empty;
    private string? pendingLoad;      // a saved design to switch to once unsaved changes are dealt with ("" = new)
    private bool openSaveAs;
    private bool openDiscard;
    private bool openDelete;

    public DesignerWindow(Plugin plugin) : base("Gauge designer (testing build)###JobGaugeEvolvedDesigner")
    {
        this.plugin = plugin;
        gauges = plugin.Gauges;
        Size = new Vector2(1250, 780);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    private IJobGauge Gauge => gauges.Current ?? gauges.Gauges[0];

    private GaugeDesign Design => Gauge.Config.Design;

    /// <summary>Adds a game texture part as a new layer (into the selected group, if one is), and selects it.</summary>
    public void AddPart(string uld, UldPart part)
    {
        var layer = new DesignLayer
        {
            Name = $"{System.IO.Path.GetFileNameWithoutExtension(uld)} {part.Label}",
            Uld = uld,
            List = part.ListId,
            Part = part.Index,
        };

        // New layers land in the middle of what is already there.
        var centre = Vector2.Zero;
        if (Design.Layers.Count > 0) {
            var box = DesignRenderer.Bounds(Design, gauges.Textures);
            centre = new Vector2(box.X + box.W / 2f, box.Y + box.H / 2f);
        }

        InsertNew(layer, centre);
        IsOpen = true;
    }

    /// <summary>Where a layer sits: the list holding it, its index there, and the place of the groups around it.</summary>
    private readonly record struct LayerSlot(List<DesignLayer> List, int Index, DesignLayer Layer, Placement Parent, int[] Path);

    private LayerSlot? Resolve(int[] path)
    {
        var list = Design.Layers;
        var parent = Placement.Identity;
        for (var depth = 0; depth < path.Length; depth++) {
            var i = path[depth];
            if (i < 0 || i >= list.Count) {
                return null;
            }

            var layer = list[i];
            if (depth == path.Length - 1) {
                return new LayerSlot(list, i, layer, parent, path);
            }

            if (layer.Kind != LayerKind.Group) {
                return null;
            }

            parent = parent.Then(layer.Placement());
            list = layer.Children;
        }

        return null;
    }

    private LayerSlot? SelectedSlot => selection.Length == 0 ? null : Resolve(selection);

    /// <summary>The path to a layer (by reference), or empty.</summary>
    private int[] FindPath(DesignLayer target) => FindPath(Design.Layers, target, []) ?? [];

    private static int[]? FindPath(List<DesignLayer> list, DesignLayer target, int[] prefix)
    {
        for (var i = 0; i < list.Count; i++) {
            if (ReferenceEquals(list[i], target)) {
                return [.. prefix, i];
            }

            if (FindPath(list[i].Children, target, [.. prefix, i]) is { } inner) {
                return inner;
            }
        }

        return null;
    }

    private void Select(int[] path, bool scroll = true)
    {
        selection = path;
        scrollToSelected |= scroll;
    }

    /// <summary>
    /// Puts a new layer into the selected group (at its front), or just above the selected layer, or at the front;
    /// <paramref name="worldCentre"/> is where it should appear, whatever group it ends up in.
    /// </summary>
    private void InsertNew(DesignLayer layer, Vector2? worldCentre = null)
    {
        List<DesignLayer> list;
        int index;
        Placement parent;
        if (SelectedSlot is { Layer.Kind: LayerKind.Group } group && group.Path.Length < DesignLayer.MaxDepth) {
            list = group.Layer.Children;
            index = list.Count;
            parent = group.Parent.Then(group.Layer.Placement());
        }
        else if (SelectedSlot is { } slot) {
            list = slot.List;
            index = slot.Index + 1;
            parent = slot.Parent;
        }
        else {
            list = Design.Layers;
            index = list.Count;
            parent = Placement.Identity;
        }

        if (worldCentre is { } centre) {
            layer.Position = parent.ToLocal(centre);
        }

        list.Insert(index, layer);
        Select(FindPath(layer));
        Changed();
    }

    private static void SetPlacement(DesignLayer layer, Placement at)
    {
        layer.Position = at.Centre;
        layer.Scale = Math.Clamp(at.Scale, DesignLayer.MinScale, DesignLayer.MaxScale);
        layer.Rotation = at.Rotation % 360f;
        layer.FlipX = at.FlipX;
        layer.FlipY = at.FlipY;
    }

    /// <summary>How many groups deep a layer's own contents go (0 for anything but a group).</summary>
    private static int Height(DesignLayer layer) =>
        layer.Children.Count == 0 ? 0 : 1 + layer.Children.Max(Height);

    /// <summary>
    /// Adds a game texture part as the next frame of the selected animation (a new animation if there is none), selects
    /// it and shows the Animations tab.
    /// </summary>
    public void AddFrame(string uld, UldPart part)
    {
        if (SelectedAnimation is not { } animation) {
            animation = NewAnimation();
        }

        animation.Frames.Add(new AnimationFrame { Uld = uld, List = part.ListId, Part = part.Index });
        selectedFrame = animation.Frames.Count - 1;
        playing = false;
        selectAnimationsTab = true;
        IsOpen = true;
        Changed();
    }

    /// <summary>Points the selected layer (or, in the Animations tab, the selected frame) at another part.</summary>
    public bool ReplacePart(string uld, UldPart part)
    {
        if (animationsTab) {
            if (SelectedFrame is not { } frame) {
                return false;
            }

            frame.Uld = uld;
            frame.List = part.ListId;
            frame.Part = part.Index;
            Changed();
            return true;
        }

        if (Selected is not { Kind: LayerKind.Part } layer) {
            return false;
        }

        layer.Uld = uld;
        layer.List = part.ListId;
        layer.Part = part.Index;
        Changed();
        return true;
    }

    public bool HasSelection => animationsTab ? SelectedFrame is not null : Selected is { Kind: LayerKind.Part };

    private DesignAnimation? SelectedAnimation =>
        selectedAnimation >= 0 && selectedAnimation < Design.Animations.Count ? Design.Animations[selectedAnimation] : null;

    private AnimationFrame? SelectedFrame =>
        SelectedAnimation is { } a && selectedFrame >= 0 && selectedFrame < a.Frames.Count ? a.Frames[selectedFrame] : null;

    private DesignAnimation NewAnimation()
    {
        var id = Design.NextAnimationId();
        var animation = new DesignAnimation { Id = id, Name = $"Animation {id}" };
        Design.Animations.Add(animation);
        selectedAnimation = Design.Animations.Count - 1;
        selectedFrame = -1;
        return animation;
    }

    private DesignLayer? Selected => SelectedSlot?.Layer;

    public override void Draw()
    {
        TrackDesign();
        HandleShortcuts();
        DrawLibrary();
        DrawToolbar();

        animationsTab = false;
        using (var tabs = ImRaii.TabBar("##designer-tabs")) {
            if (tabs) {
                if (ImGui.BeginTabItem("Layers")) {
                    DrawLayersTab();
                    ImGui.EndTabItem();
                }

                var flags = selectAnimationsTab ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
                selectAnimationsTab = false;
                if (ImGui.BeginTabItem("Animations", flags)) {
                    animationsTab = true;
                    DrawAnimationsTab();
                    ImGui.EndTabItem();
                }
            }
        }

        // An undo step, and saving, once a slider or drag is released, not on every frame of it.
        if (pendingCommit && !ImGui.IsAnyItemActive() && !dragging && !frameDragging) {
            Commit();
        }

        if (unsaved && !ImGui.IsAnyItemActive()) {
            SaveNow();
        }
    }

    private void DrawLayersTab()
    {
        var scale = ImGuiHelpers.GlobalScale;
        using (var list = ImRaii.Child("##layers", new Vector2(250 * scale, 0), true)) {
            if (list) {
                DrawLayerList();
            }
        }

        ImGui.SameLine();
        using (var canvas = ImRaii.Child("##canvas", new Vector2(-360 * scale, 0), true,
                   ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)) {
            if (canvas) {
                DrawCanvas();
            }
        }

        ImGui.SameLine();
        using (var props = ImRaii.Child("##properties", Vector2.Zero, true)) {
            if (props) {
                DrawProperties();
            }
        }
    }

    private void DrawAnimationsTab()
    {
        var scale = ImGuiHelpers.GlobalScale;
        using (var list = ImRaii.Child("##animations", new Vector2(250 * scale, 0), true)) {
            if (list) {
                DrawAnimationList();
            }
        }

        ImGui.SameLine();
        using (var canvas = ImRaii.Child("##animation-canvas", new Vector2(-360 * scale, 0), true,
                   ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)) {
            if (canvas) {
                DrawAnimationCanvas();
            }
        }

        ImGui.SameLine();
        using (var props = ImRaii.Child("##animation-properties", Vector2.Zero, true)) {
            if (props) {
                DrawAnimationProperties();
            }
        }
    }

    private void DrawAnimationList()
    {
        var animations = Design.Animations;
        ImGui.TextUnformatted("Animations");
        ImGui.TextDisabled("layers show one by its #number");
        if (ImGui.SmallButton("New animation")) {
            NewAnimation();
            Changed();
        }

        ImGui.Separator();

        // A third of the pane for the animations, the rest for the frames; both lists scroll on their own.
        var listHeight = MathF.Max(ImGui.GetTextLineHeightWithSpacing() * 3f, ImGui.GetContentRegionAvail().Y * 0.3f);
        using (var rows = ImRaii.Child("##animation-rows", new Vector2(0, listHeight), false)) {
            if (rows) {
                for (var i = 0; i < animations.Count; i++) {
                    var animation = animations[i];
                    var users = Design.AllLayers().Count(l => l.Kind == LayerKind.Animation && l.Animation == animation.Id);
                    var label = $"{animation.Label()}  ({animation.Frames.Count} frames{(users > 0 ? $", {users} layers" : string.Empty)})";
                    if (ImGui.Selectable($"{label}##anim{i}", i == selectedAnimation)) {
                        selectedAnimation = i;
                        selectedFrame = animation.Frames.Count > 0 ? 0 : -1;
                    }
                }
            }
        }

        var selectedAnim = SelectedAnimation;
        using (ImRaii.Disabled(selectedAnim is null)) {
            if (ImGui.Button("Duplicate##anim") && selectedAnim is not null) {
                var copy = selectedAnim.Clone();
                copy.Id = Design.NextAnimationId();
                copy.Name += " copy";
                animations.Add(copy);
                selectedAnimation = animations.Count - 1;
                Changed();
            }

            ImGui.SameLine();
            if (ImGui.Button("Delete##anim") && selectedAnim is not null) {
                animations.RemoveAt(selectedAnimation);
                selectedAnimation = Math.Min(selectedAnimation, animations.Count - 1);
                selectedFrame = -1;
                Changed();
                selectedAnim = SelectedAnimation;
            }
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.TextUnformatted(selectedAnim is null ? "Frames" : $"Frames of {selectedAnim.Label()}");
        ImGui.TextDisabled("add: \"Add as animation frame\" in the explorer");

        using (var rows = ImRaii.Child("##frame-rows", new Vector2(0, -ControlsHeight(2)), false)) {
            if (rows) {
                var frames = selectedAnim?.Frames ?? [];
                for (var i = 0; i < frames.Count; i++) {
                    var frame = frames[i];
                    var file = Path.GetFileNameWithoutExtension(frame.Uld);
                    if (ImGui.Selectable($"{i + 1}.  {file} {frame.PartLabel()}{(frame.OwnLook ? "  (own look)" : string.Empty)}##frame{i}",
                            i == selectedFrame)) {
                        selectedFrame = i;
                        playing = false;
                    }
                }
            }
        }

        ImGui.Separator();
        using (ImRaii.Disabled(SelectedFrame is null)) {
            var frames = selectedAnim?.Frames;
            if (ImGui.Button("Earlier") && frames is not null && SelectedFrame is not null && selectedFrame > 0) {
                (frames[selectedFrame], frames[selectedFrame - 1]) = (frames[selectedFrame - 1], frames[selectedFrame]);
                selectedFrame--;
                Changed();
            }

            ImGui.SameLine();
            if (ImGui.Button("Later") && frames is not null && SelectedFrame is not null && selectedFrame < frames.Count - 1) {
                (frames[selectedFrame], frames[selectedFrame + 1]) = (frames[selectedFrame + 1], frames[selectedFrame]);
                selectedFrame++;
                Changed();
            }

            if (ImGui.Button("Duplicate##frame") && frames is not null && SelectedFrame is not null) {
                frames.Insert(selectedFrame + 1, frames[selectedFrame].Clone());
                selectedFrame++;
                Changed();
            }

            ImGui.SameLine();
            if (ImGui.Button("Delete##frame") && frames is not null && SelectedFrame is not null) {
                frames.RemoveAt(selectedFrame);
                selectedFrame = Math.Min(selectedFrame, frames.Count - 1);
                Changed();
            }
        }
    }

    private void DrawAnimationCanvas()
    {
        if (SelectedAnimation is not { } animation) {
            ImGui.TextWrapped("Make an animation with \"New animation\", or add a part with \"Add as animation frame\" " +
                              "in the texture explorer.");
            return;
        }

        var frames = animation.Frames.Count;
        if (ImGui.Button(playing ? "Pause" : "Play")) {
            playing = !playing;
        }

        ImGui.SameLine();
        if (ImGui.Button("<") && frames > 0) {
            playing = false;
            selectedFrame = (Math.Max(0, selectedFrame) - 1 + frames) % frames;
        }

        ImGui.SameLine();
        if (ImGui.Button(">") && frames > 0) {
            playing = false;
            selectedFrame = (Math.Max(-1, selectedFrame) + 1) % frames;
        }

        ImGui.SameLine();
        ImGui.Checkbox("Previous frame faintly", ref onionSkin);
        Widgets.HelpMarker("While paused, the frame before the selected one is shown faintly, to line frames up.");

        var time = ImGui.GetTime();
        var shown = playing ? animation.FrameAt(time) : selectedFrame;
        ImGui.SameLine();
        ImGui.TextDisabled(frames == 0 ? "no frames yet" : $"frame {shown + 1} / {frames}  at {animation.FrameRate:0.#} fps");

        var drawList = ImGui.GetWindowDrawList();
        var min = ImGui.GetCursorScreenPos();
        var size = Vector2.Max(ImGui.GetContentRegionAvail(), new Vector2(50, 50));
        var max = min + size;
        if (Backgrounds[background] != 0) {
            drawList.AddRectFilled(min, max, Backgrounds[background]);
        }

        var origin = min + size / 2f + animationPan;
        drawList.AddLine(origin - new Vector2(10, 0), origin + new Vector2(10, 0), 0x80FFFFFFu);
        drawList.AddLine(origin - new Vector2(0, 10), origin + new Vector2(0, 10), 0x80FFFFFFu);

        var centre = new Placement(Vector2.Zero, 1f, 0f, false, false);
        var state = PreviewState();
        drawList.PushClipRect(min, max, true);
        if (!playing && onionSkin && frames > 1 && selectedFrame >= 0) {
            DesignRenderer.DrawFrame(drawList, animation, (selectedFrame - 1 + frames) % frames, centre, PulseSpec.None,
                FillSource.None, origin, zoom, state, gauges.Textures, time, alpha: 0.35f);
        }

        DesignRenderer.DrawFrame(drawList, animation, shown, centre, PulseSpec.None, FillSource.None, origin, zoom, state,
            gauges.Textures, time);
        if (!playing && SelectedFrame is { } frame && DesignRenderer.FrameQuad(frame, centre, gauges.Textures) is { } quad) {
            var q = quad.Transform(origin, zoom);
            drawList.AddQuad(q.TL, q.TR, q.BR, q.BL, 0xFF40D0FFu, 1.5f);
        }

        drawList.PopClipRect();

        // Drag moves the selected frame (paused), right or middle drag pans, wheel zooms, arrows nudge.
        ImGui.InvisibleButton("##animation-hit", size,
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight | ImGuiButtonFlags.MouseButtonMiddle);
        var hovered = ImGui.IsItemHovered();
        if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left) && SelectedFrame is not null) {
            playing = false;
            frameDragging = true;
        }

        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left)) {
            if (frameDragging) {
                Changed();
            }

            frameDragging = false;
        }

        if (frameDragging && SelectedFrame is { } moving && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 0f)) {
            moving.Offset += ImGui.GetIO().MouseDelta / zoom;
        }

        if (ImGui.IsItemActive() && (ImGui.IsMouseDragging(ImGuiMouseButton.Right, 0f) || ImGui.IsMouseDragging(ImGuiMouseButton.Middle, 0f))) {
            animationPan += ImGui.GetIO().MouseDelta;
        }

        if (hovered && ImGui.GetIO().MouseWheel != 0f) {
            zoom = Math.Clamp(zoom * (ImGui.GetIO().MouseWheel > 0 ? 1.1f : 1f / 1.1f), 0.25f, 6f);
        }

        if (hovered && !playing && SelectedFrame is { } nudged) {
            var step = ImGui.GetIO().KeyShift ? 10f : 1f;
            var move = Vector2.Zero;
            move.X += ImGui.IsKeyPressed(ImGuiKey.RightArrow) ? step : 0f;
            move.X -= ImGui.IsKeyPressed(ImGuiKey.LeftArrow) ? step : 0f;
            move.Y += ImGui.IsKeyPressed(ImGuiKey.DownArrow) ? step : 0f;
            move.Y -= ImGui.IsKeyPressed(ImGuiKey.UpArrow) ? step : 0f;
            if (move != Vector2.Zero) {
                nudged.Offset += move;
                Changed();
            }
        }

        ImGui.SetCursorScreenPos(min + new Vector2(6, 4));
        ImGui.TextDisabled("the cross is the animation's centre (the layer's position)  drag: move the selected frame");
    }

    private void DrawAnimationProperties()
    {
        if (SelectedAnimation is not { } animation) {
            ImGui.TextWrapped("Select an animation in the list.");
            return;
        }

        var changed = false;
        changed |= ImGui.InputText("Name##anim", ref animation.Name, 80);
        ImGui.TextDisabled($"Number #{animation.Id}: layers show it by this, so renaming is safe.");
        changed |= ImGui.SliderFloat("Frame rate", ref animation.FrameRate, DesignAnimation.MinFrameRate,
            DesignAnimation.MaxFrameRate, "%.1f fps");

        Widgets.SectionHeader("Shared look");
        ImGui.TextDisabled("for every frame without its own look");
        using (ImRaii.PushId("shared-look")) {
            changed |= DrawLook(animation.Look);
        }

        if (SelectedFrame is { } frame) {
            Widgets.SectionHeader($"Frame {selectedFrame + 1}");
            ImGui.TextDisabled($"{frame.Uld}  part {frame.PartLabel()}");
            changed |= ImGui.Checkbox("High resolution##frame", ref frame.HiRes);
            changed |= ImGui.DragFloat2("Offset", ref frame.Offset, 0.5f, -2000f, 2000f, "%.1f");
            Widgets.HelpMarker("From the animation's centre, which the layer places. Drag on the canvas or use the arrows.");
            changed |= ImGui.SliderFloat("Scale##frame", ref frame.Scale, DesignLayer.MinScale, 4f, "%.2fx");
            changed |= ImGui.SliderFloat("Rotation##frame", ref frame.Rotation, -180f, 180f, "%.0f°");
            changed |= ImGui.Checkbox("Flip left-right##frame", ref frame.FlipX);
            ImGui.SameLine();
            changed |= ImGui.Checkbox("Flip up-down##frame", ref frame.FlipY);

            changed |= ImGui.Checkbox("Its own look", ref frame.OwnLook);
            if (frame.OwnLook) {
                using (ImRaii.PushId("frame-look")) {
                    changed |= DrawLook(frame.Look);
                }
            }
        }

        if (changed) {
            Changed();
        }
    }

    private bool DrawLook(LayerLook look) => DrawLook(ref look.Opacity, ref look.Intensity, ref look.Additive,
        ref look.Recolor, ref look.Colour, ref look.CustomColour, ref look.Saturation, ref look.Brightness);

    /// <summary>The look settings, for a part layer's fields or a <see cref="LayerLook"/>.</summary>
    /// <param name="texture">A texture's look; without one (a shape's glow) there is no colour mode.</param>
    private bool DrawLook(ref float opacity, ref float intensity, ref bool additive, ref RecolorMode recolor,
        ref ColourSource colour, ref Vector4 customColour, ref float saturation, ref float brightness, bool texture = true)
    {
        var changed = false;
        changed |= ImGui.SliderFloat("Opacity", ref opacity, 0f, 1f, "%.2f");
        changed |= ImGui.SliderFloat("Intensity", ref intensity, 0f, DesignLayer.MaxIntensity, "%.2f");
        Widgets.HelpMarker("Above 1 it is drawn again on top of itself: brighter glows, especially additive.");
        changed |= ImGui.Checkbox("Additive", ref additive);

        if (texture) {
            changed |= Widgets.EnumCombo("Colour mode", ref recolor, RecolorModes);
            Widgets.HelpMarker("Multiply only keeps colour the texture already has (a teal glow can't turn red).\n" +
                               "Colourise turns it into brightness first, so any colour works.\n" +
                               "Hue shift turns the texture's hues to the colour's hue, keeping its own variation.");
        }

        changed |= Widgets.EnumCombo("Colour", ref colour, ColourSources);
        if (colour == ColourSource.Custom) {
            changed |= ImGui.ColorEdit4("Its colour", ref customColour, ImGuiColorEditFlags.AlphaBar);
        }
        else {
            // The setting as it is now (in the previewed state, for the colours that follow the gauge).
            var spec = PreviewState().Colour(colour);
            ImGui.ColorButton("##from", spec.A, ImGuiColorEditFlags.NoTooltip);
            if (spec.Mode == ColorMode.Gradient) {
                ImGui.SameLine();
                ImGui.ColorButton("##to", spec.B, ImGuiColorEditFlags.NoTooltip);
            }

            ImGui.SameLine();
            ImGui.TextDisabled("change it in the gauge's settings (/jge)");
        }

        if (texture && recolor == RecolorMode.HueShift) {
            changed |= ImGui.SliderFloat("Saturation", ref saturation, 0f, 2f, "%.2fx");
            changed |= ImGui.SliderFloat("Brightness", ref brightness, 0f, 2f, "%.2fx");
        }

        return changed;
    }

    /// <summary>Starts a fresh history when the design was replaced (opened, new, another gauge).</summary>
    private void TrackDesign()
    {
        if (ReferenceEquals(tracked, Design)) {
            return;
        }

        history.Clear();
        tracked = Design;
        committed = Design.Clone();
        pendingCommit = false;
    }

    private void Commit()
    {
        if (committed != null) {
            history.Record(committed);
        }

        committed = Design.Clone();
        pendingCommit = false;
    }

    private void Undo() => Step(undo: true);

    private void Redo() => Step(undo: false);

    private void Step(bool undo)
    {
        if (pendingCommit) {
            Commit();
        }

        var current = Design.Clone();
        if ((undo ? history.Undo(current) : history.Redo(current)) is not { } state) {
            return;
        }

        Gauge.Config.Design = state.Clone();
        tracked = Gauge.Config.Design;
        committed = state;
        selection = Resolve(selection) is null ? [] : selection;
        selectedAnimation = Math.Min(selectedAnimation, Design.Animations.Count - 1);
        selectedFrame = SelectedAnimation is { } a ? Math.Min(selectedFrame, a.Frames.Count - 1) : -1;
        renamingLayer = null;
        unsaved = true;
        libraryDirty = true;
        status = undo ? "Undone." : "Redone.";
    }

    /// <summary>Ctrl+Z undoes, Ctrl+Y or Ctrl+Shift+Z redoes, while the designer has focus and no text is being typed.</summary>
    private void HandleShortcuts()
    {
        var io = ImGui.GetIO();
        if (!io.KeyCtrl || io.WantTextInput || ImGui.IsAnyItemActive() ||
            !ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows)) {
            return;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.Z, false)) {
            if (io.KeyShift) {
                Redo();
            }
            else {
                Undo();
            }
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.Y, false)) {
            Redo();
        }
    }

    public override void OnClose() => SaveNow();

    private void SaveNow()
    {
        if (unsaved) {
            plugin.Configuration.Save();
            unsaved = false;
        }
    }

    private DesignLibrary Library
    {
        get
        {
            if (!libraries.TryGetValue(Gauge.Name, out var library)) {
                var folder = Path.Combine(Service.PluginInterface.ConfigDirectory.FullName, "designs", Gauge.Name);
                libraries[Gauge.Name] = library = new DesignLibrary(folder);
            }

            return library;
        }
    }

    private IReadOnlyList<string> SavedNames
    {
        get
        {
            if (savedNames is null) {
                try {
                    savedNames = Library.Names();
                }
                catch (Exception e) {
                    Service.Log.Error(e, "Listing saved designs failed");
                    savedNames = [];
                }
            }

            return savedNames;
        }
    }

    private bool IsSaved => SavedNames.Contains(Design.Name, StringComparer.OrdinalIgnoreCase);

    /// <summary>Saved designs: pick one to work on, save, save under a new name, delete.</summary>
    private void DrawLibrary()
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Design");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(280 * ImGuiHelpers.GlobalScale);
        var title = (IsSaved ? Design.Name : $"{Design.Name} (not saved)") + (libraryDirty ? " *" : string.Empty);
        using (var combo = ImRaii.Combo("##designs", title)) {
            if (combo) {
                if (ImGui.Selectable("New empty design")) {
                    RequestLoad(string.Empty);
                }

                ImGui.Separator();
                if (SavedNames.Count == 0) {
                    ImGui.TextDisabled("No saved designs yet: use Save as…");
                }

                foreach (var name in SavedNames) {
                    if (ImGui.Selectable(name, name.Equals(Design.Name, StringComparison.OrdinalIgnoreCase))) {
                        RequestLoad(name);
                    }
                }
            }
        }

        ImGui.SameLine();
        if (ImGui.Button("Save")) {
            if (IsSaved) {
                SaveAs(Design.Name);
            }
            else {
                OpenSaveAs();
            }
        }

        ImGui.SameLine();
        if (ImGui.Button("Save as…")) {
            OpenSaveAs();
        }

        ImGui.SameLine();
        using (ImRaii.Disabled(!IsSaved)) {
            if (ImGui.Button("Delete")) {
                openDelete = true;
            }
        }

        Widgets.HelpMarker("Designs are saved as files in the plugin's settings folder (designs/" + Gauge.Name +
                           "), apart from the settings, so they survive updates and switching versions. " +
                           "The design shown here is the one you work on; \"Use it for the live gauge\" draws it in game.");

        DrawLibraryPopups();
    }

    private void OpenSaveAs()
    {
        saveAsName = IsSaved ? Design.Name : string.Empty;
        openSaveAs = true;
    }

    private void DrawLibraryPopups()
    {
        // Opened here, at the same level as the popups, so their IDs match.
        if (openSaveAs) {
            ImGui.OpenPopup("Save design as###jge-save-as");
            openSaveAs = false;
        }

        if (openDiscard) {
            ImGui.OpenPopup("Unsaved changes###jge-discard");
            openDiscard = false;
        }

        if (openDelete) {
            ImGui.OpenPopup("Delete design###jge-delete");
            openDelete = false;
        }

        if (ImGui.BeginPopupModal("Save design as###jge-save-as", ImGuiWindowFlags.AlwaysAutoResize)) {
            ImGui.TextUnformatted("Name:");
            ImGui.SetNextItemWidth(300 * ImGuiHelpers.GlobalScale);
            if (ImGui.IsWindowAppearing()) {
                ImGui.SetKeyboardFocusHere();
            }

            var enter = ImGui.InputText("##save-as-name", ref saveAsName, DesignLibrary.MaxNameLength, ImGuiInputTextFlags.EnterReturnsTrue);
            var clean = DesignLibrary.CleanName(saveAsName);
            if (clean.Length > 0 && SavedNames.Contains(clean, StringComparer.OrdinalIgnoreCase)) {
                ImGui.TextColored(new Vector4(1f, 0.75f, 0.35f, 1f), $"Replaces the saved design \"{clean}\".");
            }

            using (ImRaii.Disabled(clean.Length == 0)) {
                if (ImGui.Button("Save") || (enter && clean.Length > 0)) {
                    SaveAs(clean);
                    ImGui.CloseCurrentPopup();
                }
            }

            ImGui.SameLine();
            if (ImGui.Button("Cancel")) {
                pendingLoad = null;
                ImGui.CloseCurrentPopup();
            }

            ImGui.EndPopup();
        }

        if (ImGui.BeginPopupModal("Unsaved changes###jge-discard", ImGuiWindowFlags.AlwaysAutoResize)) {
            ImGui.TextUnformatted($"\"{Design.Name}\" has changes that are not saved.");
            if (IsSaved && ImGui.Button("Save them, then switch")) {
                SaveAs(Design.Name);
                Load(pendingLoad);
                ImGui.CloseCurrentPopup();
            }

            if (IsSaved) {
                ImGui.SameLine();
            }

            if (ImGui.Button("Discard them")) {
                Load(pendingLoad);
                ImGui.CloseCurrentPopup();
            }

            ImGui.SameLine();
            if (ImGui.Button("Cancel")) {
                pendingLoad = null;
                ImGui.CloseCurrentPopup();
            }

            ImGui.EndPopup();
        }

        if (ImGui.BeginPopupModal("Delete design###jge-delete", ImGuiWindowFlags.AlwaysAutoResize)) {
            ImGui.TextUnformatted($"Delete the saved design \"{Design.Name}\"? Its file is removed.");
            ImGui.TextDisabled("The design stays open here until you switch, so it can still be saved again.");
            if (ImGui.Button("Delete")) {
                try {
                    Library.Delete(Design.Name);
                    status = $"Deleted \"{Design.Name}\".";
                }
                catch (Exception e) {
                    status = $"Could not delete it: {e.Message}";
                }

                savedNames = null;
                libraryDirty = true;
                ImGui.CloseCurrentPopup();
            }

            ImGui.SameLine();
            if (ImGui.Button("Cancel")) {
                ImGui.CloseCurrentPopup();
            }

            ImGui.EndPopup();
        }
    }

    /// <summary>Switches to a saved design ("" for a new empty one), asking first if there are unsaved changes.</summary>
    private void RequestLoad(string name)
    {
        if (libraryDirty && Design.Layers.Count > 0) {
            pendingLoad = name;
            openDiscard = true;
            return;
        }

        Load(name);
    }

    private void Load(string? name)
    {
        pendingLoad = null;
        if (name is null) {
            return;
        }

        GaugeDesign? design;
        if (name.Length == 0) {
            design = new GaugeDesign { Name = "New design" };
        }
        else {
            try {
                design = Library.Load(name);
            }
            catch (Exception e) {
                status = $"Could not open \"{name}\": {e.Message}";
                return;
            }

            if (design is null) {
                status = $"\"{name}\" is not a design file.";
                return;
            }
        }

        Gauge.Config.Design = design;
        selection = [];
        libraryDirty = false;
        status = name.Length == 0 ? "New design." : $"Opened \"{name}\".";
        unsaved = true;
    }

    private void SaveAs(string name)
    {
        try {
            if (Library.Save(name, Design) is { } saved) {
                Design.Name = saved;
                libraryDirty = false;
                savedNames = null;
                status = $"Saved \"{saved}\".";
                unsaved = true;
            }
        }
        catch (Exception e) {
            status = $"Could not save: {e.Message}";
        }
    }

    private void DrawToolbar()
    {
        var config = Gauge.Config;
        using (ImRaii.Disabled(history.UndoCount == 0 && !pendingCommit)) {
            if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Undo, $"Undo ({history.UndoCount + (pendingCommit ? 1 : 0)})")) {
                Undo();
            }
        }

        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) {
            ImGui.SetTooltip($"Ctrl+Z. Up to the last {MaxUndo} changes; opening another design starts afresh.");
        }

        ImGui.SameLine();
        using (ImRaii.Disabled(history.RedoCount == 0)) {
            if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Redo, $"Redo ({history.RedoCount})")) {
                Redo();
            }
        }

        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) {
            ImGui.SetTooltip("Ctrl+Y or Ctrl+Shift+Z.");
        }

        ImGui.SameLine();
        ImGui.TextUnformatted($"{Gauge.Name} design");
        ImGui.SameLine();
        if (ImGui.Checkbox("Use it for the live gauge", ref config.UseDesign)) {
            gauges.RequestRead();
            Changed();
        }

        Widgets.HelpMarker("Draws this design in place of the gauge's own art, in game, at the gauge's position and " +
                           "size. The cross on the canvas is the point placed there.");

        ImGui.SameLine();
        ImGui.SetNextItemWidth(260 * ImGuiHelpers.GlobalScale);
        var states = Gauge.PreviewStates;
        var current = previewState switch
        {
            -1 => "The game now",
            -2 => "Cycle through all states",
            _ => states[Math.Clamp(previewState, 0, states.Count - 1)],
        };
        using (var combo = ImRaii.Combo("Show", current)) {
            if (combo) {
                if (ImGui.Selectable("The game now", previewState == -1)) {
                    previewState = -1;
                }

                if (ImGui.Selectable("Cycle through all states", previewState == -2)) {
                    previewState = -2;
                }

                for (var i = 0; i < states.Count; i++) {
                    if (ImGui.Selectable(states[i], previewState == i)) {
                        previewState = i;
                    }
                }
            }
        }

        ImGui.SameLine();
        ImGui.Checkbox("Show every layer", ref showAll);
        Widgets.HelpMarker("Ignores each layer's \"Show when\", to place layers that are only shown in some states.");

        ImGui.SetNextItemWidth(140 * ImGuiHelpers.GlobalScale);
        ImGui.SliderFloat("Zoom", ref zoom, 0.25f, 6f, "%.2fx");
        ImGui.SameLine();
        if (ImGui.SmallButton("Centre view")) {
            pan = Vector2.Zero;
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(150 * ImGuiHelpers.GlobalScale);
        ImGui.Combo("Background", ref background, BackgroundNames, BackgroundNames.Length);

        ImGui.SameLine();
        if (ImGui.Button("Copy design")) {
            ImGui.SetClipboardText(Design.ToJson());
            status = "Design copied: paste it into a message.";
        }

        ImGui.SameLine();
        if (ImGui.Button("Paste design")) {
            if (GaugeDesign.FromJson(ImGui.GetClipboardText()) is { } pasted) {
                if (pendingCommit) {
                    Commit();
                }

                history.Record(committed ?? Design.Clone());
                config.Design = pasted;
                tracked = pasted;
                committed = pasted.Clone();
                selection = [];
                status = $"Pasted \"{pasted.Name}\" ({pasted.Layers.Count} layers).";
                Changed();
            }
            else {
                status = "The clipboard does not hold a design.";
            }
        }

        ImGui.SameLine();
        if (ImGui.Button("Open texture explorer")) {
            plugin.OpenTextures();
        }

        if (status is not null) {
            ImGui.SameLine();
            ImGui.TextDisabled(status);
        }
    }

    private void DrawLayerList()
    {
        ImGui.TextUnformatted("Layers (front at the top)");
        ImGui.TextDisabled("double-click a name to rename it");
        if (ImGui.SmallButton("Add text")) {
            InsertNew(new DesignLayer { Name = "Value", Kind = LayerKind.Text });
        }

        ImGui.SameLine();
        if (ImGui.SmallButton("Add animation")) {
            ImGui.OpenPopup("##add-animation");
        }

        using (var popup = ImRaii.Popup("##add-animation")) {
            if (popup) {
                if (Design.Animations.Count == 0) {
                    ImGui.TextDisabled("No animations yet: make one in the Animations tab.");
                }

                foreach (var animation in Design.Animations) {
                    if (ImGui.Selectable(animation.Label())) {
                        InsertNew(new DesignLayer { Name = animation.Name, Kind = LayerKind.Animation, Animation = animation.Id });
                    }
                }
            }
        }

        ImGui.SameLine();
        if (ImGui.SmallButton("Add group")) {
            InsertNew(new DesignLayer { Name = "Group", Kind = LayerKind.Group });
        }

        ImGui.SameLine();
        if (ImGui.SmallButton("Add shape")) {
            ImGui.OpenPopup("##add-shape");
        }

        using (var popup = ImRaii.Popup("##add-shape")) {
            if (popup) {
                ImGui.TextDisabled("A glow along a shape's edge:");
                foreach (var (kind, name) in ShapeKinds) {
                    if (ImGui.Selectable(name)) {
                        InsertNew(NewShape(kind, name));
                    }
                }
            }
        }

        ImGui.TextDisabled("parts: Add to design in the explorer");
        ImGui.Separator();

        // The rows scroll on their own; the controls below stay where they are.
        using (var rows = ImRaii.Child("##layer-rows", new Vector2(0, -ControlsHeight(4)), false)) {
            if (rows) {
                DrawLayerRows(Design.Layers, [], 0);
            }
        }

        DrawLayerControls();
    }

    /// <summary>Room for <paramref name="rows"/> rows of buttons under a separator.</summary>
    private static float ControlsHeight(int rows) =>
        ImGui.GetFrameHeightWithSpacing() * rows + ImGui.GetStyle().ItemSpacing.Y * 2f + 1f;

    private void DrawLayerRows(List<DesignLayer> layers, int[] parentPath, int depth)
    {
        var indent = 18f * ImGuiHelpers.GlobalScale;
        for (var i = layers.Count - 1; i >= 0; i--) {
            var layer = layers[i];
            int[] path = [.. parentPath, i];
            using var id = ImRaii.PushId(i);
            if (depth > 0) {
                ImGui.Indent(indent * depth);
            }

            if (ImGui.Checkbox("##visible", ref layer.Visible)) {
                Changed();
            }

            if (ImGui.IsItemHovered()) {
                ImGui.SetTooltip(layer.Kind == LayerKind.Group ? "Shown (with all its layers)" : "Shown");
            }

            ImGui.SameLine();
            var lockColour = layer.Locked ? new Vector4(1f, 0.8f, 0.3f, 1f) : (Vector4?)null;
            if (ImGuiComponents.IconButton(layer.Locked ? FontAwesomeIcon.Lock : FontAwesomeIcon.LockOpen, lockColour)) {
                layer.Locked = !layer.Locked;
                Changed();
            }

            if (ImGui.IsItemHovered()) {
                ImGui.SetTooltip(layer.Locked
                    ? "Locked: can't be picked or moved on the canvas, so the layers under it can. Click to unlock."
                    : layer.Kind == LayerKind.Group
                        ? "Lock it: none of its layers can be picked or moved on the canvas."
                        : "Lock it: it can't be picked or moved on the canvas.");
            }

            if (layer.Kind == LayerKind.Group) {
                ImGui.SameLine();
                if (ImGuiComponents.IconButton(layer.Collapsed ? FontAwesomeIcon.CaretRight : FontAwesomeIcon.CaretDown)) {
                    layer.Collapsed = !layer.Collapsed;
                    unsaved = true;
                }
            }

            ImGui.SameLine();
            if (ReferenceEquals(renamingLayer, layer)) {
                ImGui.SetNextItemWidth(-1);
                if (focusRename) {
                    ImGui.SetKeyboardFocusHere();
                    focusRename = false;
                }

                if (ImGui.InputText("##rename", ref layer.Name, 80, ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll) ||
                    ImGui.IsItemDeactivated()) {
                    renamingLayer = null;
                    Changed();
                }
            }
            else {
                var label = layer.Kind switch
                {
                    LayerKind.Group => $"{layer.Name}  (group, {layer.Children.Count})",
                    LayerKind.Text => $"{layer.Name}  (text)",
                    LayerKind.Animation => $"{layer.Name}  (animation #{layer.Animation})",
                    LayerKind.Shape => $"{layer.Name}  (shape)",
                    _ => $"{layer.Name}  ({layer.PartLabel()})",
                };
                if (layer.Mask.Active) {
                    label += "  [mask]";
                }

                if (ImGui.Selectable(label, path.AsSpan().SequenceEqual(selection), ImGuiSelectableFlags.AllowDoubleClick)) {
                    Select(path, scroll: false);
                    if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) {
                        renamingLayer = layer;
                        focusRename = true;
                    }
                }

                // A layer picked on the canvas, added or moved is scrolled into view.
                if (scrollToSelected && path.AsSpan().SequenceEqual(selection)) {
                    ImGui.SetScrollHereY();
                    scrollToSelected = false;
                }
            }

            if (depth > 0) {
                ImGui.Unindent(indent * depth);
            }

            if (layer.Kind == LayerKind.Group && !layer.Collapsed) {
                DrawLayerRows(layer.Children, path, depth + 1);
            }
        }
    }

    private void DrawLayerControls()
    {
        ImGui.Separator();
        var slot = SelectedSlot;
        using var disabled = ImRaii.Disabled(slot is null);
        if (slot is not { } s) {
            ImGui.Button("Forward");
            ImGui.SameLine();
            ImGui.Button("Back");
            ImGui.Button("To front");
            ImGui.SameLine();
            ImGui.Button("To back");
            ImGui.Button("Duplicate");
            ImGui.SameLine();
            ImGui.Button("Delete");
            ImGui.Button("Into group");
            ImGui.SameLine();
            ImGui.Button("Out of group");
            return;
        }

        var list = s.List;
        var i = s.Index;
        if (ImGui.Button("Forward") && i < list.Count - 1) {
            (list[i], list[i + 1]) = (list[i + 1], list[i]);
            Select(s.Path[..^1].Append(i + 1).ToArray());
            Changed();
        }

        ImGui.SameLine();
        if (ImGui.Button("Back") && i > 0) {
            (list[i], list[i - 1]) = (list[i - 1], list[i]);
            Select(s.Path[..^1].Append(i - 1).ToArray());
            Changed();
        }

        if (ImGui.Button("To front")) {
            list.RemoveAt(i);
            list.Add(s.Layer);
            Select(FindPath(s.Layer));
            Changed();
        }

        ImGui.SameLine();
        if (ImGui.Button("To back")) {
            list.RemoveAt(i);
            list.Insert(0, s.Layer);
            Select(FindPath(s.Layer));
            Changed();
        }

        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled) && s.Path.Length > 1) {
            ImGui.SetTooltip("Within its group.");
        }

        if (ImGui.Button("Duplicate")) {
            var copy = s.Layer.Clone();
            copy.Name += " copy";
            copy.Position += new Vector2(8, 8);
            list.Insert(i + 1, copy);
            Select(FindPath(copy));
            Changed();
        }

        ImGui.SameLine();
        if (ImGui.Button("Delete")) {
            list.RemoveAt(i);
            Select(list.Count == 0 ? s.Path[..^1] : s.Path[..^1].Append(Math.Min(i, list.Count - 1)).ToArray());
            Changed();
        }

        if (ImGui.IsItemHovered() && s.Layer.Kind == LayerKind.Group) {
            ImGui.SetTooltip("Deletes the group with all its layers (Undo brings them back).");
        }

        if (ImGui.Button("Into group")) {
            ImGui.OpenPopup("##into-group");
        }

        if (ImGui.IsItemHovered()) {
            ImGui.SetTooltip("Moves it into a group, keeping it where it is on screen: on top of the group's layers if it " +
                             "was above the group, at the bottom if it was below.");
        }

        using (var popup = ImRaii.Popup("##into-group")) {
            if (popup) {
                if (!Design.AllLayers().Any(l => l.Kind == LayerKind.Group)) {
                    ImGui.TextDisabled("No groups yet: use Add group.");
                }

                DrawGroupTargets(s, Design.Layers, [], Placement.Identity);
            }
        }

        ImGui.SameLine();
        using (ImRaii.Disabled(s.Path.Length < 2)) {
            if (ImGui.Button("Out of group") && s.Path.Length >= 2 && Resolve(s.Path[..^1]) is { } group) {
                // Just above its group, in the group's own list, where it is on screen now.
                var world = s.Parent.Then(s.Layer.Placement());
                list.RemoveAt(i);
                SetPlacement(s.Layer, group.Parent.Relative(world));
                group.List.Insert(group.Index + 1, s.Layer);
                Select(FindPath(s.Layer));
                Changed();
            }
        }
    }

    /// <summary>
    /// The groups the selected layer can move into (not itself, nor one inside it, nor too deep). Returns true once it
    /// has moved, so nothing more is drawn from the lists as they were.
    /// </summary>
    private bool DrawGroupTargets(LayerSlot moving, List<DesignLayer> layers, int[] prefix, Placement parent)
    {
        for (var i = layers.Count - 1; i >= 0; i--) {
            var group = layers[i];
            if (group.Kind != LayerKind.Group || ReferenceEquals(group, moving.Layer)) {
                continue;
            }

            int[] path = [.. prefix, i];
            var placement = parent.Then(group.Placement());
            var fits = path.Length + 1 + Height(moving.Layer) <= DesignLayer.MaxDepth;
            var already = moving.Path.Length == path.Length + 1 && moving.Path.AsSpan()[..^1].SequenceEqual(path);
            using (ImRaii.Disabled(!fits || already)) {
                if (ImGui.Selectable($"{new string(' ', prefix.Length * 3)}{group.Name}##g{string.Join('.', path)}")) {
                    // On top if it was above the group, at the bottom if below (worked out before it is removed).
                    var index = LayerTree.IndexForMoveInto(moving.Path, path, group.Children.Count);
                    var world = moving.Parent.Then(moving.Layer.Placement());
                    moving.List.RemoveAt(moving.Index);
                    SetPlacement(moving.Layer, placement.Relative(world));
                    group.Children.Insert(Math.Min(index, group.Children.Count), moving.Layer);
                    group.Collapsed = false;
                    Select(FindPath(moving.Layer));
                    Changed();
                    ImGui.CloseCurrentPopup();
                    return true;
                }
            }

            if (DrawGroupTargets(moving, group.Children, path, placement)) {
                return true;
            }
        }

        return false;
    }

    private void DrawCanvas()
    {
        var drawList = ImGui.GetWindowDrawList();
        var min = ImGui.GetCursorScreenPos();
        var size = Vector2.Max(ImGui.GetContentRegionAvail(), new Vector2(50, 50));
        var max = min + size;
        if (Backgrounds[background] != 0) {
            drawList.AddRectFilled(min, max, Backgrounds[background]);
        }

        var origin = min + size / 2f + pan;
        drawList.AddLine(origin - new Vector2(10, 0), origin + new Vector2(10, 0), 0x80FFFFFFu);
        drawList.AddLine(origin - new Vector2(0, 10), origin + new Vector2(0, 10), 0x80FFFFFFu);

        var state = PreviewState();

        drawList.PushClipRect(min, max, true);
        DesignRenderer.Draw(drawList, Design, origin, zoom, state, gauges.Textures, gauges.Text, ImGui.GetTime(), showAll);
        if (SelectedSlot is { } shown && DesignRenderer.LayerQuad(Design, shown.Layer, shown.Parent, gauges.Textures, state) is { } quad) {
            var q = quad.Transform(origin, zoom);
            var colour = shown.Layer.Locked ? 0xA0A0A0A0u : shown.Layer.Kind == LayerKind.Group ? 0xFF60FF90u : 0xFF40D0FFu;
            drawList.AddQuad(q.TL, q.TR, q.BR, q.BL, colour, 1.5f);
        }

        // The selected layer's mask, dashed.
        if (SelectedSlot is { Layer.Mask.Active: true } masked) {
            var at = DesignRenderer.Place(Design, masked.Layer, masked.Parent, gauges.Textures, state);
            var outline = DesignRenderer.MaskOutline(masked.Layer.Mask, at);
            var mask = masked.Layer.Mask.Mode == MaskMode.KeepInside ? 0xFFFF60E0u : 0xFF60A0FFu;
            for (var i = 0; i < outline.Length; i++) {
                Widgets.DashedLine(drawList, origin + outline[i] * zoom, origin + outline[(i + 1) % outline.Length] * zoom, mask, 1.5f);
            }
        }

        drawList.PopClipRect();

        // Interaction: click to select, drag to move, right or middle drag to pan, arrow keys to nudge.
        ImGui.InvisibleButton("##canvas-hit", size,
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight | ImGuiButtonFlags.MouseButtonMiddle);
        var hovered = ImGui.IsItemHovered();
        var units = (ImGui.GetMousePos() - origin) / zoom;
        if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left)) {
            // A selected group is dragged as a whole from anywhere inside its outline; otherwise the layer under the
            // mouse is picked, inside groups too.
            if (SelectedSlot is { Layer: { Kind: LayerKind.Group, Locked: false } } group &&
                DesignRenderer.LayerQuad(Design, group.Layer, group.Parent, gauges.Textures, state) is { } outline &&
                outline.Contains(units)) {
                dragging = true;
            }
            else {
                var hit = DesignRenderer.HitTest(Design, gauges.Textures, units, state);
                if (hit is not null) {
                    Select(hit);
                }

                dragging = hit is not null;
            }
        }

        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left)) {
            if (dragging) {
                Changed();
            }

            dragging = false;
        }

        if (dragging && SelectedSlot is { } moving && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 0f)) {
            // The mouse moves in screen units; the layer moves in its group's own frame.
            var before = units - ImGui.GetIO().MouseDelta / zoom;
            moving.Layer.Position += moving.Parent.ToLocal(units) - moving.Parent.ToLocal(before);
        }

        if (ImGui.IsItemActive() && (ImGui.IsMouseDragging(ImGuiMouseButton.Right, 0f) || ImGui.IsMouseDragging(ImGuiMouseButton.Middle, 0f))) {
            pan += ImGui.GetIO().MouseDelta;
        }

        if (hovered && ImGui.GetIO().MouseWheel != 0f) {
            zoom = Math.Clamp(zoom * (ImGui.GetIO().MouseWheel > 0 ? 1.1f : 1f / 1.1f), 0.25f, 6f);
        }

        if (hovered && SelectedSlot is { Layer.Locked: false } nudgedSlot) {
            var nudged = nudgedSlot.Layer;
            var step = ImGui.GetIO().KeyShift ? 10f : 1f;
            var move = Vector2.Zero;
            move.X += ImGui.IsKeyPressed(ImGuiKey.RightArrow) ? step : 0f;
            move.X -= ImGui.IsKeyPressed(ImGuiKey.LeftArrow) ? step : 0f;
            move.Y += ImGui.IsKeyPressed(ImGuiKey.DownArrow) ? step : 0f;
            move.Y -= ImGui.IsKeyPressed(ImGuiKey.UpArrow) ? step : 0f;
            if (move != Vector2.Zero) {
                nudged.Position += nudgedSlot.Parent.ToLocal(nudgedSlot.Parent.Centre + move) -
                                   nudgedSlot.Parent.ToLocal(nudgedSlot.Parent.Centre);
                Changed();
            }
        }

        ImGui.SetCursorScreenPos(min + new Vector2(6, 4));
        ImGui.TextDisabled($"({units.X:0}, {units.Y:0})  drag: move  right-drag: pan  wheel: zoom  arrows: nudge (Shift ×10)");
    }

    /// <summary>The state the canvas shows: the game now, a made-up state, or each in turn.</summary>
    private IDesignState PreviewState() => Gauge.DesignState(previewState switch
    {
        -1 => null,
        -2 => (int)(ImGui.GetTime() / 2.0) % Math.Max(1, Gauge.PreviewStates.Count),
        _ => previewState,
    });

    private void DrawProperties()
    {
        if (Selected is not { } layer) {
            ImGui.TextWrapped("Select a layer in the list or on the canvas. Add parts with \"Add to design\" in the " +
                              "texture explorer.");
            return;
        }

        var changed = false;
        changed |= ImGui.InputText("Name", ref layer.Name, 80);
        Widgets.HelpMarker("Also: double-click a layer in the list to rename it there.");

        if (layer.Kind == LayerKind.Part) {
            ImGui.TextDisabled($"{layer.Uld}  part {layer.PartLabel()}");
            changed |= ImGui.Checkbox("High resolution", ref layer.HiRes);
        }
        else if (layer.Kind == LayerKind.Group) {
            ImGui.TextDisabled($"Group of {layer.Children.Count} layers: they move, show, hide and lock with it.");
        }
        else if (layer.Kind == LayerKind.Animation) {
            var current = Design.AnimationById(layer.Animation);
            using (var combo = ImRaii.Combo("Animation", current?.Label() ?? $"#{layer.Animation} (missing)")) {
                if (combo) {
                    foreach (var animation in Design.Animations) {
                        if (ImGui.Selectable(animation.Label(), animation.Id == layer.Animation)) {
                            layer.Animation = animation.Id;
                            changed = true;
                        }
                    }
                }
            }

            ImGui.TextDisabled("Its look is set in the Animations tab.");
        }
        else if (layer.Kind == LayerKind.Shape) {
            ImGui.TextDisabled("A glow along a shape's edge (no fill).");
        }

        Widgets.SectionHeader("Place");
        changed |= ImGui.Checkbox("Locked", ref layer.Locked);
        Widgets.HelpMarker("A locked layer can't be picked or moved on the canvas (clicks go to the layers under it), " +
                           "and its place can't be changed here until it is unlocked.");
        // Released right after the place settings, so the rest stays editable on a locked layer.
        var locked = ImRaii.Disabled(layer.Locked);
        changed |= Widgets.EnumCombo("Follow", ref layer.Follow, Follows);
        if (layer.Follow == LayerFollow.FillEdge) {
            Widgets.HelpMarker("Its centre sits on the middle of that layer's fill line (the top edge of what its fill " +
                               "level leaves), moving as the level does; it isn't cut off itself. Position becomes an " +
                               "offset from that point.");
            var target = Design.LayerById(layer.FollowLayer);
            using (var combo = ImRaii.Combo("Layer to follow", target?.Name ?? "(pick a layer)")) {
                if (combo) {
                    foreach (var candidate in Design.AllLayers()) {
                        if (candidate.Kind != LayerKind.Part || ReferenceEquals(candidate, layer)) {
                            continue;
                        }

                        var note = candidate.Fill == FillSource.None ? "  (no fill level)" : string.Empty;
                        if (ImGui.Selectable($"{candidate.Name}  ({candidate.PartLabel()}){note}##follow{candidate.Id}",
                                candidate.Id == layer.FollowLayer)) {
                            layer.FollowLayer = candidate.Id;
                            changed = true;
                        }
                    }
                }
            }

            if (target is { Fill: FillSource.None }) {
                ImGui.TextColored(new Vector4(1f, 0.75f, 0.35f, 1f), "That layer has no fill level: it follows its top edge.");
            }
        }

        changed |= ImGui.DragFloat2(layer.Follow == LayerFollow.FillEdge ? "Offset" : "Position", ref layer.Position, 0.5f,
            -5000f, 5000f, "%.1f");

        // Scale, rotation and flips keep the middle of what it draws where it is (a group's layers, an animation's frames).
        var turn = BeginTurn(layer);
        changed |= ImGui.SliderFloat("Scale", ref layer.Scale, DesignLayer.MinScale, 4f, "%.2fx");
        if (layer.Kind is LayerKind.Part or LayerKind.Animation or LayerKind.Group or LayerKind.Shape) {
            changed |= ImGui.SliderFloat("Rotation", ref layer.Rotation, -180f, 180f, "%.0f°");
            if (layer.Kind is LayerKind.Group or LayerKind.Animation) {
                Widgets.HelpMarker(layer.Kind == LayerKind.Group
                    ? "Turns, scales and flips around the middle of its layers, so it stays in place."
                    : "Turns, scales and flips around the middle of its frames, so it stays in place.");
            }

            changed |= ImGui.Checkbox("Flip left-right", ref layer.FlipX);
            ImGui.SameLine();
            changed |= ImGui.Checkbox("Flip up-down", ref layer.FlipY);
        }
        else {
            changed |= Widgets.EnumCombo("Shows", ref layer.Text, TextSources);
            changed |= ImGui.SliderFloat("Text height", ref layer.TextSize, 6f, 80f, "%.0f");
        }

        EndTurn(layer, turn);
        locked.Dispose();

        if (layer.Kind == LayerKind.Shape) {
            Widgets.SectionHeader("Shape");
            changed |= DrawShapeSettings("Shape", ref layer.Shape, ref layer.ShapeSize, ref layer.Slant);

            Widgets.SectionHeader("Glow");
            changed |= Widgets.EnumCombo("Goes", ref layer.Glow, GlowDirections);
            changed |= ImGui.SliderFloat("Width", ref layer.GlowWidth, 0f, 100f, "%.1f");
            Widgets.HelpMarker("How far it reaches from the edge. Inward it stops before the middle of the shape.");
            var peak = layer.GlowPeak * 100f;
            if (ImGui.SliderFloat("Brightest at", ref peak, 0f, 100f, "%.0f%% of the width")) {
                layer.GlowPeak = peak / 100f;
                changed = true;
            }

            Widgets.HelpMarker("0% is brightest at the shape's edge, fading away from it; higher moves the brightest " +
                               "line out into the glow (it fades both ways from there).");
        }

        Widgets.SectionHeader("When");
        changed |= Widgets.EnumCombo("Show when", ref layer.ShowWhen, Conditions);
        if (layer.Kind == LayerKind.Group) {
            Widgets.HelpMarker("Its layers show only while this holds, and each still needs its own \"Show when\" too.");
        }
        else if (SelectedSlot is { Path.Length: > 1 }) {
            Widgets.HelpMarker("It is in a group: its group's \"Show when\" has to hold as well.");
        }
        if (layer.ShowWhen is LayerCondition.TributeSlot or LayerCondition.TributeLit or LayerCondition.CoilSlot or LayerCondition.CoilLit) {
            changed |= ImGui.SliderInt("N", ref layer.Index, 1, 5);
        }

        if (layer.ShowWhen is LayerCondition.OfferingBelow or LayerCondition.OfferingAtLeast) {
            changed |= ImGui.SliderInt("Value", ref layer.Threshold, 0, 100);
            Widgets.HelpMarker("50 is enough to Reawaken: e.g. one background below 50 and another at or above it.");
        }

        if (layer.Kind is LayerKind.Part or LayerKind.Animation) {
            changed |= Widgets.EnumCombo("Fill level", ref layer.Fill, FillSources);
        }

        if (layer.Kind is LayerKind.Part or LayerKind.Animation or LayerKind.Shape) {
            changed |= Widgets.EnumCombo("Pulse with", ref layer.Pulse, PulseSources);
            Widgets.HelpMarker("Always pulses on the timing below. The glows follow the timing (and the Pulse switch) " +
                               "of that glow in the gauge's settings.");
            if (layer.Pulse != PulseSource.None) {
                changed |= Widgets.EnumCombo("Pulse mode", ref layer.PulseMode, PulseModes);
            }

            if (layer.Pulse == PulseSource.Always) {
                changed |= ImGui.SliderFloat("Seconds per pulse", ref layer.PulsePeriod, GlowStyle.MinPeriod, GlowStyle.MaxPeriod, "%.1f s");
                if (layer.PulseMode == PulseMode.Explode) {
                    changed |= ImGui.SliderFloat("Grows by", ref layer.PulseGap, 0f, GlowStyle.MaxGap, "%.0f px");
                }
            }
        }

        if (layer.Kind is LayerKind.Part or LayerKind.Shape) {
            Widgets.SectionHeader("Look");
            changed |= DrawLook(ref layer.Opacity, ref layer.Intensity, ref layer.Additive, ref layer.Recolor,
                ref layer.Colour, ref layer.CustomColour, ref layer.Saturation, ref layer.Brightness,
                texture: layer.Kind == LayerKind.Part);
        }

        if (layer.Kind != LayerKind.Text) {
            changed |= DrawMask(layer);
        }

        if (changed) {
            Changed();
        }
    }

    /// <summary>A layer's place before its scale, rotation or flips are edited, and the point to keep still.</summary>
    private readonly record struct Turn(Placement Parent, Placement Before, Vector2 Pivot, float Scale, float Rotation,
        bool FlipX, bool FlipY);

    /// <summary>
    /// Notes where the middle of what a layer draws is before its scale, rotation or flips are edited, for
    /// <see cref="EndTurn"/>; null if that is its own centre already (a part, a shape) or nothing resolves yet.
    /// </summary>
    private Turn? BeginTurn(DesignLayer layer)
    {
        if (SelectedSlot is not { } slot || !ReferenceEquals(slot.Layer, layer) ||
            DesignRenderer.OwnBounds(Design, layer, gauges.Textures) is not { } box) {
            return null;
        }

        var pivot = new Vector2(box.X + box.W / 2f, box.Y + box.H / 2f);
        return pivot.LengthSquared() < 1e-6f
            ? null
            : new Turn(slot.Parent, DesignRenderer.Place(Design, layer, slot.Parent, gauges.Textures, null), pivot,
                layer.Scale, layer.Rotation, layer.FlipX, layer.FlipY);
    }

    /// <summary>After an edit to a layer's scale, rotation or flips, moves it so the middle noted by <see cref="BeginTurn"/> stays put.</summary>
    private void EndTurn(DesignLayer layer, Turn? turn)
    {
        if (turn is not { } t ||
            (layer.Scale == t.Scale && layer.Rotation == t.Rotation && layer.FlipX == t.FlipX && layer.FlipY == t.FlipY)) {
            return;
        }

        // As Sanitize will have it, so the middle is kept still for the scale that stays.
        layer.Scale = Math.Clamp(layer.Scale, DesignLayer.MinScale, DesignLayer.MaxScale);
        var after = DesignRenderer.Place(Design, layer, t.Parent, gauges.Textures, null);
        layer.Position += LayerGeometry.KeepInPlace(t.Parent, t.Before, after, t.Pivot);
    }

    /// <summary>A new shape layer with a size that suits the shape.</summary>
    private static DesignLayer NewShape(ShapeKind kind, string name) => new()
    {
        Name = name.Split(' ')[0],
        Kind = LayerKind.Shape,
        Shape = kind,
        ShapeSize = kind switch
        {
            ShapeKind.Square or ShapeKind.Circle => new Vector2(60f, 60f),
            ShapeKind.Rhombus => new Vector2(60f, 80f),
            _ => new Vector2(80f, 40f),
        },
        Additive = true,
    };

    /// <summary>Which shape, its size (one for a square) and a parallelogram's slant.</summary>
    private static bool DrawShapeSettings(string label, ref ShapeKind kind, ref Vector2 size, ref float slant)
    {
        var changed = Widgets.EnumCombo(label, ref kind, ShapeKinds);
        if (kind == ShapeKind.Square) {
            changed |= ImGui.DragFloat("Size", ref size.X, 0.5f, 1f, DesignLayer.MaxShapeSize, "%.1f");
        }
        else {
            changed |= ImGui.DragFloat2("Width, height", ref size, 0.5f, 1f, DesignLayer.MaxShapeSize, "%.1f");
        }

        if (kind == ShapeKind.Parallelogram) {
            changed |= ImGui.SliderFloat("Slant", ref slant, -DesignLayer.MaxSlant, DesignLayer.MaxSlant, "%.0f°");
        }

        return changed;
    }

    /// <summary>The mask settings of a layer or group.</summary>
    private bool DrawMask(DesignLayer layer)
    {
        Widgets.SectionHeader("Mask");
        var mask = layer.Mask;
        var changed = Widgets.EnumCombo("Mask", ref mask.Mode, MaskModes);
        Widgets.HelpMarker(layer.Kind == LayerKind.Group
            ? "Limits what all its layers draw to the inside or the outside of a shape, together with each layer's own " +
              "mask. Text isn't masked."
            : "Limits what it draws to the inside or the outside of a shape. A group's mask cuts it too.");
        if (!mask.Active) {
            return changed;
        }

        ImGui.TextDisabled("It moves, scales, turns and flips with the layer (dashed on the canvas).");
        using (ImRaii.PushId("mask")) {
            changed |= DrawShapeSettings("Mask shape", ref mask.Shape, ref mask.Size, ref mask.Slant);
            changed |= ImGui.DragFloat2("Mask offset", ref mask.Offset, 0.5f, -5000f, 5000f, "%.1f");
            changed |= ImGui.SliderFloat("Mask rotation", ref mask.Rotation, -180f, 180f, "%.0f°");
            if (ImGui.SmallButton("Fit to the layer") && DesignRenderer.OwnBounds(Design, layer, gauges.Textures) is { } box) {
                mask.Size = new Vector2(box.W, box.H);
                mask.Offset = new Vector2(box.X + box.W / 2f, box.Y + box.H / 2f);
                mask.Rotation = 0f;
                if (mask.Shape == ShapeKind.Square) {
                    mask.Shape = ShapeKind.Rectangle;
                }

                changed = true;
            }

            Widgets.HelpMarker("Sizes the mask to the box around what the layer draws, unturned.");
        }

        return changed;
    }

    private void Changed()
    {
        Design.Sanitize();
        unsaved = true;
        libraryDirty = true;
        pendingCommit = true;
    }
}
#endif
