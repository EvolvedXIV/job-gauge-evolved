using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using JobGaugeEvolved.Rendering;

namespace JobGaugeEvolved.Configuration;

public enum LayerKind
{
    /// <summary>A part of a game texture, from a ULD file.</summary>
    Part,

    /// <summary>A number from the gauge (its value, a timer).</summary>
    Text,

    /// <summary>One of the design's animations, by its <see cref="DesignAnimation.Id"/>.</summary>
    Animation,

    /// <summary>
    /// Layers kept together (<see cref="DesignLayer.Children"/>): they move with the group's place, show only while the
    /// group's condition holds (as well as their own), and hide or lock with it.
    /// </summary>
    Group,

    /// <summary>A geometric shape drawn only as a glow along its edge (<see cref="DesignLayer.Shape"/>): no fill.</summary>
    Shape,
}

/// <summary>The designer's geometric shapes. An oval is a stretched circle. New values go at the end.</summary>
public enum ShapeKind
{
    Square,
    Rectangle,

    /// <summary>A rectangle whose sides lean by its slant.</summary>
    Parallelogram,

    /// <summary>A circle, or an oval when its width and height differ.</summary>
    Circle,

    /// <summary>A half circle (or oval): round side up, flat side down.</summary>
    SemiCircle,

    /// <summary>A diamond: its corners at the middle of each side of its box.</summary>
    Rhombus,
}

/// <summary>Which side of a shape's edge its glow goes.</summary>
public enum GlowDirection
{
    Outward,
    Inward,
    Both,
}

/// <summary>What a mask keeps of the layer (or group) it is on.</summary>
public enum MaskMode
{
    None,

    /// <summary>Only what is inside the mask's shape is drawn.</summary>
    KeepInside,

    /// <summary>Only what is outside the mask's shape is drawn.</summary>
    KeepOutside,
}

/// <summary>
/// A geometric shape that limits what a layer (or every layer in a group) draws to its inside or its outside. It sits
/// in the layer's own frame: it moves, scales, turns and flips with it.
/// </summary>
[Serializable]
public sealed class ShapeMask
{
    public MaskMode Mode = MaskMode.None;
    public ShapeKind Shape = ShapeKind.Rectangle;

    /// <summary>Width and height in the layer's own units (a square uses the width).</summary>
    public Vector2 Size = new(60f, 60f);

    /// <summary>For a parallelogram: how far its sides lean, in degrees.</summary>
    public float Slant = 20f;

    /// <summary>Its centre, from the layer's centre.</summary>
    public Vector2 Offset;

    /// <summary>Clockwise, in degrees, on top of the layer's own rotation.</summary>
    public float Rotation;

    public bool Active => Mode != MaskMode.None;

    /// <summary>Where it sits inside the layer's placement.</summary>
    public Rendering.Placement Placement() => new(Offset, 1f, Rotation, false, false);

    /// <summary>Its outline around its own centre, unplaced.</summary>
    public Vector2[] Outline() => ShapeGeometry.Outline(Shape, Size, Slant);

    /// <summary>Its outline placed in the frame of the layer it is on (<paramref name="layer"/>: that layer's place).</summary>
    public Vector2[] PlacedOutline(Rendering.Placement layer)
    {
        var frame = layer.Then(Placement());
        var outline = Outline();
        for (var i = 0; i < outline.Length; i++) {
            outline[i] = frame.ToWorld(outline[i]);
        }

        return outline;
    }

    public ShapeMask Clone() => (ShapeMask)MemberwiseClone();

    public void Sanitize()
    {
        Mode = Enum.IsDefined(Mode) ? Mode : MaskMode.None;
        Shape = Enum.IsDefined(Shape) ? Shape : ShapeKind.Rectangle;
        Size = Sane.Size(Size, new Vector2(60f, 60f));
        Slant = Sane.Clamp(Slant, -DesignLayer.MaxSlant, DesignLayer.MaxSlant, 20f);
        Offset = Sane.Finite(Offset);
        Rotation = float.IsFinite(Rotation) ? Rotation % 360f : 0f;
    }
}

