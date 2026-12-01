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

    private static readonly (TextSource, string)[] TextSources =
    [
        (TextSource.SerpentOffering, "Serpent Offering value"),
        (TextSource.ReawakenTimer, "Reawaken timer"),
    ];

    private readonly Plugin plugin;
    private readonly GaugeManager gauges;

    private int selected = -1;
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
    private int renaming = -1;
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

    /// <summary>Adds a game texture part as the new front layer, and selects it.</summary>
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
        if (Design.Layers.Count > 0) {
            var box = DesignRenderer.Bounds(Design, gauges.Textures);
            layer.Position = new Vector2(box.X + box.W / 2f, box.Y + box.H / 2f);
        }

        Design.Layers.Add(layer);
        selected = Design.Layers.Count - 1;
        scrollToSelected = true;
        IsOpen = true;
        Changed();
    }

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

    private DesignLayer? Selected => selected >= 0 && selected < Design.Layers.Count ? Design.Layers[selected] : null;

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
                    var users = Design.Layers.Count(l => l.Kind == LayerKind.Animation && l.Animation == animation.Id);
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
    private bool DrawLook(ref float opacity, ref float intensity, ref bool additive, ref RecolorMode recolor,
        ref ColourSource colour, ref Vector4 customColour, ref float saturation, ref float brightness)
    {
        var changed = false;
        changed |= ImGui.SliderFloat("Opacity", ref opacity, 0f, 1f, "%.2f");
        changed |= ImGui.SliderFloat("Intensity", ref intensity, 0f, DesignLayer.MaxIntensity, "%.2f");
        Widgets.HelpMarker("Above 1 it is drawn again on top of itself: brighter glows, especially additive.");
        changed |= ImGui.Checkbox("Additive", ref additive);

        changed |= Widgets.EnumCombo("Colour mode", ref recolor, RecolorModes);
        Widgets.HelpMarker("Multiply only keeps colour the texture already has (a teal glow can't turn red).\n" +
                           "Colourise turns it into brightness first, so any colour works.\n" +
                           "Hue shift turns the texture's hues to the colour's hue, keeping its own variation.");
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

        if (recolor == RecolorMode.HueShift) {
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
        selected = Math.Min(selected, Design.Layers.Count - 1);
        selectedAnimation = Math.Min(selectedAnimation, Design.Animations.Count - 1);
        selectedFrame = SelectedAnimation is { } a ? Math.Min(selectedFrame, a.Frames.Count - 1) : -1;
        renaming = -1;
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
        selected = -1;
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
                selected = -1;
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
        var layers = Design.Layers;
        ImGui.TextUnformatted("Layers (front at the top)");
        ImGui.TextDisabled("double-click a name to rename it");
        if (ImGui.SmallButton("Add text")) {
            layers.Add(new DesignLayer { Name = "Value", Kind = LayerKind.Text });
            selected = layers.Count - 1;
            Changed();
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
                        layers.Add(new DesignLayer { Name = animation.Name, Kind = LayerKind.Animation, Animation = animation.Id });
                        selected = layers.Count - 1;
                        Changed();
                    }
                }
            }
        }

        ImGui.TextDisabled("parts: Add to design in the explorer");
        ImGui.Separator();

        // The rows scroll on their own; the controls below stay where they are.
        using (var rows = ImRaii.Child("##layer-rows", new Vector2(0, -ControlsHeight(3)), false)) {
            if (rows) {
                DrawLayerRows(layers);
            }
        }

        DrawLayerControls(layers);
    }

    /// <summary>Room for <paramref name="rows"/> rows of buttons under a separator.</summary>
    private static float ControlsHeight(int rows) =>
        ImGui.GetFrameHeightWithSpacing() * rows + ImGui.GetStyle().ItemSpacing.Y * 2f + 1f;

    private void DrawLayerRows(List<DesignLayer> layers)
    {
        for (var i = layers.Count - 1; i >= 0; i--) {
            var layer = layers[i];
            using var id = ImRaii.PushId(i);
            if (ImGui.Checkbox("##visible", ref layer.Visible)) {
                Changed();
            }

            if (ImGui.IsItemHovered()) {
                ImGui.SetTooltip("Shown");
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
                    : "Lock it: it can't be picked or moved on the canvas.");
            }

            ImGui.SameLine();
            if (renaming == i) {
                ImGui.SetNextItemWidth(-1);
                if (focusRename) {
                    ImGui.SetKeyboardFocusHere();
                    focusRename = false;
                }

                if (ImGui.InputText("##rename", ref layer.Name, 80, ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll) ||
                    ImGui.IsItemDeactivated()) {
                    renaming = -1;
                    Changed();
                }

                continue;
            }

            var label = layer.Kind switch
            {
                LayerKind.Text => $"{layer.Name}  (text)",
                LayerKind.Animation => $"{layer.Name}  (animation #{layer.Animation})",
                _ => $"{layer.Name}  ({layer.PartLabel()})",
            };
            if (ImGui.Selectable(label, i == selected, ImGuiSelectableFlags.AllowDoubleClick)) {
                selected = i;
                if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) {
                    renaming = i;
                    focusRename = true;
                }
            }

            // A layer picked on the canvas (or just added) is scrolled into view.
            if (scrollToSelected && i == selected) {
                ImGui.SetScrollHereY();
                scrollToSelected = false;
            }
        }
    }

    private void DrawLayerControls(List<DesignLayer> layers)
    {
        ImGui.Separator();
        using var disabled = ImRaii.Disabled(Selected is null);
        if (ImGui.Button("Forward") && Selected is not null && selected < layers.Count - 1) {
            (layers[selected], layers[selected + 1]) = (layers[selected + 1], layers[selected]);
            selected++;
            scrollToSelected = true;
            Changed();
        }

        ImGui.SameLine();
        if (ImGui.Button("Back") && Selected is not null && selected > 0) {
            (layers[selected], layers[selected - 1]) = (layers[selected - 1], layers[selected]);
            selected--;
            scrollToSelected = true;
            Changed();
        }

        if (ImGui.Button("To front") && Selected is not null) {
            var layer = layers[selected];
            layers.RemoveAt(selected);
            layers.Add(layer);
            selected = layers.Count - 1;
            scrollToSelected = true;
            Changed();
        }

        ImGui.SameLine();
        if (ImGui.Button("To back") && Selected is not null) {
            var layer = layers[selected];
            layers.RemoveAt(selected);
            layers.Insert(0, layer);
            selected = 0;
            scrollToSelected = true;
            Changed();
        }

        if (ImGui.Button("Duplicate") && Selected is not null) {
            var copy = layers[selected].Clone();
            copy.Name += " copy";
            copy.Position += new Vector2(8, 8);
            layers.Insert(selected + 1, copy);
            selected++;
            scrollToSelected = true;
            Changed();
        }

        ImGui.SameLine();
        if (ImGui.Button("Delete") && Selected is not null) {
            layers.RemoveAt(selected);
            selected = Math.Min(selected, layers.Count - 1);
            scrollToSelected = true;
            Changed();
        }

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
        if (Selected is { } layer && DesignRenderer.LayerQuad(Design, layer, gauges.Textures) is { } quad) {
            var q = quad.Transform(origin, zoom);
            drawList.AddQuad(q.TL, q.TR, q.BR, q.BL, layer.Locked ? 0xA0A0A0A0u : 0xFF40D0FFu, 1.5f);
        }

        drawList.PopClipRect();

        // Interaction: click to select, drag to move, right or middle drag to pan, arrow keys to nudge.
        ImGui.InvisibleButton("##canvas-hit", size,
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight | ImGuiButtonFlags.MouseButtonMiddle);
        var hovered = ImGui.IsItemHovered();
        var units = (ImGui.GetMousePos() - origin) / zoom;
        if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left)) {
            var hit = DesignRenderer.HitTest(Design, gauges.Textures, units);
            if (hit >= 0) {
                selected = hit;
                scrollToSelected = true;
            }

            dragging = hit >= 0;
        }

        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left)) {
            if (dragging) {
                Changed();
            }

            dragging = false;
        }

        if (dragging && Selected is { } moving && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 0f)) {
            moving.Position += ImGui.GetIO().MouseDelta / zoom;
        }

        if (ImGui.IsItemActive() && (ImGui.IsMouseDragging(ImGuiMouseButton.Right, 0f) || ImGui.IsMouseDragging(ImGuiMouseButton.Middle, 0f))) {
            pan += ImGui.GetIO().MouseDelta;
        }

        if (hovered && ImGui.GetIO().MouseWheel != 0f) {
            zoom = Math.Clamp(zoom * (ImGui.GetIO().MouseWheel > 0 ? 1.1f : 1f / 1.1f), 0.25f, 6f);
        }

        if (hovered && Selected is { Locked: false } nudged) {
            var step = ImGui.GetIO().KeyShift ? 10f : 1f;
            var move = Vector2.Zero;
            move.X += ImGui.IsKeyPressed(ImGuiKey.RightArrow) ? step : 0f;
            move.X -= ImGui.IsKeyPressed(ImGuiKey.LeftArrow) ? step : 0f;
            move.Y += ImGui.IsKeyPressed(ImGuiKey.DownArrow) ? step : 0f;
            move.Y -= ImGui.IsKeyPressed(ImGuiKey.UpArrow) ? step : 0f;
            if (move != Vector2.Zero) {
                nudged.Position += move;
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

        Widgets.SectionHeader("Place");
        changed |= ImGui.Checkbox("Locked", ref layer.Locked);
        Widgets.HelpMarker("A locked layer can't be picked or moved on the canvas (clicks go to the layers under it), " +
                           "and its place can't be changed here until it is unlocked.");
        // Released right after the place settings, so the rest stays editable on a locked layer.
        var locked = ImRaii.Disabled(layer.Locked);
        changed |= ImGui.DragFloat2("Position", ref layer.Position, 0.5f, -5000f, 5000f, "%.1f");
        changed |= ImGui.SliderFloat("Scale", ref layer.Scale, DesignLayer.MinScale, 4f, "%.2fx");
        if (layer.Kind is LayerKind.Part or LayerKind.Animation) {
            changed |= ImGui.SliderFloat("Rotation", ref layer.Rotation, -180f, 180f, "%.0f°");
            changed |= ImGui.Checkbox("Flip left-right", ref layer.FlipX);
            ImGui.SameLine();
            changed |= ImGui.Checkbox("Flip up-down", ref layer.FlipY);
        }
        else {
            changed |= Widgets.EnumCombo("Shows", ref layer.Text, TextSources);
            changed |= ImGui.SliderFloat("Text height", ref layer.TextSize, 6f, 80f, "%.0f");
        }

        locked.Dispose();

        Widgets.SectionHeader("When");
        changed |= Widgets.EnumCombo("Show when", ref layer.ShowWhen, Conditions);
        if (layer.ShowWhen is LayerCondition.TributeSlot or LayerCondition.TributeLit or LayerCondition.CoilSlot or LayerCondition.CoilLit) {
            changed |= ImGui.SliderInt("N", ref layer.Index, 1, 5);
        }

        if (layer.ShowWhen is LayerCondition.OfferingBelow or LayerCondition.OfferingAtLeast) {
            changed |= ImGui.SliderInt("Value", ref layer.Threshold, 0, 100);
            Widgets.HelpMarker("50 is enough to Reawaken: e.g. one background below 50 and another at or above it.");
        }

        if (layer.Kind is LayerKind.Part or LayerKind.Animation) {
            changed |= Widgets.EnumCombo("Fill level", ref layer.Fill, FillSources);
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

        if (layer.Kind == LayerKind.Part) {
            Widgets.SectionHeader("Look");
            changed |= DrawLook(ref layer.Opacity, ref layer.Intensity, ref layer.Additive, ref layer.Recolor,
                ref layer.Colour, ref layer.CustomColour, ref layer.Saturation, ref layer.Brightness);
        }

        if (changed) {
            Changed();
        }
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
