# Job Gauge Evolved

A Dalamud plugin for FINAL FANTASY XIV. Build and test commands are in `README.md`.

For Dalamud API knowledge, toolchain setup, gotchas and the release process, use the `dalamud-plugin` skill in
[EvolvedXIV/dalamud_reference](https://github.com/EvolvedXIV/dalamud_reference): attach that repository to the
session (it loads the skill automatically), or clone it and read `.claude/skills/dalamud-plugin/SKILL.md`.
Record what you learn here in that skill, not in this repository, following its "Adding to this skill" rules: facts
about the API in `reference/`, what this plugin built and why in `extras/`, one pull request there per session.

`scripts/make_repo_json.py` and `.github/workflows/` have template copies in that skill (`templates/`, with the
name replaced by `MyPlugin`). Keep both in step when changing either.

Releases update this plugin's entry in `repo.json` in [EvolvedXIV/releases](https://github.com/EvolvedXIV/releases).
The Release workflow does that with the `RELEASES_TOKEN` secret; without it, run the workflow with *Update repo.json*
off and update `repo.json` through a PR on that repository (see the skill's `workflow/release.md`).

Gauge art: edit the SVG in `art/`, then rebuild with `scripts/build_art.py` (see README) and commit the PNGs and
`layout.json`. Layer and anchor names used in code are listed in `Gauges/<Job>/<Job>Layers.cs`; the tests check that
each exists. Glows and highlight colours are not art layers: `GaugeCanvas.Glow`/`Tint` draw them from a layer's
outline (traced from its alpha by `ShapeLibrary`), additively via `AdditiveBlend` when the glow style asks. Glows are
drawn before the art: each pulse starts inside the outline (`Shape.Insets`), hidden by the opaque art.

The overlay is drawn above the game's UI; every frame `Native/WindowOcclusion` reads the game's addons and
`Native/CoverRules` (tested) picks those that cover the gauge: any visible window with a frame, plus frameless units
in a depth layer above the job's own gauge. `GaugeManager` then draws the gauge once per uncovered piece
(`Rendering/RectCut`), clipped to it. `/jge debug` lists every framed window and the rules' verdict on it.

Testing builds (`-p:TestingBuild=true`, the Release workflow's *testing* channel) define `TESTING`; testing tools such
as the texture explorer (`Windows/TextureExplorerWindow.cs`, `/jge textures`) live inside `#if TESTING` and are left
out of stable builds. Game UI textures are read at runtime from the player's install (`TextureProvider.GetFromGame`,
parts from the addon's ULD via Lumina's `UldFile`); never commit or publish extracted game art.

Gauge designs (`Configuration/GaugeDesign.cs`: layers of ULD parts and text, tested) are composed in the designer
(`Windows/DesignerWindow.cs`, testing builds) and drawn by `Rendering/DesignRenderer.cs` in every build, when the
gauge's `UseDesign` is on. A gauge tells a design its state through `Rendering/IDesignState.cs` (Viper: `Gauges/Viper/ViperDesignState.cs`,
tested); new `LayerCondition`/`ColourSource` values go at the end, since saved settings store their numbers. Named
designs are files in the plugin's config folder (`Configuration/DesignLibrary.cs`, tested): `designs/<Job>/<name>.json`.
Animations (`DesignAnimation`: frames of parts, a frame rate, a shared look and per-frame looks, tested) are drawn by
`DesignRenderer.DrawFrame` for layers of kind `Animation`, which refer to them by `Id`; a frame's place is composed
with its layer's by `Placement.Then` (tested). Groups are layers of kind `Group` holding `Children` (at most
`DesignLayer.MaxDepth` deep); the renderer, bounds and hit-testing walk into them with the groups' placements, and the
designer selects layers by path (`LayerSlot`). `Placement.Relative` keeps a layer in place when it moves in or out.
A group's origin is not the middle of its layers, so the designer's scale, rotation and flip controls move the layer
afterwards (`LayerGeometry.KeepInPlace`, tested) to keep the middle of what it draws (`DesignRenderer.OwnBounds`) still.
Layers have unique `Id`s (assigned by `GaugeDesign.Sanitize`); a layer with `Follow = FillEdge` sits on another layer's
fill line (`LayerGeometry.FillEdge`, tested) via `DesignRenderer.Place`; without a game state its box covers its travel.
Shape layers (`LayerKind.Shape`) are glows only: `Rendering/ShapeGeometry` gives each `ShapeKind`'s convex outline and
`Rendering/GlowMesh` the band's triangles (outward with rounded corners, inward no deeper than `MaxInset`; tested). Masks
(`ShapeMask` on any layer or group, in its frame) are clipped exactly: `DesignRenderer` passes a stack of `ScreenMask`s
down the layer tree and cuts every polygon it writes with `Rendering/PolygonClip` (keep inside, keep outside; tested)
before writing it. Text isn't masked.
`Rendering/GameTextureCache.cs` resolves parts and builds recoloured copies (`Rendering/Recolor.cs`, tested: colourise,
hue shift) by reading the texture back and creating a new one.

A new job gauge implements `Gauges/IJobGauge.cs`, gets a config field in `PluginConfiguration` and is added to the
list in `GaugeManager`.