/// <summary>
/// When a layer is shown. Slots and counts use <see cref="DesignLayer.Index"/> (1 = first), gauge levels
/// <see cref="DesignLayer.Threshold"/>. New values go at the end: saved settings store the number.
/// </summary>
public enum LayerCondition
{
    Always,
    LeftLit,
    RightLit,
    CentreLit,
    AnyLit,
    LeftNotLit,
    RightNotLit,
    CentreNotLit,
    Reawakened,
    NotReawakened,

    /// <summary>The Index-th Anguine Tribute exists at your level (lit or not).</summary>
    TributeSlot,

    /// <summary>The Index-th Anguine Tribute is lit (while Reawakened).</summary>
    TributeLit,

    /// <summary>The Index-th Rattling Coil exists at your level.</summary>
    CoilSlot,

    /// <summary>You have at least Index Rattling Coils.</summary>
    CoilLit,

    /// <summary>The left blade is lit as the recommended button (steps 1 and 2).</summary>
    LeftRecommended,
    LeftFlank,
    LeftRear,
    RightRecommended,
    RightFlank,
    RightRear,

    /// <summary>The centre is lit for the flank finisher.</summary>
    CentreFlank,

    /// <summary>The centre is lit for the rear finisher.</summary>
    CentreRear,

    /// <summary>The Serpent Offering is below Threshold.</summary>
    OfferingBelow,

    /// <summary>The Serpent Offering is at or above Threshold.</summary>
    OfferingAtLeast,
}

/// <summary>Which colour setting a layer takes. New values go at the end: saved settings store the number.</summary>
public enum ColourSource
{
    /// <summary>The layer's own colour.</summary>
    Custom,

    /// <summary>Whatever the left blade is lit with right now (recommended, flank or rear).</summary>
    LeftBlade,

    RightBlade,

    /// <summary>The centre's flank or rear colour, whichever finisher is next.</summary>
    Centre,

    Liquid,
    Tributes,
    Coils,

    /// <summary>The colour settings themselves, whatever the gauge shows right now.</summary>
    Recommended,
    FlankBlade,
    FlankCentre,
    RearBlade,
    RearCentre,
}

/// <summary>What a layer's position follows, besides its own place.</summary>
public enum LayerFollow
{
    None,

    /// <summary>
    /// The middle of another layer's fill line (<see cref="DesignLayer.FollowLayer"/>): the top edge of its visible part
    /// as its fill level crops it. The layer's own position is then an offset from that point.
    /// </summary>
    FillEdge,
}

/// <summary>Layers that fill from the bottom with a gauge value (the rest is cropped off the top).</summary>
public enum FillSource
{
    None,
    SerpentOffering,
}

/// <summary>What a layer pulses with. New values go at the end: saved settings store the number.</summary>
public enum PulseSource
{
    /// <summary>No pulse ("Nothing").</summary>
    None,

    /// <summary>The blade and stone glow's timing (and its Pulse switch) from the gauge's settings.</summary>
    BladeGlow,

    /// <summary>The centre glow's timing (and its Pulse switch).</summary>
    CentreGlow,

    /// <summary>Always, on the layer's own timing (<see cref="DesignLayer.PulsePeriod"/>).</summary>
    Always,
}

/// <summary>How a layer pulses.</summary>
public enum PulseMode
{
    /// <summary>Grows outward by the gap and fades, like the gauge's glows.</summary>
    Explode,

    /// <summary>Fades in to full opacity and back out, a little faster in than out.</summary>
    Opacity,
}

public enum TextSource
{
    SerpentOffering,
    ReawakenTimer,
}

/// <summary>One layer of a <see cref="GaugeDesign"/>. Positions are in gauge units: standard-resolution texture pixels.</summary>
[Serializable]
public sealed class DesignLayer
{
    public string Name = "Layer";
    public LayerKind Kind = LayerKind.Part;
    public bool Visible = true;

    /// <summary>In the designer: can't be picked or moved on the canvas, so layers under it can be.</summary>
    public bool Locked;

