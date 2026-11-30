# EOS SAT-1 VR — Unity project, part 1: the scene and the data link

A VR view that puts you next to EOS SAT-1 (EOSAT-1), life size, with the Earth, Sun, Moon
and stars where they really are. It turns the spacecraft exactly as the simulator says,
lights it from the Sun's direction, dims it in Earth's shadow, and shows the solar panels
and the folding dish antenna opening (or jamming).

The spacecraft is the real EOS SAT-1 as far as public pictures and figures show it: the
diamond-shaped body in gold foil, the two DragonEye cameras, the two solar panels on the
rear faces, sun sensors, magnetometer booms, star cameras and the separation ring. It is
built from one parts list, `Data/eosat1_model.json`, which the CAD assembly (next step)
will reuse. The course's deployable antenna is drawn as a folding dish on the top face, at
the solar-panel end (see *The dish antenna* below).

## Quick start (about 10 minutes)

1. **Unity 6** (6000.0 LTS or newer; 2022.3 LTS should also work). New project from the
   **Universal 3D** template.
2. Copy the `EOSAT1` folder from this zip anywhere under your project's `Assets` folder
   (`Assets/EOSAT1` is simplest). Wait for Unity to compile.
3. Menu **EOSAT-1 > Build Demo Scene**. This creates the materials, meshes and
   `EOSAT1/Scenes/EOSAT1_Demo.unity` next to the scripts, and opens it.
