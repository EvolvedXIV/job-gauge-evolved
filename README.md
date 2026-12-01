# Job Gauge Evolved

A [Dalamud](https://github.com/goatcorp/Dalamud) plugin for FINAL FANTASY XIV that draws improved job gauges. Each
gauge can be resized (50% to 300%), moved anywhere or tied to the game gauge's HUD Layout position, recoloured,
and turned on or off per job.

## Gauges

### Viper

The Vipersight blades and the Serpent Offerings gauge in one twinblade of blackened, engraved Gothic ironwork: a
straight sword points out to each side, and their hilts meet at a glass orb in the middle, the Serpent Offerings
vessel, which fills with liquid from the bottom (50, enough to Reawaken, is the equator). An arched band over the
orb holds the Anguine Tribute stones and a band under it the Rattling Coil rubies, each set into the metal. The left blade stands for
the Steel Fangs button, the right blade for the Reaving Fangs button.

| Combo step | What lights up |
|---|---|
| 1. Steel Fangs or Reaving Fangs | The blade of the button your Honed buff empowers: Honed Steel → left, Honed Reavers → right. Nothing without a Honed buff. |
| 2. Hunter's Sting or Swiftskin's Sting | The blade that leads to the finisher your venom empowers: a flank venom → left (Hunter's Sting), a rear venom → right (Swiftskin's Sting). Both blades without a venom (the opener's first combo). |
| 3. Flank finisher (after Hunter's Sting) | A glow around the orb in the flank centre colour (green → yellow), plus the blade of the finisher your venom empowers, in the flank blade colour: Flankstung → left (Flanksting Strike), Flanksbane → right (Flanksbane Fang). The orb and both blades without a flank venom (the opener's first combo). |
| 3. Rear finisher (after Swiftskin's Sting) | A glow around the orb in the rear centre colour (red → yellow), plus the blade of the empowered finisher, in the rear blade colour: Hindstung → left (Hindsting Strike), Hindsbane → right (Hindsbane Fang). The orb and both blades without a rear venom. |

The blades follow your buffs as they come and go, like the game's Vipersight: when they run out, the blades go dark
without you casting anything. The game is read 20 times a second. `/jge debug` says whether the plugin and the
game's own gauge agree on which blades are lit.

A lit blade gets its colour added to the steel (like GIMP's Addition mode, 50% by default), so the texture shows
through, and glows. Glows sit around the shape, never over it, and pulse: each pulse comes out from behind the
shape, so it first shows as a highlight hugging the edge, then drifts out until there is a gap, fades and starts
again (every 2 seconds by default). Glows and colours are drawn by the plugin from each part's outline, traced from
the art's transparency.

The area-of-effect combo doesn't change the blades. The tribute stones light up only while Reawakened, with the time
left shown above them; the rubies glow for each Rattling Coil you have. The gauge value is shown on the orb.

Colours you can change: recommended blade, flank blade, flank centre, rear blade, rear centre, liquid, tributes
and coils. Each is a single colour or a two-colour gradient across the shape (top to bottom, or along the blades
from tip to hilt). Two glows can be set apart: *Blade and stone glow* (blades, tributes, coils) and *Centre glow*
(the orb at the finishers). Each has its pulse (on/off, seconds per pulse, the gap), width, brightness and additive
blending (adds the glow to what is behind it, like GIMP's Addition mode; turn it off to paint it over instead).

## Installing

1. In game, open `/xlsettings` → **Experimental** → **Custom Plugin Repositories**.
2. Add this URL, tick *Enabled*, and save:

   ```
   https://raw.githubusercontent.com/EvolvedXIV/releases/main/repo.json
   ```

3. Open `/xlplugins`, search for **Job Gauge Evolved** and install it.

### Testing builds

Testing builds carry tools for building new gauge looks from the game's own UI textures, read from your game install
at runtime (nothing from the game is shipped):

- `/jge textures`, the texture explorer: a gauge's textures with every part the game cuts from them outlined and
  numbered. Select a part to preview it recoloured, then **Add to design**.
- `/jge design`, the gauge designer: stack parts into layers (front at the top), drag them into place, scale, rotate,
  flip, and set each layer's opacity, additive blending, intensity, colour (its own, one of the gauge's colour
  settings by name, or whatever a blade or the centre is lit with right now), the state it shows in (each blade as
  recommended, flank or rear, the centre as flank or rear, the Serpent Offering below or at/above a value, a tribute
  lit, Reawakened, …), whether it fills with the Serpent Offering, and its pulse: Nothing, Always (its own timing), or the blade or centre
  glow's timing from the settings, either exploding (growing out and fading) or fading in and out (Opacity). Add text layers for
  the gauge value and the Reawaken timer. Double-click a layer to rename it; lock it (padlock) so clicks on the canvas
  go to the layers under it. **Undo** and **Redo** (Ctrl+Z, Ctrl+Y) go back and forth over the last 30 changes; a
  whole drag or slider move is one change.
- Animations (the designer's **Animations** tab): parts that replace each other in turn at a frame rate, looping.
  Add frames with **Add as animation frame** in the explorer; reorder, duplicate or delete them, offset, scale,
  rotate or flip each, give the animation a shared look and any frame its own. Each animation has a number (#1, #2,
  …) and a name; **Add animation** in the Layers tab shows it as a layer with its own place, conditions, fill and
  pulse. The previous frame can be shown faintly while paused, to line frames up.
- Groups: **Add group** makes a folder of layers (groups can hold groups). Its layers move with the group's
  position, scale, rotation and flips, show only while the group's "Show when" holds as well as their own, and hide
  or lock with it. Fold a group in the list; **Into group** and **Out of group** move a layer while keeping it where
  it is on screen. On the canvas a click picks the layer under the mouse, inside groups too; with a group selected,
  dragging inside its outline moves the whole group. Scaling, rotating or flipping a group (or an animation layer)
  does it around the middle of its layers (or frames), so it stays in place; parts and shapes turn around their own
  centre.
- Following a fill level: a layer's **Follow** can be "Top edge of a layer's fill level": its centre then sits on
  the middle of another layer's fill line (the top edge of what that layer's fill level leaves) and moves with it,
  without being cut off itself; its position becomes an offset from that point. For a surface or a glow riding on
  the Serpent Offering liquid, say.
- Shapes: **Add shape** makes a layer that is a glow along a square, rectangle, parallelogram (with a slant),
  circle or oval, semicircle or rhombus: no fill, only the glow, going outward (corners rounded), inward (stopping
  before the middle) or both ways, with its width, where across it the glow is brightest, a colour (its own, a
  setting, or what a blade or the centre is lit with; gradients run across the glow), opacity, intensity, additive
  blending and the same pulses as parts (exploding drifts the glow outward as it fades).
- Masks: every layer and group except text has a **Mask**: a shape that keeps only what is inside it, or only what
  is outside it. It sits in the layer's own frame (offset, size and rotation of its own) and moves, scales, turns and
  flips with the layer; **Fit to the layer** sizes it to what the layer draws. A group's mask cuts all its layers,
  together with each layer's own. The selected layer's mask is dashed on the canvas (pink: keep inside, blue: keep
  outside).
- Saved designs: **Save as…** names the design and saves it as a file in the plugin's settings folder
  (`designs/<Job>/<name>.json`), apart from the settings, so it survives updates and switching versions. The design
  dropdown lists them all to switch between (it asks before dropping unsaved changes); **Save** updates the open one,
  **Delete** removes its file. Preview any combo state, or tick **Use it for the live gauge**
  to play with it. **Copy design** gives a line of text to send, so it can become the built-in look.
- Colour modes, as a game texture keeps its own colours: **Multiply** keeps only colour it already has (a teal glow
  can't turn red), **Colourise** turns it into brightness first so any colour works, and **Hue shift** turns its
  hues to the chosen colour's hue, keeping its own variation (like GIMP's Hue-Chroma).

To get them:

1. `/xlsettings` → **Experimental** → tick **Get plugin testing builds**.
2. In `/xlplugins`, find **Job Gauge Evolved** and turn on testing versions for it. A testing build is offered while
   it is newer than the stable one.

## Usage

| Command      | Effect                                                         |
|--------------|----------------------------------------------------------------|
| `/jge`       | Open the settings window                                       |
| `/jge debug` | Live gauge values next to the game's own view of the combo     |
| `/jge textures` | Testing builds only: the game's gauge textures and their parts |
| `/jge design` | Testing builds only: the gauge designer                         |

In the settings window:

- **Unlock gauges** lets you drag the gauge on screen. It also shows out of combat. Closing the window locks it again.
- **Preview** shows a gauge with made-up values on any job, in or out of combat, either cycling through every combo
  state or showing the one you pick.
- Every job has its own section with an on/off box: size, position mode (free, or *Follow HUD Layout*: where the
  game's own gauge is, scaled like it, plus your offset), "only in combat", hiding behind game windows, hiding the
  game's own gauge, and the job's colours.
- **Windows that never cover gauges** (under *General*): addon names, comma separated, for a game window that hides
  the gauge when it shouldn't. `/jge debug` lists the windows covering the gauge right now.

Gauges are drawn by the plugin on top of the game's UI, but by default the parts under a game window (inventory,
character, retainers, tooltips, menus, …) are left out, so the gauge looks behind them like the game's own gauge.
The windows are checked every frame. Gauges are hidden in PvP, cutscenes and GPose, and when you hide the UI.

## Building

Requires the .NET 10 SDK and a Dalamud installation (XIVLauncher installs one; otherwise point `DALAMUD_HOME` at
an extracted [Dalamud distribution](https://goatcorp.github.io/dalamud-distrib/latest.zip)).

```
dotnet build JobGaugeEvolved.sln -c Release
dotnet test JobGaugeEvolved.Tests -c Release
```

The plugin ends up in `JobGaugeEvolved/bin/x64/Release/`. To load it in game, add that folder under
*Dalamud Settings → Experimental → Dev Plugin Locations*.

The tests cover the parts that do not need the game (the Viper combo rules, colours, the art layout, outlines and
glow pulses, window cut-outs, positioning and settings) and run on any platform.

### Gauge art

The art is original (drawn after the game's own gauges) and lives in `art/` as SVG, one group per layer. The plugin
only needs the layers' images: glows and highlight colours are not art, they are drawn from the outlines of the
`blade`, `vessel-ring`, `gem-socket` and `coil-socket` layers, traced from their transparency when the plugin starts. A layer
can come with a height map (`data-pass="height"`, white = high), which `scripts/build_art.py` turns into lit,
textured metal: relief, grime in the recesses, grain, scratches and highlights, with a light from straight above.
A `matte` pass dulls parts such as leather, a `glow` pass is laid on top unlit (eyes). Every layer is then written
as `JobGaugeEvolved/Assets/<Job>/<layer>@1x|2x|3x.png` with a `layout.json` of positions. The PNGs are committed and
embedded in the plugin, so building never needs the script. After changing an SVG, run:

```
python3 scripts/build_art.py art/viper/viper.svg JobGaugeEvolved/Assets/Viper
```

It needs Python with numpy and Pillow, and Node with Playwright and Chromium (`scripts/render_art.js` rasterises
the SVG). Layers marked `data-kind="mask"` are white or grey and take the colour settings at draw time; the others
are drawn as they are.

Notes on the Dalamud API, the toolchain and the release process shared by all EvolvedXIV plugins live in
[EvolvedXIV/dalamud_reference](https://github.com/EvolvedXIV/dalamud_reference).

## Releasing

There are two channels:

- **stable**: release `v<version>`, for everyone.
- **testing**: release `v<version>-testing` (a GitHub pre-release), built with `-p:TestingBuild=true`, which defines
  `TESTING` and compiles in the testing tools (code inside `#if TESTING`). In `repo.json` only the testing fields
  change, so only players who opted in get it, and only while it is newer than the stable version. Stable builds
  never contain the testing tools.

1. Bump `<Version>` in `JobGaugeEvolved/JobGaugeEvolved.csproj` and push: the last number for small changes
   (0.3.4.0 → 0.3.4.1), the third for new features. A testing version must be newer than the current stable one.
2. Then either:
   - run the **Release** workflow (GitHub → Actions → Release → Run workflow, on the default branch) and pick the
     channel. It builds and tests the plugin, publishes the GitHub release here with `JobGaugeEvolved.zip`, and
     updates this plugin's entry in `repo.json` in [EvolvedXIV/releases](https://github.com/EvolvedXIV/releases)
     (untick *Update repo.json* to skip that); or
   - push a tag `v<version>` (stable) or `v<version>-testing` (testing), from any branch. That publishes the release
     only and leaves `repo.json` alone.

Either way the run's summary shows this plugin's `repo.json` entry with the new version, ready to paste in by hand.
The entry is generated by `scripts/make_repo_json.py` (`--testing` for the testing channel) from the plugin manifest;
entries of other plugins are left alone. A stable release also moves the testing fields to it, unless a newer
testing build is on offer.

To build a testing build locally: `dotnet build JobGaugeEvolved.sln -c Release -p:TestingBuild=true`.

Updating `repo.json` from the workflow needs a repository secret `RELEASES_TOKEN` holding a fine-grained personal
access token (or GitHub App token) with **Contents: Read and write** on `EvolvedXIV/releases`.

## Layout

| Path                             | What it does                                                         |
|----------------------------------|----------------------------------------------------------------------|
| `JobGaugeEvolved/Gauges/`        | Picking the gauge for your job, the overlay window and positioning   |
| `JobGaugeEvolved/Gauges/Viper/`  | The Viper gauge: game state, combo rules, drawing, settings          |
| `JobGaugeEvolved/Rendering/`     | Art layout, textures, glows, tinted drawing, window cut-outs, text   |
| `JobGaugeEvolved/Native/`        | Hiding the game's own gauges, finding the game windows that cover them |
| `JobGaugeEvolved/Windows/`       | Settings and debug windows; testing builds: texture explorer, designer |
| `JobGaugeEvolved/Configuration/` | Saved settings                                                       |
| `art/`, `scripts/build_art.py`   | Gauge art sources and the scripts that render and light them         |