    /// <summary>The ULD file and the part in it ("list.index" in the texture explorer).</summary>
    public string Uld = string.Empty;
    public uint List;
    public int Part;
    public bool HiRes = true;

    /// <summary>The layer's centre, relative to the gauge's anchor point (0, 0).</summary>
    public Vector2 Position;
    public float Scale = 1f;

    /// <summary>Clockwise, in degrees.</summary>
    public float Rotation;
    public bool FlipX;
    public bool FlipY;

    public float Opacity = 1f;
    public bool Additive;

    /// <summary>Above 1 the layer is drawn again on top of itself (brighter glows).</summary>
    public float Intensity = 1f;

    public RecolorMode Recolor = RecolorMode.None;
    public ColourSource Colour = ColourSource.Custom;
    public Vector4 CustomColour = Vector4.One;

    /// <summary>For <see cref="RecolorMode.HueShift"/>: multipliers on the texture's own saturation and brightness.</summary>
    public float Saturation = 1f;
    public float Brightness = 1f;

    public LayerCondition ShowWhen = LayerCondition.Always;
    public int Index = 1;

    /// <summary>A gauge level to compare with (Serpent Offering, 0 to 100).</summary>
    public int Threshold = 50;
    public FillSource Fill = FillSource.None;
    public PulseSource Pulse = PulseSource.None;
    public PulseMode PulseMode = PulseMode.Explode;

    /// <summary>For <see cref="PulseSource.Always"/>: seconds per pulse, and how far it grows when exploding.</summary>
    public float PulsePeriod = 2f;
    public float PulseGap = 10f;

    public TextSource Text = TextSource.SerpentOffering;

    /// <summary>Text height in gauge units.</summary>
    public float TextSize = 18f;

    /// <summary>For <see cref="LayerKind.Animation"/>: the animation's <see cref="DesignAnimation.Id"/>.</summary>
    public int Animation;

    /// <summary>A number other layers refer to it by (it stays when renamed); unique in the design.</summary>
    public int Id;

    /// <summary>What its position follows; with <see cref="LayerFollow.FillEdge"/>, <see cref="Position"/> is an offset.</summary>
    public LayerFollow Follow = LayerFollow.None;

    /// <summary>The <see cref="Id"/> of the layer whose fill edge it follows.</summary>
    public int FollowLayer;

    /// <summary>For <see cref="LayerKind.Group"/>: its layers, drawn in order (the first at the back).</summary>
    public List<DesignLayer> Children = new();

    /// <summary>For <see cref="LayerKind.Group"/>: folded in the designer's list.</summary>
    public bool Collapsed;

    /// <summary>For <see cref="LayerKind.Shape"/>: which shape, its width and height, and a parallelogram's slant.</summary>
    public ShapeKind Shape = ShapeKind.Rectangle;
    public Vector2 ShapeSize = new(80f, 40f);
    public float Slant = 20f;

    /// <summary>For <see cref="LayerKind.Shape"/>: which side of the edge it glows, how far, and where it is brightest.</summary>
    public GlowDirection Glow = GlowDirection.Outward;
    public float GlowWidth = 12f;

    /// <summary>Where across its width the glow is brightest: 0 at the shape's edge, 1 at the far side of the glow.</summary>
    public float GlowPeak;

    /// <summary>Limits what it draws (a group: what all its layers draw) to the inside or outside of a shape.</summary>
    public ShapeMask Mask = new();

    /// <summary>Groups inside groups go at most this deep.</summary>
    public const int MaxDepth = 8;

    public const float MinScale = 0.05f;
    public const float MaxScale = 8f;
    public const float MaxIntensity = 4f;
    public const float MaxShapeSize = 2000f;
    public const float MaxSlant = 75f;
    public const float MaxGlowWidth = 200f;

    /// <summary>"list.index" of the part, as the texture explorer shows it.</summary>
    public string PartLabel() => $"{List}.{Part}";

    public DesignLayer Clone()
    {
        var copy = (DesignLayer)MemberwiseClone();
        copy.Children = Children.ConvertAll(c => c.Clone());
        copy.Mask = Mask.Clone();
        return copy;
    }