4. Press **Play**. You are behind EOS SAT-1 (Settings > Satellite model switches to the
   course's 6U CubeSat), which is tumbling just after separation, with
   the Earth 500 km below. Press `=` a few times to speed time up and watch slide 23 play
   out: dish antenna at 600 s, turn to face Earth at 900–1200 s, panels at 1300–1430 s, eclipse
   about 1980–4000 s, 25° roll to image at 4300–4800 s.

> The C# is checked outside Unity, not inside Unity itself: most of it was compiled against
> stand-ins for Unity's API, and the wrist info pad, the quieter jetpack, the new settings, the
> laptop controls during VR, the new VR menu pages, the wrist camera, the dish antenna, and the
> keyboard flight with the restyled laptop in the headset were checked by hand only (the dish's
> shape and folding also in `Tools/preview_model.py`). If the Console shows an error, paste it
> to me.

**Updating from an earlier version:** copy the new files over the old ones, then use
**EOSAT-1 > Reset Materials and Rebuild** (it makes the new spacecraft materials and
textures settings). If an older build left a separate `Assets/EOSAT1` folder that holds
only `Generated`, `Materials` and `Scenes`, delete it.

## Main menu (mission control room)

Pressing Play (or starting a build) opens `Scenes/EOSAT1_Menu.unity` first: you stand at the
back of a mission control room, facing three wall screens.

- **Centre screen** is the menu: the title, **Start Simulation**, **Settings** and **Quit**.
- **Left screen** shows the ground track of a 500 km sun-synchronous orbit, **right screen**
  the spacecraft status and the data source you picked.
- **Desktop:** point with the mouse and click. `Enter` starts, `Esc` leaves Settings.
- **Headset:** point either controller and pull its trigger (or press `A` / `X`); the left
  stick walks you around the room. Without controllers the pointer follows your head.
- In the simulation, `Esc` returns to the menu.

**Settings** are remembered between runs and apply when you start from the menu: data source
(Sandbox / Replay / Live link), time speed at start (1x / 10x / 60x), info panel and control
hints shown or hidden, the headset's snap-turn angle, the satellite model (**EOS SAT-1**, the
default, or the course ICD's rectangular 6U CubeSat) and the jetpack sound (on / off). `eosat1_link.json`
and the `-eosat...` command-line options still override them.

The room is built by code when the scene starts (`Scripts/Unity/Menu`), so the scene holds
one object, **Mission Control Menu**; its Inspector has the title, subtitle and accent colour.
In the Editor's Scene view the room only appears while playing.

| EOSAT-1 menu item | Does |
|---|---|
| **Open Menu Scene** | opens `EOSAT1_Menu.unity` |
| **Rebuild Menu Scene** | recreates it and puts it first in the build list |
| **Start Play Mode at Main Menu** | ticked by default: Play always starts at the menu. Untick it to play the open scene directly while working on it |

## Controls

### On the computer screen (made for first-time users)

Everything can be done with the mouse:

- **Drag** to look around the satellite, **scroll** to zoom.
- **Control bar** along the bottom: every action is a labelled button, in groups (Time, Solar
  panels & antenna, Point the satellite, Test a fault, Help). Each button shows the key that
  does the same, and lights up to show the current state (paused, panel open, pointing mode).
- **Views** panel at the top right: satellite camera, whole Earth, orbit path, solar panel
  line, body axes, camera line.
- **Rest the mouse on any button** and a sentence explains what it does.
- **F1** (or the *All controls* button) opens a help card with every key. It opens by itself
  the first time the simulation runs on a computer. While it is open it has the screen to
  itself: the rest is dimmed, the other panels (Views, status, speed bar, messages) step aside,
  and keys and clicks wait. Click anywhere, F1 or Esc closes it.
- **Tab** hides or shows the control bar, **H** the status panel.

| Key | Does |
|---|---|
| Mouse drag / wheel | orbit / zoom around the spacecraft |
| `V` / `F` | next preset view / back to the first view (the same angle as the project's reference picture) |
| `Space` | pause |
| `-` `=` | slower / faster (0.5× to 300×) |
| `←` `→` | jump back / forward 60 s (back = like reloading a saved point) |
| `Backspace` | restart the scenario |
| `1` `2` | open solar panel 1 (−Y) / 2 (+Y) |
| `3` `4` `5` | open antenna / antenna jam on, off / panel jam on, off |
| `6` `7` | fold the panels / the antenna |
| `N` `S` `R` `T` | point at Earth / point the panels at the Sun / roll 25° to image / tumble |
| `G` `B` | body axes / camera line and its footprint on Earth |
| `L` | view frame: Earth below (default) or inertial (ECI axes, up = celestial north) |
| `M` | data source: Sandbox → Replay → Live link |
| `H` / `Tab` / `F1` | status panel / control bar / help card |
| `C` | satellite camera view: off → corner picture → full screen (wheel or `[` `]` zooms it) |
| `Z` | zoom out to the whole Earth / back to the spacecraft |
| `O` / `P` | orbit path / solar panel line on, off |
| `Esc` | main menu |

Satellite commands act on the built-in simulator only (Sandbox). With the real simulator,
commands come from mission control, as they should; the bar then says so.

**With someone in the headset**, all of this stays on the laptop's screen, drawn over the
picture the headset sees (it never shows inside the headset): the control bar, the status
panel, the Views panel with the satellite camera's corner picture, the speed bar and the help
card. A second person can click any button or press any key to run the simulation for the
person in the headset: pause, change the speed, open the panels, point the satellite, switch
views, test a fault or go back to the main menu. Only the camera belongs to the headset, so
dragging and scrolling don't move the view; `V` and `F` move the person in the headset to the
same viewpoints instead. The laptop's status panel (`H`) and the headset's
info pad (`X`) are switched separately. In the Unity editor, click the Game view once so it
gets the keyboard.

### In the headset (Quest or any OpenXR headset)

Walk around the spacecraft for real, or fly with the **jetpack**.

| Control | Does |
|---|---|
| **MENU button (left controller)** | **the VR menu**: what every control does, and a button for every action |
| Left stick | jetpack: fly forwards / back / sideways |
| Right stick | left/right snap turn, up/down jetpack up / down |
| `A` / `B` | open the next panel / the antenna (or free a jam) |
| **Left wrist** | turn it towards you, as if checking a watch: **the info pad** pops out of it |
| `X` / `Y` | info pad on / off / next speed: the computer's steps, 0.5× → 1× → 2× → 5× → 10× → 30× → 60× → 120× → 300×, then round again |
| Left grip | pause |
| Right / left trigger | body axes / camera line (in the VR menu: press the button you point at) |
| Right grip | whole Earth / back to the spacecraft |
| Right stick click | satellite camera on / off: its picture pops out of your **right wrist** when you look at it |
| Left stick click | orbit path on / off |

- **VR menu.** It opens in front of you, in the main menu's style, with four pages: *Controls*
  (both controllers explained), *Satellite* (open / fold, pointing, jams, and the data source,
  like the computer's `M`), *Time* (pause, slower / faster, skip, start again, and one button
  for each of the computer's nine speeds) and *Views* (satellite camera and its zoom like `[`
  `]`, whole Earth, orbit path, helper lines, the view frame like `L`, the computer's viewpoints
  like `V` / `F`, and the info pad). With the controllers it does everything the computer's keys
  and buttons do. Point a controller at a button and pull the trigger. The bottom row has *Back
  to start*, *Main menu* and *Close*. A reminder of the MENU button shows for the first seconds.
- **Viewpoints.** *Next viewpoint* and *First viewpoint* put you where the computer's camera
  angles are (behind and below like the reference picture, from the side, from above, from
  below, from ahead, wide), turned to face the spacecraft; the far ones come in a little so you
  stay inside the jetpack's flight zone. `V` and `F` on the laptop do the same for whoever is in
  the headset.
- **Space gloves.** Your hands are suit gloves (built in code, `VrHands`): the fingers close
  with the grip, the index finger with the trigger, the thumb when it rests on a button.
- **Info pad (left wrist).** A small wrist computer sits on the left sleeve, with four lights
  for slide 17's four questions. Turn the wrist towards your face, as if checking a watch, and
  the pad pops out of it, upright in front of the wrist so the glove never covers it: the four
  questions as lit tiles, the time, the data source and position, and the speed bar along the
  bottom (point the right controller at it and hold the right grip to slide). Lower the arm or
  turn the wrist away and it folds back in. While the live link is weak, the wrist screen's rim
  blinks amber (red when lost) and the controller buzzes once. `X` turns the pad off and on;
  it stays folded while the VR menu is open. How far the wrist has to turn, the delays and the
  pad's size are on the `VrWristPad` component.
- **Satellite camera (right wrist).** The right sleeve has a matching wrist computer. While the
  satellite camera is on (right stick click, or *Views > Sat camera*), its little screen shows
  the live picture; turn the right wrist towards you like a watch and the picture pops out,
  about 18 cm across, with how wide the view is, the ground it covers, how far off nadir it
  points, a cross at the boresight and, when zoomed out, the real 44 km view as a box. Zoom
  with *Camera zoom in / out* on the VR menu's *Views* page. It replaces the screen that used
  to float over the right controller and cut through the glove (`VrWristCamera`).
- **Jetpack.** It speeds up and slows down smoothly and rumbles the controller. You hear a quiet,
  low puff of gas only while the jets change your speed (setting off, stopping, turning);
  gliding at a steady speed is silent. Settings > Jetpack sound turns it off. The flight zone
  is a cylinder around the spacecraft: 6 m in radius, from 3 m below your starting height to
  3.5 m above. Near the edge a cyan grid appears and the jets stop there (walking is never
  blocked). A line of text shows your height against the satellite. The numbers are on the
  `VrJetpack` component.
- **Messages.** What each command did is shown low in front of you for a few seconds.

### Laptop mode: the headset with its controllers off (`K`)

`K` (or the main menu's Settings) puts the controllers down, so whoever wears the headset runs
everything from the laptop. The mouse pointer follows your gaze: right-click opens the VR menu on
the laptop's screen, look at a button and left-click it.

- **The laptop in the headset (`J`).** Lay a controller flat against each side of the laptop,
  level with the `A S D F` row, and press `J`: a drawing of the laptop (a Legion 7 16") lies
  exactly over the real one, in the VR menu's style (a see-through navy deck and lid with cyan
  rims, every key labelled). The keys the simulation uses are cyan, the flight keys amber, and
  any key you press glows white, so you can find the keys without taking the headset off.
  `Ctrl` + arrows (`Ctrl` + `Shift` + `↑` / `↓` for height, `Ctrl` + `[` `]` to turn) fine-tune
  it, `Ctrl` + `J` runs a five-key test that corrects it, `Shift` + `J` hides it.
- **Its screens.** The satellite camera's picture (`C`) goes on the laptop's screen, the VR menu
  opens over it, and the status panel stands beside it in a second screen's frame. Either side
  of the picture the screen shows the flight keys, and where you are: height and distance
  against the satellite, tilt and roll, and a horizon like an aircraft's.
- **Flying with the keys.** You stay seated at the laptop and fly around the spacecraft; the
  drawn laptop and its screens come with you, so the real keys never leave your fingers.

  | Key | Does |
  |---|---|
  | `W` / `S` | forward / back |
  | `A` / `D` | slide left / right |
  | `E` / `Q` | up / down |
  | `←` / `→` | turn left / right |
  | `↑` / `↓` | tilt up / down |
  | `Shift` + `←` / `→` | roll left / right |
  | `X` | level out: undo the tilt and the roll, keep the heading |
  | `Enter` | flight keys on / off |

  Forward is the way you face at the laptop, and it tilts and rolls with you, so you can fly
  any way round the spacecraft, along and around all three axes. Moves and turns speed up and
  slow down smoothly, inside the jetpack's flight zone (its grid, puffs and height line too).
  While the flight keys are on, `S` and `←` / `→` fly instead of pointing the panels at the Sun
  and skipping a minute: the VR menu's *Satellite* and *Time* pages still do both, and `Enter`
  gives the keys back. `V` / `F` still jump to the viewpoints. When the controllers come back on
  you level out by yourself, as the sticks fly upright. The speeds are on `VrKeyFlight`.
- **Without a headset.** `F9` (or `` ` ``) previews the headset's view on the laptop: the mouse
  looks around and the same keys fly, handy for trying it out.

You start about 3 m behind and to the left of the spacecraft, facing it. It floats with
its centre at 1.45 m, so you look slightly down at the cameras' side and up at the top.

## Satellite camera, whole Earth and orbit path

- **Satellite camera (`C`).** What the DragonEye imagers see: a camera on the camera face
  looking along the boresight (+Z), flight direction at the top of the picture. It starts
  45° wide so you can tell where you are; zoom in as far as the real field of view, about
  5.1° (the two imagers together cover a 44 km wide strip from 500 km). A box in the middle
  marks that real view while you are zoomed out. At the real zoom the picture is soft: the
  8192-pixel Earth map has about 5 km per pixel, and the real view is 44 km wide. In the
  headset the picture is on your right wrist (see above).
- **Whole Earth (`Z`).** The Earth becomes a 1 m globe, north up, with the spacecraft going
  round it and the Moon at its true distance (30 m away on this scale; zoom out with the
  wheel). The orbit height, the Earth, the Moon and the day/night line are to scale. Only the
  spacecraft is drawn bigger (it would be a speck) and marked with a yellow dot. In the
  headset the globe floats where the spacecraft was, and you can walk around it.
- **Orbit path (`O`, on by default).** One full orbit, worked out from the spacecraft's
  position and velocity at that moment, so the line always passes through it. It is a glowing
  cyan line: bright ahead, a fading trail behind, violet inside Earth's shadow, with an amber
  dot where the eclipse starts and another where it ends.
- **Solar panel axis (`P`, on by default).** One long orange line out of the back of the
  spacecraft, along the direction the deployed solar array faces (body −X). It is the solar
  panels' version of the camera boresight line: point it at the Sun for full power. The
  status panel's "Panels in sun?" row gives the matching numbers.

The on-screen display (status panel, control bar, messages and the Views buttons) uses the
main menu's style: navy panels with a cyan border, cyan headings, amber for warnings. It is
drawn by `HudStyle`.

The satellite camera and the whole-Earth view cannot be on together; choosing one closes the
other. These views are built when the scene starts, so there is nothing to rebuild.

## The info panel answers slide 17's four questions

*Is it tumbling?* (body rate), *Is the camera facing Earth?* (degrees off nadir),
*Are the wings in the sun?* (eclipse, and how squarely each panel's cells face the Sun,
read from the model itself), *Did the antenna come out?* — plus the time, where it is
(latitude/longitude) and the link health. On the computer it is the status panel at the top
left (`H`); in the headset it is the info pad on the left wrist, where each question gets a
green, amber or red light and a one-word answer.

## The spacecraft model

This model is drawn by default. Settings > Satellite model switches to the course ICD's
rectangular 6U CubeSat (`CubeSatModel`, built at run time with these same materials, and the
same dish on its zenith deck); the EOS SAT-1 parts then stay in the scene, hidden.

| | |
|---|---|
| Envelope | 1390 × 1130.3 × 821 mm (published), 178 kg |
| Body | a rhombic prism: long diagonal 1390 mm along Y (the two tips), short diagonal 1130.3 mm along X, 821 mm deep along the camera axis; sides 896 mm, corners 78.2° at the tips and 101.8° front and rear |
| Camera face (+Z, towards Earth) | two DragonEye imagers on the long diagonal, two small gold cups, two magnetometer booms |
| Tips (±Y) | white fine sun sensors, front and back |
| Rear faces | the two solar panels, stowed flat on the faces either side of the rear ridge (−X) |
| Top (−Z) | separation ring, two star cameras, and the folding dish antenna at the solar-panel end (see below) |

Body axes follow the course: +X flight direction, +Y solar-wing axis (the long diagonal),
+Z camera boresight. The positions and sizes on the camera face were measured on the
project's reference picture (EOS SAT-1 with its panels closed) by fitting the model to it
through the picture's perspective: corners, lens rims and booms line up to about 1% of the
picture's width. The rest comes from the exploded view and the published figures (EOS Data
Analytics, eoPortal, Wikipedia, satcatalog).

**Two things are not public, so they are design choices — tell me if the client knows better:**

- **How the panels deploy.** Here each panel swings out 39.1° about a hinge on the rear
  ridge, until the two form one flat array facing −X (the panels then span the Y axis, as
  the course's "+Y = wing axis" expects). "Point at the Sun" (`S`) turns that array to the
  Sun and keeps the cameras as close to Earth as it allows. Stowed, the cells already
  catch about 78% of the light when the rear faces the Sun.
- **The antenna.** The course simulator has a deployable antenna that can jam, but the real
  satellite shows none. It is drawn as a folding dish, as the client asked (see *The dish
  antenna* below). The course's two UHF tape elements are still in the parts list and the
  scene, hidden at run time; untick *Dish Antenna* on the spacecraft's `SatelliteView` to
  see them again.

**Changing the model.** Everything is in `Tools/eosat1_model.py`: run it to rewrite
`Data/eosat1_model.json`, then **EOSAT-1 > Build Demo Scene** again (the scene is rebuilt
from the file; your material tweaks are kept). `Tools/preview_model.py` renders the model
without Unity (`python3 preview_model.py --view three-quarter --deploy 1`), handy for
checking a change. The panel and foil textures come from
`Tools/make_spacecraft_textures.py` (cell layouts counted on the picture: panel −Y has 3
strings × 2 rows × 18 cells, panel +Y 3 × 3 × 14).

**The metal finish.** The body's gold foil (multi-layer insulation) is a metal surface, not a
painted one, so it looks the way the reference pictures show: gold that mirrors what is around
it, broken up by the foil's waves and wrinkles.

- *Textures, 2048 × 2048, one picture per 900 mm of foil* (0.44 mm a pixel, no visible
  repeats on a face): `mli_gold.png` is the foil's own metal colour (no shading painted in),
  `mli_gold_normal.png` its broad waves, soft wrinkles, puckered patches, a few folds and a
  fine grain, `mli_gold_mask.png` how metallic (R) and how glossy (A) each spot is: glossy
  where the sheet is smooth, duller in the puckers and folds. Remake them with
  `python3 make_spacecraft_textures.py --only foil`.
- *Something to reflect.* The scene has no skybox, so metal used to mirror black and looked
  like paint. `SpaceReflections` adds a reflection probe at the spacecraft that sees only the
  sky: the Earth below (clouds, night side, city lights), the atmosphere's glow, the Moon, the
  Sun and the stars. It redraws a few times a second (more when time is sped up), so the
  reflections follow the ground below, sunrise, sunset and eclipses; turning the spacecraft
  needs no redraw. The sky objects move to layer 29 so the probe can draw them alone (every
  camera still draws them). It needs **Realtime Reflection Probes** in Quality settings, now
  ticked (and switched on at start if not). Inspector settings on the *EOSAT-1 App* while
  playing: resolution, how often it redraws, and *Empty Sky*, the faint colour metal shows
  where it mirrors empty space.
- *Camera hoods and cups* use their own satin bronze (`hood`), metallic 0.95.
- *The solar panels are unchanged*: their faces, backs and edges have Environment Reflections
  turned off, so they look exactly as before.

Like all metal in space, a face that mirrors empty sky is dark and a face that mirrors the
sunlit Earth is bright; in the Earth's shadow everything goes dark, as it should.

### The dish antenna

A 0.5 m solid parabolic dish after the client's reference picture (a folding dish on a
gimbal): a centre strip and two side wings that fold up over it like a taco, on hinges along
the strip's edges. Bronze ribs on the back, rows of rivets on the face where the ribs sit, a
telescoping feed boom with a splash-plate feed at the focus (focal length 0.38 × the
diameter), and a small gimbal (foot, turntable, yoke) under it. The face is painted white,
as real space reflectors are: a shiny dish would focus the Sun onto its own feed.

- *Where:* on the top face (−Z), at the solar-panel end, between the separation ring and the
  rear ridge (gimbal at x = −340 mm), pointing away from the Earth when the cameras look
  down. Stowed, dish and gimbal make a block about 0.5 × 0.2 × 0.3 m; open, it clears the
  separation ring, the star cameras and the deployed solar panels.
- *Opening:* the wings swing out over the first 70 % of the way, then the boom slides out to
  the focus; folding runs backwards, so the boom is in before the wings close over it. The
  sandbox's antenna jumps straight from stowed to deployed, so the dish takes 6 seconds
  (real time) to unfold and you can watch it; a jump in time (scrubbing, Replay) snaps it.
- *Jammed* (`4`): one wing and the boom open, the other wing sticks part-way and shakes, with
  the red glow on it and **ANTENNA JAMMED** above the dish.
- *Settings,* on the spacecraft's `SatelliteView` (Inspector): *Dish Antenna* on / off, the
  mount point (body axes, metres), the diameter and the pedestal height. The dish itself
  (`DishAntenna`, added at run time) has the seconds to open and the folded angle.
- *Built by code* at run time (`Scripts/Unity/DishAntenna.cs`), so no scene rebuild is
  needed. Its face picture is `Resources/EosatDishReflector.png`
  (`python3 Tools/make_dish_texture.py`). `Tools/dish_model.py` builds the same shape in
  Python: `python3 preview_model.py --view top-rear --antenna 0.4` draws it half open,
  `--antenna 1 --jam` jammed, `--uhf` the old tape springs instead.

**Moving parts** are driven by `DeployableJoint` components (hinge axis + angle, captured
stowed pose) on the `Hinge …` objects under the spacecraft; `SatelliteView` moves them from
the data. A CAD import can reuse them: put the CAD panels under the same hinge objects.

## Data sources

Pick one on the **EOSAT-1 App** object (`Feed`), or press `M` while playing.

| Feed | What it is |
|---|---|
| **Sandbox** (default) | Built-in simulator flying the slide-23 orbit. Takes commands. No network. |
| **Replay** | A recording, one JSON object per line. Ships with `Data/eosat1_one_orbit.jsonl.txt`; also plays sessions recorded with the course's `vr_client_example.py` (set `Recording Path`). |
| **Tcp** | The live link on port 8100: `vr_stub.py`, the real simulator, or the mock stub below. |

The live link follows slide 24: socket reads happen on a background thread, unreadable
lines are skipped, unknown fields ignored, duplicates dropped, the clock may jump back
(saved-point reload), frames are interpolated at normal speed and shown as jumps when time
is sped up. Once a second the headset sends back a status line with the status word:

| Bits | Meaning |
|---|---|
| 0–3 | `RX_OK`, `PARSE_OK`, `RENDERING`, `DATA_FRESH` (15 = healthy; a frozen app drops `RENDERING`) |
| 8 | headset active |
| 9 | interpolating between frames |
| 10 | showing jumps (sim time sped up) |
| 11 | eclipse shown |
| 12 | antenna or solar panel jam shown |
| 13 | info panel shown |

### Testing the link without the course stub

`Tools/mock_vr_stub.py` is an unofficial stand-in for `vr_stub.py` (Python 3, no packages):

```
cd Tools
python3 mock_vr_stub.py                  # 1x, one frame a second, port 8100
python3 mock_vr_stub.py --speed 10       # sim time 10x: frames jump 10 s each
python3 mock_vr_stub.py --chaos --loop   # broken lines, garbage, duplicates, stalls, reloads
```

It prints the status lines it receives, decoded. In Unity set `Feed = Tcp`,
`Tcp Host = 127.0.0.1` (or the laptop's IP for a headset; same Wi-Fi, port 8100 open).

**On a standalone headset** you can change the link without rebuilding: create
`eosat1_link.json` containing `{"feed":"tcp","host":"192.168.1.20","port":8100}` and copy it
to the app's data folder, e.g.
`adb push eosat1_link.json /sdcard/Android/data/<your.package.name>/files/`.
Desktop builds also accept `-eosatFeed tcp -eosatHost 192.168.1.20 -eosatPort 8100`.

## Headset setup (OpenXR)

1. **Window > Package Manager > Unity Registry**: install **XR Plug-in Management** and
   **OpenXR Plugin**.
2. **Edit > Project Settings > XR Plug-in Management**:
   - *Windows* tab: tick **OpenXR**. Under **OpenXR > Enabled Interaction Profiles** add
     **Oculus Touch Controller Profile** (and **Meta Quest Touch Plus** for Quest 3).
   - *Android* tab (standalone Quest): tick **OpenXR** and the **Meta Quest** feature group,
     same interaction profiles.
3. **Quest Link from the editor**: in the Meta Quest Link PC app make it the active OpenXR
   runtime, connect the headset, start Link, press Play.
4. **Standalone build**: switch the platform to Android, then follow Meta's "set up Unity
   for Quest" checklist for the Player settings (IL2CPP, ARM64, minimum API level). The
   scene builder already turns on the Internet permission the link needs.

The rig uses Unity's built-in XR input, so no XR Interaction Toolkit is needed. You can
swap in the XRI "XR Origin" later if you want teleporting or grabbing.

## How the picture is built (and the conventions)

- **Axes (slide 21).** ECI is J2000, right-handed, Z through the North Pole. Body: +Z
  camera face, +X flight direction, +Y solar-wing axis. Quaternions `[x, y, z, w]`,
  body → ECI. Conversion to Unity happens in one file, `SimToUnity.cs`:
  vector `(x, z, y)`, quaternion `(−x, −z, −y, w)`. Checked numerically: when the
  spacecraft points at Earth, its camera face looks straight down.
- **Scale (slide 24, "cheat the distances").** The spacecraft is life size at the centre.
  Everything else is shrunk *around the viewer* (1 km → 1 m), which keeps every angle
  exact: the Earth fills the sky it would from 500 km, its edge 22° below the horizontal,
  the Sun and Moon 0.5° across. The Earth's surface is ~500 m away, far enough that your
  eyes read it as "very far".
- **View frame.** By default down is towards Earth's centre and forward is the flight
  direction, so you ride behind the spacecraft with the planet under your feet. `L`
  switches to fixed ECI axes for checking conversions.
- **Sun, eclipse, Moon, Earth.** The Sun lights the spacecraft from the direction in the
  frame and fades out in Earth's shadow (`in_eclipse`, or the exact sunlit fraction when
  the source sends one); the Earth keeps its own day/night terminator, city lights, sun
  glint and a limb glow, so during an eclipse you see the night side with a bright rim.
  The Earth turns by sidereal time (with precession to J2000); the Moon is placed from a
  low-precision ephemeris and lit by the Sun, so it shows the right phase. Earthshine lights
  the Earth-facing side.

## What I had to assume (please check against `VR_INTERFACE_ICD.pdf`)

| Topic | Assumed |
|---|---|
| ECI frame | J2000. If the simulator uses TEME/true-of-date, set `Space > Eci Convention = OfDate` (0.36° difference). |
| Second wing | `deploy.wing_py` (the slides only show `wing_my`). `wing_my` is the panel on the −Y side. |
| Velocity | optional `orbit.vel_eci_km_s`; if absent it is worked out from positions. |
| Status line | `{"type":"status","status_word":15,"last_seq":...}`; field names are a guess. |
| Sun pointing | the sandbox's "point at the Sun" turns the deployed array (−X) to the Sun, as described above. |

If any of these differ, it's a one-line change; send me the ICD and I'll match it exactly.

## Files

```
EOSAT1/
  Scripts/Core/     plain C#, no Unity: maths, time & ephemeris, orbit, JSON, frame parser,
                    FrameTimeline (interpolation/jumps), TcpFeedClient, JsonlReplay, SandboxSim
  Scripts/Unity/Menu/  MissionControlMenu (the menu and its screens), MissionControlRoom (the room),
                    MenuKit (quads, text, buttons), MenuSettings (remembered choices)
  Scripts/Unity/    EosatApp (conductor), SpaceScene (Earth/Sun/Moon/stars placement),
                    SatelliteView + DeployableJoint, DishAntenna (the folding dish),
                    CubeSatModel (the course's 6U CubeSat option), InfoPanel, DesktopControls,
                    DesktopHud (control bar, tooltips, help card),
                    VrRig, VrHands (space gloves), VrMenu (headset menu and messages), VrJetpack,
                    VrKeyFlight (flying with the laptop's keys), LaptopMarker (the laptop drawn
                    in the headset, and its screen), VrPreview (the headset's view on the laptop),
                    VrWristPad (the info pad on the left wrist), VrWristCamera (the satellite
                    camera on the right wrist), SpeedSlider,
                    ViewDirector (satellite camera, whole Earth, panel axes, buttons), OrbitPathView,
                    SpaceReflections (the sky the spacecraft's metal mirrors),
                    HudStyle (the on-screen display's look),
                    InputShim, SimToUnity, ProceduralMeshes, FaceCamera
  Editor/           EosatSceneBuilder (the EOSAT-1 menu; builds the spacecraft from the parts list)
                    EosatMenuTools (menu scene helpers; Play starts at the main menu)
  Resources/        EosatScreen.shader (the satellite camera screen in the headset), EosatSuit.shader (gloves),
                    EosatDishReflector.png (the dish's face)
  Shaders/          Planet, Atmosphere, SunGlow, Stars, UnlitColor, GlowAdditive, GridFloor, HudText
                    Room, UiPanel, MapScreen, ConsoleScreen (main menu)
  Textures/         earth_day, earth_night, moon; panel_a/panel_b (+ _mask), mli_gold (+ _normal, _mask)
  Data/             eosat1_model.json (the spacecraft), eosat1_one_orbit.jsonl.txt (5,671 frames),
                    bright_stars.txt
Tools/
  eosat1_model.py               the EOS SAT-1 parts list (writes Data/eosat1_model.json)
  preview_model.py              renders the parts list without Unity, with the dish
  dish_model.py                 the folding dish, the same shape as DishAntenna.cs
  make_dish_texture.py          the dish's face picture (Resources/EosatDishReflector.png)
  make_spacecraft_textures.py   solar panel and gold-foil textures (--only panels / --only foil)
  eosat_physics.py              reference physics (same formulas as the C#)
  make_one_orbit.py             regenerates the one-orbit recording and runs physics checks
  mock_vr_stub.py               TCP stand-in for vr_stub.py, with --chaos
  make_textures.py              Earth, night lights, Moon, stars; geo_data.py holds the geography
  make_earth_maps.py            the 8K Earth day and night maps from satellite imagery
```

## Credits and limits

- EOS SAT-1 figures: EOS Data Analytics, eoPortal, Wikipedia, satcatalog. Geometry fitted
  to the project's reference picture and exploded view. Internal parts are not modelled
  yet.
- Earth maps are 8192 × 4096: the day side (land, sea and ice, no clouds), a water mask for
  the sun glint, and the city lights for the night side. They are Solar System Scope's Earth
  textures (solarsystemscope.com/textures, CC BY 4.0, based on NASA imagery), put together by
  `Tools/make_earth_maps.py`. `make_textures.py` still writes the older drawn maps, so run
  `make_earth_maps.py` after it if you regenerate everything. On a standalone Quest, lower
  the two textures' Max Size to 4096 if memory is tight.
- Named stars (to about magnitude 3) are at their real J2000 positions; fainter stars are
  random filler, denser along the Milky Way.
- Sun and Moon: Astronomical Almanac / Vallado low-precision formulas (Sun ~0.01°,
  Moon ~0.3°). Earth's shadow: conical umbra/penumbra (Montenbruck & Gill).
- The sample orbit is the course's slide-23 timeline flown in a morning sun-synchronous
  orbit (descending node 09:43, β = 31°) on 2026-08-20 from 12:00 UTC; the Sun direction at
  12:30:12 matches the sample frame on slide 20.

## Troubleshooting

- **Compile errors**: paste them to me (see the note at the top).
- **Gloves sit at an odd angle on the controllers**: select *Player Rig* while playing and turn
  them with *Left Tweak* / *Right Tweak* on the `Vr Hands` component, then tell me the numbers
  (or untick *Space Gloves* on `Vr Rig` to get the plain blocks back).
- **The info pad opens too easily, or is hard to open**: select *Player Rig* while playing and
  change *Open Facing* (how squarely the wrist must face you) and *Open View Angle* on the
  `Vr Wrist Pad` component; *Pad Scale* makes the pad bigger or smaller. Tell me the numbers
  that feel right and I'll make them the defaults.
- **A message about missing files after building**: the `Textures` and `Data` folders must
  sit next to `Scripts` inside the EOSAT1 folder.
- **Pink materials**: the scene was built before URP was active, or with another pipeline.
  Use **EOSAT-1 > Reset Materials and Rebuild**.
- **Plain white Earth or spacecraft**: same fix; it also happens if the textures were added
  after the first build.
- **Gold foil looks dark everywhere, like before**: the reflections are not being drawn. Check
  *Edit > Project Settings > Quality > Realtime Reflection Probes* is ticked for the level in
  use, and that the Hierarchy shows *Spacecraft Reflections* while playing. If you rebuilt the
  scene with **Reset Materials**, the materials come back from the parts list as they should.
- **Something renders in one eye only**: tell me which object; all custom shaders are
  written for single-pass stereo, but it is the first thing to check on a new headset.
- **Headset can't connect**: same Wi-Fi as the laptop, laptop firewall allows inbound
  TCP 8100, and prove it with `vr_client_example.py` (or `mock_vr_stub.py`) first.
- **"InvalidOperationException ... UnityEngine.Input"**: not from these scripts
  (they support both input systems); check other scripts in the project.