    /// <summary>This layer and, for a group, every layer inside it, at any depth.</summary>
    public IEnumerable<DesignLayer> SelfAndDescendants()
    {
        yield return this;
        foreach (var child in Children) {
            foreach (var layer in child.SelfAndDescendants()) {
                yield return layer;
            }
        }
    }

    /// <summary>The layer's look (part layers keep it in their own fields, as saved designs do).</summary>
    public LookValues Look() => new(Opacity, Additive, Intensity, Recolor, Colour, CustomColour, Saturation, Brightness);

    public Rendering.Placement Placement() => new(Position, Scale, Rotation, FlipX, FlipY);

    public PulseSpec PulseSpec() => new(Pulse, PulseMode, PulsePeriod, PulseGap);

    /// <summary>How far an exploding pulse can grow this layer, in gauge units (0 when it doesn't grow).</summary>
    public float PulseReach() => Pulse == PulseSource.None || PulseMode != PulseMode.Explode ? 0f
        : Pulse == PulseSource.Always ? PulseGap : GlowStyle.MaxGap;

    /// <summary>For <see cref="LayerKind.Shape"/>: its outline around its centre, unplaced.</summary>
    public Vector2[] ShapeOutline() => ShapeGeometry.Outline(Shape, ShapeSize, Slant);

    public void Sanitize() => Sanitize(0);

    private void Sanitize(int depth)
    {
        Name ??= "Layer";
        Uld ??= string.Empty;

        // Only groups hold layers, and not deeper than MaxDepth.
        Children ??= new List<DesignLayer>();
        Children.RemoveAll(c => c is null);
        if (Kind != LayerKind.Group || depth >= MaxDepth) {
            Children.Clear();
        }

        foreach (var child in Children) {
            child.Sanitize(depth + 1);
        }

        if (!Enum.IsDefined(Kind)) {
            Kind = LayerKind.Part;
        }

        if (!Enum.IsDefined(Recolor)) {
            Recolor = RecolorMode.None;
        }

        if (!Enum.IsDefined(Colour)) {
            Colour = ColourSource.Custom;
        }

        if (!Enum.IsDefined(ShowWhen)) {
            ShowWhen = LayerCondition.Always;
        }

        if (!Enum.IsDefined(Fill)) {
            Fill = FillSource.None;
        }

        if (!Enum.IsDefined(Pulse)) {
            Pulse = PulseSource.None;
        }

        if (!Enum.IsDefined(Follow)) {
            Follow = LayerFollow.None;
        }

        if (!Enum.IsDefined(PulseMode)) {
            PulseMode = PulseMode.Explode;
        }

        PulsePeriod = Sane.Clamp(PulsePeriod, GlowStyle.MinPeriod, GlowStyle.MaxPeriod, 2f);
        PulseGap = Sane.Clamp(PulseGap, 0f, GlowStyle.MaxGap, 10f);

        if (!Enum.IsDefined(Text)) {
            Text = TextSource.SerpentOffering;
        }

        Shape = Enum.IsDefined(Shape) ? Shape : ShapeKind.Rectangle;
        Glow = Enum.IsDefined(Glow) ? Glow : GlowDirection.Outward;
        ShapeSize = Sane.Size(ShapeSize, new Vector2(80f, 40f));
        Slant = Sane.Clamp(Slant, -MaxSlant, MaxSlant, 20f);
        GlowWidth = Sane.Clamp(GlowWidth, 0f, MaxGlowWidth, 12f);
        GlowPeak = Sane.Clamp(GlowPeak, 0f, 1f, 0f);
        Mask ??= new ShapeMask();
        Mask.Sanitize();

        Part = Math.Max(0, Part);
        Index = Math.Clamp(Index, 1, 10);
        Threshold = Math.Clamp(Threshold, 0, 100);
        Position = Finite(Position);
        Scale = Clamp(Scale, MinScale, MaxScale, 1f);
        Rotation = float.IsFinite(Rotation) ? Rotation % 360f : 0f;
        Opacity = Clamp(Opacity, 0f, 1f, 1f);
        Intensity = Clamp(Intensity, 0f, MaxIntensity, 1f);
        Saturation = Clamp(Saturation, 0f, 2f, 1f);
        Brightness = Clamp(Brightness, 0f, 2f, 1f);
        TextSize = Clamp(TextSize, 4f, 200f, 18f);
        CustomColour = float.IsFinite(CustomColour.X + CustomColour.Y + CustomColour.Z + CustomColour.W)
            ? Vector4.Clamp(CustomColour, Vector4.Zero, Vector4.One)
            : Vector4.One;

        static float Clamp(float value, float min, float max, float fallback) =>
            float.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;

        static Vector2 Finite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) ? v : Vector2.Zero;
    }
}

/// <summary>A layer's pulse: what it follows, how it pulses, and its own timing for <see cref="PulseSource.Always"/>.</summary>
public readonly record struct PulseSpec(PulseSource Source, PulseMode Mode, float Period, float Gap)
{
    public static readonly PulseSpec None = new(PulseSource.None, PulseMode.Explode, 2f, 10f);
}

/// <summary>How a part is drawn: opacity, blending, intensity and colour.</summary>
public readonly record struct LookValues(
    float Opacity, bool Additive, float Intensity, RecolorMode Recolor, ColourSource Colour, Vector4 CustomColour,
    float Saturation, float Brightness);

/// <summary>A look kept on its own: an animation's shared look, or a frame's own.</summary>
[Serializable]
public sealed class LayerLook
{
    public float Opacity = 1f;
    public bool Additive;
    public float Intensity = 1f;
    public RecolorMode Recolor = RecolorMode.None;
    public ColourSource Colour = ColourSource.Custom;
    public Vector4 CustomColour = Vector4.One;
    public float Saturation = 1f;
    public float Brightness = 1f;

    public LookValues Values() => new(Opacity, Additive, Intensity, Recolor, Colour, CustomColour, Saturation, Brightness);

    public LayerLook Clone() => (LayerLook)MemberwiseClone();

    public void Sanitize()
    {
        Recolor = Enum.IsDefined(Recolor) ? Recolor : RecolorMode.None;
        Colour = Enum.IsDefined(Colour) ? Colour : ColourSource.Custom;
        Opacity = Sane.Clamp(Opacity, 0f, 1f, 1f);
        Intensity = Sane.Clamp(Intensity, 0f, DesignLayer.MaxIntensity, 1f);
        Saturation = Sane.Clamp(Saturation, 0f, 2f, 1f);
        Brightness = Sane.Clamp(Brightness, 0f, 2f, 1f);
        CustomColour = Sane.Colour(CustomColour);
    }
}

/// <summary>One frame of an animation: a part, where it sits relative to the animation's centre, and its look.</summary>
[Serializable]
public sealed class AnimationFrame
{
    public string Uld = string.Empty;
    public uint List;
    public int Part;
    public bool HiRes = true;

    /// <summary>Relative to the animation's centre (the layer's position), in gauge units.</summary>
    public Vector2 Offset;
    public float Scale = 1f;
    public float Rotation;
    public bool FlipX;
    public bool FlipY;

    /// <summary>Use <see cref="Look"/> instead of the animation's shared look.</summary>
    public bool OwnLook;
    public LayerLook Look = new();

    public string PartLabel() => $"{List}.{Part}";

    public AnimationFrame Clone()
    {
        var copy = (AnimationFrame)MemberwiseClone();
        copy.Look = Look.Clone();
        return copy;
    }

    public void Sanitize()
    {
        Uld ??= string.Empty;
        Part = Math.Max(0, Part);
        Offset = Sane.Finite(Offset);
        Scale = Sane.Clamp(Scale, DesignLayer.MinScale, DesignLayer.MaxScale, 1f);
        Rotation = float.IsFinite(Rotation) ? Rotation % 360f : 0f;
        Look ??= new LayerLook();
        Look.Sanitize();
    }
}

/// <summary>
/// Parts that replace each other in turn at a frame rate, looping. Layers show it by its <see cref="Id"/>, with their
/// own place and conditions; the look comes from here (shared, or a frame's own).
/// </summary>
[Serializable]
public sealed class DesignAnimation
{
    public const float MinFrameRate = 0.5f;
    public const float MaxFrameRate = 60f;

    /// <summary>The number layers refer to it by; stays the same when it is renamed.</summary>
    public int Id = 1;
    public string Name = "Animation";
    public float FrameRate = 12f;
    public LayerLook Look = new();
    public List<AnimationFrame> Frames = new();

    /// <summary>"#id name", as the designer lists it.</summary>
    public string Label() => $"#{Id} {Name}";

    /// <summary>The frame shown at a time in seconds (looping), or -1 without frames.</summary>
    public int FrameAt(double seconds)
    {
        if (Frames.Count == 0 || !double.IsFinite(seconds)) {
            return Frames.Count == 0 ? -1 : 0;
        }

        var index = (long)Math.Floor(seconds * FrameRate) % Frames.Count;
        return (int)(index < 0 ? index + Frames.Count : index);
    }

    public DesignAnimation Clone()
    {
        var copy = (DesignAnimation)MemberwiseClone();
        copy.Look = Look.Clone();
        copy.Frames = Frames.ConvertAll(f => f.Clone());
        return copy;
    }

    public void Sanitize()
    {
        Name ??= "Animation";
        FrameRate = Sane.Clamp(FrameRate, MinFrameRate, MaxFrameRate, 12f);
        Look ??= new LayerLook();
        Look.Sanitize();
        Frames ??= new List<AnimationFrame>();
        Frames.RemoveAll(f => f is null);
        foreach (var frame in Frames) {
            frame.Sanitize();
        }
    }
}

/// <summary>Positions in the layer tree. Paths are indices from the top list into groups.</summary>
internal static class LayerTree
{
    /// <summary>
    /// Where a layer moving into a group goes among the group's layers, so its place in the stack doesn't jump: on
    /// top if it was above (in front of) the group, at the bottom if it was below, and just above the part of the group
    /// it came from if it was already inside it (in a group within).
    /// </summary>
    /// <param name="layerPath">The moving layer's path.</param>
    /// <param name="groupPath">The group's path (not the layer itself, nor inside it).</param>
    /// <param name="childCount">How many layers the group holds now.</param>
    public static int IndexForMoveInto(IReadOnlyList<int> layerPath, IReadOnlyList<int> groupPath, int childCount)
    {
        var k = 0;
        while (k < layerPath.Count && k < groupPath.Count && layerPath[k] == groupPath[k]) {
            k++;
        }

        if (k == groupPath.Count && k < layerPath.Count) {
            return Math.Min(layerPath[k] + 1, childCount);
        }

        // Where their paths part, the later index is drawn in front (higher in the list).
        return k < layerPath.Count && k < groupPath.Count && layerPath[k] > groupPath[k] ? childCount : 0;
    }
}

internal static class Sane
{
    public static float Clamp(float value, float min, float max, float fallback) =>
        float.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;

    public static Vector2 Finite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) ? v : Vector2.Zero;

    /// <summary>A width and height from 1 to <see cref="DesignLayer.MaxShapeSize"/>.</summary>
    public static Vector2 Size(Vector2 v, Vector2 fallback) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y)
            ? Vector2.Clamp(v, Vector2.One, new Vector2(DesignLayer.MaxShapeSize))
            : fallback;

    public static Vector4 Colour(Vector4 c) =>
        float.IsFinite(c.X + c.Y + c.Z + c.W) ? Vector4.Clamp(c, Vector4.Zero, Vector4.One) : Vector4.One;
}

/// <summary>
/// A gauge made of game texture parts (and text), composed in the gauge designer. Only part references and numbers:
/// the textures are read from the player's game install, so no game art is ever shipped. Layers draw in list order,
/// the first at the back.
/// </summary>
[Serializable]
public sealed class GaugeDesign
{
    public const int CurrentVersion = 1;

    public int Version = CurrentVersion;
    public string Name = "Design";
    public List<DesignLayer> Layers = new();
    public List<DesignAnimation> Animations = new();

    private static readonly JsonSerializerOptions Json = new()
    {
        IncludeFields = true,
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter(), new Vector2Converter(), new Vector4Converter() },
    };

    private static readonly JsonSerializerOptions JsonIndented = new(Json) { WriteIndented = true };

    public GaugeDesign Clone()
    {
        var copy = (GaugeDesign)MemberwiseClone();
        copy.Layers = Layers.ConvertAll(l => l.Clone());
        copy.Animations = Animations.ConvertAll(a => a.Clone());
        return copy;
    }

    public void Sanitize()
    {
        Name ??= "Design";
        Layers ??= new List<DesignLayer>();
        Layers.RemoveAll(l => l is null);
        foreach (var layer in Layers) {
            layer.Sanitize();
        }

        // Layers: each needs its own positive id, as followers refer to them by that (the first keeps its id).
        var layerIds = new HashSet<int>();
        foreach (var layer in AllLayers()) {
            if (layer.Id <= 0 || !layerIds.Add(layer.Id)) {
                layer.Id = NextLayerId();
                layerIds.Add(layer.Id);
            }
        }

        // Animations: each needs its own positive id, as layers refer to it by that.
        Animations ??= new List<DesignAnimation>();
        Animations.RemoveAll(a => a is null);
        var used = new HashSet<int>();
        foreach (var animation in Animations) {
            animation.Sanitize();
            if (animation.Id <= 0 || !used.Add(animation.Id)) {
                animation.Id = NextAnimationId();
                used.Add(animation.Id);
            }
        }
    }

    /// <summary>Every layer, including those inside groups.</summary>
    public IEnumerable<DesignLayer> AllLayers() => Layers.SelectMany(l => l.SelfAndDescendants());

    /// <summary>An id no layer uses yet.</summary>
    public int NextLayerId() => AllLayers().Select(l => l.Id).DefaultIfEmpty(0).Max() + 1;

    /// <summary>The layer with an id (at any depth), or null.</summary>
    public DesignLayer? LayerById(int id) => id <= 0 ? null : AllLayers().FirstOrDefault(l => l.Id == id);

    /// <summary>The animation a layer refers to, or null.</summary>
    public DesignAnimation? AnimationById(int id) => Animations.Find(a => a.Id == id);

    /// <summary>An id no animation uses yet.</summary>
    public int NextAnimationId() => Animations.Count == 0 ? 1 : Animations.Max(a => a.Id) + 1;

    /// <summary>The design as text: one line to copy and send, or indented for a file.</summary>
    public string ToJson(bool indented = false) => JsonSerializer.Serialize(this, indented ? JsonIndented : Json);

    /// <summary>A design from <see cref="ToJson"/> text, sanitised; null if it isn't one.</summary>
    public static GaugeDesign? FromJson(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) {
            return null;
        }

        try {
            var design = JsonSerializer.Deserialize<GaugeDesign>(text.Trim(), Json);
            if (design is null || design.Version < 1 || design.Version > CurrentVersion) {
                return null;
            }

            design.Sanitize();
            return design;
        }
        catch (JsonException) {
            return null;
        }
    }

    private sealed class Vector2Converter : JsonConverter<Vector2>
    {
        public override Vector2 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var values = JsonSerializer.Deserialize<float[]>(ref reader, options);
            return values is { Length: 2 } ? new Vector2(values[0], values[1]) : throw new JsonException("expected [x, y]");
        }

        public override void Write(Utf8JsonWriter writer, Vector2 value, JsonSerializerOptions options) =>
            JsonSerializer.Serialize(writer, new[] { value.X, value.Y }, options);
    }

    private sealed class Vector4Converter : JsonConverter<Vector4>
    {
        public override Vector4 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var values = JsonSerializer.Deserialize<float[]>(ref reader, options);
            return values is { Length: 4 }
                ? new Vector4(values[0], values[1], values[2], values[3])
                : throw new JsonException("expected [r, g, b, a]");
        }

        public override void Write(Utf8JsonWriter writer, Vector4 value, JsonSerializerOptions options) =>
            JsonSerializer.Serialize(writer, new[] { value.X, value.Y, value.Z, value.W }, options);
    }
}
