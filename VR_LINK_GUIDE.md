# Connecting Unity to the EOSAT-1 simulator: a step-by-step guide

This guide shows how to use `Assets/Scripts/VRLinkClient.cs` to drive the satellite, Earth and Sun in the GNG1103 Unity project from live simulator data over TCP. It follows the smo-vr/1 interface (`VR_INTERFACE_ICD.pdf`) and the kit README.

The data flows like this:

```
vr_stub.py or smo-simulator  ──TCP 8100, one JSON line per frame──►  VRLinkClient.cs  ──►  Satellite / Earth / Sun
                             ◄──── status line once a second ─────
```

---

## What you need

- The Unity project `GNG1103_F2026/Unity Project/GNG1103`
- Python 3.8 or newer, to run `vr_stub.py` (it uses only the standard library, so there is nothing to `pip install`)
- The kit files in `vr_server/` in this repo (also in `GNG1103_F2026/GNG1103_F2026/`): `vr_stub.py` (ICD issue 2: state on 8100, power on 8102, requests on 8104), `vr_test.py`, `vr_client_example.py`, `sample_vr_frames.ndjson`, `sample_vr_power.ndjson`
- For the headset: the laptop and the headset on the **same Wi-Fi network**

---

## Part A: Set up the scene (do this once)

1. **Open the project** in Unity and open the scene that contains your satellite, Earth and Sun objects.
2. **Create a manager object.** In the Hierarchy, right-click and choose **Create Empty**. Name it `VRLink`.
3. **Add the script.** With `VRLink` selected, click **Add Component** and choose **VRLinkClient**.
4. **Assign your scene objects** in the Inspector under *Your scene objects*:
   - **Satellite**: your EOSAT-1 model
   - **Earth**: your Earth sphere
   - **Sun**: your Sun object
   - **Sun Light** (optional): your Directional Light. The script aims it from the Sun and dims it during eclipse.
5. **Stop CsvPlayback from fighting the live client.** Drag the object that has your **CsvPlayback** component into **Csv Playback To Disable**. The live script turns CsvPlayback off when it starts. If you skip this step, the two scripts both move the same objects and the scene jitters.
6. **Check the scale.** *Km Per Unit*, *Sun Distance Units* and *Earth Texture Offset Deg* mean the same as in CsvPlayback. Copy your CsvPlayback values across so the scene looks the same.
7. **Set your team name.** Under *Status line*, set **Team Name** (for example `T07`). The instructor console and the stub show this name.

---

## Part B: Test offline from the JSON file (no network)

Use this to check the scene before you touch the network.

1. Copy `sample_vr_frames.ndjson` into `Assets/` and **rename it to `sample_vr_frames.json`**. Unity does not import `.ndjson` files. (This copy is already in `Assets/`.)
2. On `VRLink`, set **Source** to `NdjsonFile`.
3. Drag `sample_vr_frames.json` into **Ndjson File**.
4. Press **Play**. The green timing panel above the satellite should say `playing file sample_vr_frames`, and the satellite should start tumbling.
5. **Check your work.** After about t = 1200 s, the satellite is nadir-pointing, so **imager alignment** should read about **1.000**. If it reads about −1, the model's imager face is upside down.

---

## Part C: Go live against the stub on the same PC

1. **Start the stub.** Open a terminal in `vr_server/` (in this repo) and run:
   ```
   python vr_stub.py
   ```
   It should print `smo-vr/1 stub serving story 'loop'  TCP 0.0.0.0:8100 ...`.
   Use `python3` on macOS or Linux.
2. **Check that the server is reachable** before you blame Unity. In a second terminal, run:
   ```
   python vr_client_example.py --team T07
   ```
   You should see lines like `#12  12:00:12  alt 509.1 km ...`. Press **Ctrl+C** to stop it.
3. **In Unity**, on `VRLink`:
   - **Source** = `Tcp`
   - **Host** = `127.0.0.1`
   - **Port** = `8100`
4. Press **Play**. The green timing panel above the satellite should show:
   - `VR link: connected to 127.0.0.1:8100  [vr-stub]`
   - `frames` going up by 1 each second
   - the mission phase, AOCS mode, wing state and antenna state
5. **Check the stub's terminal.** Every 5 seconds it prints a table. Your client should show as `OK` with `word=0x000F` or higher, plus your team name.

### Faster or different stories

| Command | What it does |
|---|---|
| `python vr_stub.py --speed 10 --rate 10` | 10× faster with smooth frames, good for watching the whole LEOP story |
| `python vr_stub.py --story nominal` | skips launch and early orbit: wings out, nadir-pointing from the start |
| `python vr_stub.py --replay sample_vr_frames.ndjson --speed 5` | replays the sample file over TCP |
| `python vr_stub.py --chaos` | sends bad lines, stalls and duplicate frames on purpose |

Run `--chaos` before demo day. The client should keep running: `bad lines` goes up, but it never crashes or freezes.

---

## Part D: Run it on the headset

This project is set up for **PC VR**: OpenXR on Windows, with Meta Quest Touch controller profiles. The Quest connects to the PC with **Quest Link** (cable) or **Air Link**, and Unity runs on the PC. The stub and Unity are on the same machine, so **Host stays `127.0.0.1`**.

1. Connect the Quest to the PC with Link or Air Link, and open the Meta Quest Link app on the PC.
2. **Make Meta the OpenXR runtime.** In the Meta Quest Link app, go to **Settings → General → OpenXR Runtime** and set it as active.
3. In Unity, open **Edit → Project Settings → XR Plug-in Management**. On the **Windows** tab, **OpenXR** must be ticked. Under **OpenXR**, the **Meta Quest Touch Plus** (or Touch Pro) controller profile must be listed. Both are already set in this project.
4. Start the stub with `python vr_stub.py`, then press **Play** in Unity. The scene shows in the headset.
5. **Confirm the link** in the stub's terminal. Your team should show `OK`.

### Running the app on another computer than the stub

If the stub runs on a different laptop, use that laptop's IP as **Host**. To find it, run `ipconfig` on Windows and look for the *IPv4 Address*, or run `ipconfig getifaddr en0` on macOS. Allow Python through that laptop's firewall on **Private** networks (TCP ports **8100–8101**).

### Connecting to the real simulator in the cyber range

Everything stays the same except the host: use the simulator machine's IP. The simulator must be started with `./start.sh --public`, because its default mode only accepts connections from the same machine.

### Standalone Quest (Android) build

This needs extra setup that isn't in the project yet:

1. Add the **Android** tab in XR Plug-in Management with OpenXR enabled.
2. Set **Player → Android → Internet Access = Require**.
3. Set **Host** to the laptop's IP address.

---

## Part E: The VR views (onboard and orbit cameras, info panel, Sun/Earth lines)

### Set it up (one click)

1. Open **SampleScene**.
2. Click **Tools → EOSAT-1 → Set Up VR Views In Open Scene**. This:
   - creates **VR Rig**, a single headset camera with two viewpoints
   - creates **Satellite Info Panel**, the three info panels floating around the satellite
   - creates **Sun-Earth Indicators**, dotted lines to the Sun and the Earth
   - turns off your old `3D` camera, the satellite's `Camera`, and `CameraManager` (SwitchCamera), so they don't fight the rig. Nothing is deleted. Re-tick them in the Inspector to bring them back.
3. Press **Ctrl+S** to save the scene.

### The two views

- **Onboard (fixed camera).** You sit inside the satellite and move and turn with it. You look out of the imager face (body +Z), which points at Earth once the satellite is nadir-pointing. You can look around **180°**:
  - Turning with the stick or mouse stops at ±90°.
  - In the headset, the back half is a dark dome ("inside the spacecraft"), because a real head can't be stopped from turning.
  - Head movement is ignored, so your eye stays exactly at the camera point.
- **Orbit (outside camera).** You float **10 units** from the satellite. You can go all the way around it (**360°**), up and over, and zoom from 3 to 40 units. The info panels show in this view.

### The three info panels

In the orbit view, three panels float around the satellite and turn to face you. Each has its own colour strip:

| Panel | Where | What it shows |
|---|---|---|
| **Position & Attitude** (blue) | left of the satellite | ECI position **r** and velocity **v** (with magnitudes), latitude/longitude/altitude, the **quaternion** q body→ECI [x, y, z, w], body rates and the tumbling flag, AOCS mode and pointing, Sun and Earth directions in body axes, Earth rotation (GMST), imager alignment |
| **Events & Satellite** (yellow) | right of the satellite | mission phase and mode, sunlight/eclipse, ground contact, **+Y / −Y solar wing** state and % deployed, **antenna** state (and what its switch reports), solar-array angle, and the **breakpoint list** (past events greyed out, the next one highlighted with "in N s"). With live data this becomes a **live event log**. |
| **Timing & Playback** (green) | above the satellite | connection / file, playing or paused, speed, tumble fast-forward, mission time and end time, a progress bar, the next breakpoint, UTC, and for live data the simulator speed, seq/tick and frame counters, plus the latest message (for example "Jump to: Antenna deployed") |

- **X** / **I** hides or shows all three panels.
- **1**, **2** and **3** on the keyboard toggle the position, events and timing panels one at a time.
- In the Inspector (**Satellite Info Panel**) you can move them (*Side Gap*, *Top Panel Height*, *Side Panel Angle*) or resize them (*Units Per Pixel*, the panel pixel sizes).

### Controls

| Action | Quest controllers | Keyboard / mouse (no headset) |
|---|---|---|
| Switch onboard ↔ orbit view | **A** (right) | **E** |
| Orbit around / look around | right thumbstick | hold **right mouse** and drag, or **WASD** |
| Zoom in/out (orbit view) | left thumbstick up/down | mouse wheel, or **Q / Z** |
| Sun and Earth dotted lines on/off | **B** (right) | **L** |
| Info panels on/off (all) | **X** (left) | **I** (or **1 / 2 / 3** for one panel) |
| Recenter | left thumbstick click | **C** |

Everything also works without a headset: press **Play** and the Game view behaves like a normal camera.

### Things you can tweak in the Inspector

- **VR Rig → VRViewRig**:
  - *Orbit Distance* (default 10), *Start View*, *Onboard Max Angle* (90 = a 180° view)
  - *Onboard Look Axis Local*: which face of the box the onboard camera looks out of
  - *Show Blinder*, *Hide Satellite In Onboard*
- **Satellite Info Panel**:
  - *Height Above Satellite*, *Units Per Pixel* (panel size), colours
  - *Show In Onboard View*
- **Sun-Earth Indicators**:
  - colours, *Line Width*, *Dash Length*, *Show Labels*, *Label Distance*
  - *Show*: whether the lines start on or off

---

## Part F: Playback, breakpoints, tumble comfort and language

Run **Tools → EOSAT-1 → Set Up VR Views In Open Scene** again to add these parts. It adds a **PlaybackController** to the `VRLink` object and a **Tumble Comfort Warning** object. Then press **Ctrl+S**.

### Time control and breakpoints (file playback)

Speed, skips and breakpoints control the file playback. Set **VRLink → Source = NdjsonFile**, with `sample_vr_frames.json` or a recording made from the real simulator. With live TCP data the simulator owns time, so these buttons only show a message. To speed up live data, restart the stub with `--speed`.

| Action | Quest controllers | Keyboard |
|---|---|---|
| Pause / play | **Y** (left) | **Space** |
| Faster / slower | right trigger / left trigger | **=** / **-** (or numpad + / -) |
| Skip forward / back 60 s | right grip / left grip | **→** / **←** |
| Next / previous event (breakpoint) | flick left stick right / left | **N** / **P** (or Page Down / Page Up) |
| Restart | — | **R** |
| Pause menu (resume, settings, keybinds, main menu) | left menu button (≡) | **Esc** |

Speeds go 1, 2, 5, 10, 30, 60, 120, 300 sim-seconds per real second. The default is 30. You can change the list in *Speed Steps* on VRLink.

**Breakpoints are found automatically.** When the file loads, the script compares each frame with the one before it and records these events:

| Time in the sample file | Event |
|---|---|
| T+0:00:00 | start of the recording, tumbling starts |
| T+0:05:00 | phase BOOTLOADER_OPS, detumble mode |
| T+0:08:05 | tumbling stops |
| T+0:10:00 | phase LEOP, **antenna deployed** |
| T+0:14:00 | contact with Iqaluit |
| T+0:15:00 | attitude control NOMINAL (nadir acquisition) |
| T+0:21:40 / 0:22:10 | **+Y solar wing** deploying / deployed |
| T+0:23:20 / 0:23:50 | **−Y solar wing** deploying / deployed |
| T+0:24:10 | solar arrays start tracking the Sun |
| T+0:25:00 | phase COMMISSIONING |
| T+0:33:00 / 1:06:40 | **eclipse** begins / ends |
| T+0:45:00 | phase NOMINAL |
| T+1:11:40 – 1:20:00 | imaging slew, target tracking, slew back |
| … | ground station contacts |

**Next event** lands **10 s before** the event (*Breakpoint Lead Seconds*), so you see it happen. The panel shows "Jump to: …", then "EVENT: …" when it happens. The info panel always shows the next event and how far away it is.

Options on VRLink:
- **Pause At Each Event**: stops playback at every event, like a debugger breakpoint.
- **Include Mode / Eclipse / Contact Events**: untick any you don't want to stop at.
- **Custom Breakpoints**: add your own moments (time in seconds, plus an English and a French label).

### Tumble comfort (motion sickness)

When the satellite turns faster than **1 °/s** (*Tumble Rate Threshold* on VRLink), the following happens automatically:
- The **background blurs**, using URP Depth of Field.
- A **red vignette pulses** around the edge of the view, and the image takes a red tint.
- A **warning card with a big "!"** floats 1.2 m in front of you and **flashes red**. It reads "TUMBLING DETECTED / CULBUTE DÉTECTÉE" and shows the current rate.
- File playback **speeds through the tumble at ×10** (*Tumble Speed Multiplier*, so 5 or 10 as you prefer). With live data the card says it is waiting for the satellite to stabilise.

Everything fades out when the rate drops below 0.8 °/s. On the **Tumble Comfort Warning** object you can turn off *Comfort Mode*, *Blur Background* or *Red Vignette*, and change the flash speed and colours.

The card stays sharp because it is an opaque card 1.2 m away, and the blur only starts at 2.5 m. The blur and vignette need post-processing on the VR camera, which the setup menu turns on.

### English / French

Choose the language with the **LANGUAGE** button on the intro screen. It switches every piece of text: the three info panels, event names, the warning card, and the SUN/SOLEIL and EARTH/TERRE labels. In French, numbers use a decimal comma. The choice is remembered for the next run.

Simulator codes such as phase and mode names (LEOP, NOMINAL, DETUMBLE) stay as they are, because operators use them in both languages. Deployment states are translated (REPLIÉ, EN DÉPLOIEMENT, DÉPLOYÉ, COINCÉ).

All text lives in `Assets/Scripts/Loc.cs`, one line per phrase, so it's easy to correct a translation.

---

## Part G: The intro screen (StartingScreen)

The app now starts on an intro screen: a platform on a space station high above the Earth, with a menu console.

### Build it (one click)

1. Open **Assets/StartingScreen.unity**.
2. Click **Tools → EOSAT-1 → Build Intro Screen In Open Scene**. This adds:
   - **Earth and Moon**: a huge textured Earth filling the lower view ahead (the same Earth material as the simulator scene) and the Moon behind the title, under the simulator's starfield. The indoor "BackgroundMesh" from the URP template is hidden, and the overhead light is made brighter and wider.
   - **Clean deck**: the free *3D Scifi Kit Starter Kit* (in `Assets/Creepy_Cat`) gives the platform a sci-fi floor and **railings all round**, and nothing else, so the view stays clear. The platform's hidden walls stop you from leaving. All of the kit's materials are converted from Built-in to URP (no pink). If something is still pink, import `Assets/Creepy_Cat/3D Scifi Kit Starter Kit HD - URP.unitypackage`. The station built from simple shapes is switched off. Set `includeShapeStation = true` in `IntroScreenBuilder.cs` to bring it back.
   - **Menu console**: the big **EOSAT-1 SIMULATOR** title and these buttons:
     - **START**: loads the simulator.
     - **DATA**: switches between **LIVE (TCP)** and **RECORDED FILE**.
     - **TUTORIAL**: opens a placeholder panel with a quick reference and **BACK**.
     - **LANGUAGE**: English ↔ Français.
   - **Walking and pointing** on your XR Origin (*PlatformLocomotion*, *MenuPointer*).
   - **Build Settings**: StartingScreen first, then SampleScene.
3. Press **Ctrl+S**, then **Play**.

Running the menu item again rebuilds only the objects whose names start with **"EOSAT Intro"**. Your own objects aren't touched.

### Controls on the intro screen

| | Quest | Desktop |
|---|---|---|
| Walk on the platform | left stick | WASD / arrows |
| Turn | right stick (45° snaps) | hold right mouse + drag |
| Point and select | aim the controller laser, pull the trigger | left click |
| Start / tutorial / back | buttons | Enter / T / Esc |

The platform's low walls stop you from walking off the edge.

### What the menu choices do

- **DATA: RECORDED FILE**: the simulator plays `sample_vr_frames.json`, with pause, speed and breakpoints.
- **DATA: LIVE (TCP 127.0.0.1:8100)**: the simulator connects to `vr_stub.py` or the real simulator. Start the server first. To use another host, change **Host** on the *EOSAT Intro - Main Menu* object, or on VRLink.
- The choice and the language are remembered for next time.
- Pressing Play directly in SampleScene (without the menu) still uses VRLink's Inspector settings.
- In the simulator, the **left menu button (≡)** or **Esc** opens the pause menu: **RESUME**, **SETTINGS** (tutorial, language), **KEYBINDS** (every control, VR or keyboard) and **MAIN MENU** (back to the intro screen). Point and pull the trigger, or left click. A recorded file pauses while the menu is open. Language is now chosen on the intro screen, so the **F** key no longer switches it.

---

## What the status line reports

The script sends this line once a second (ICD §7):

```json
{"type":"status","team":"T07","status_word":15,"state":"OK","seq_ack":1812,"fps":72.0,"text":"Unity headset"}
```

| Bit | Value | Set when |
|---|---|---|
| RX_OK | 1 | at least one frame has arrived |
| PARSE_OK | 2 | the last line parsed |
| RENDERING | 4 | Unity's `Update()` ran within the last second |
| DATA_FRESH | 8 | the newest frame is less than 2 s old |
| DEPLOY_SHOWN | 16 | wing or antenna models are assigned |
| FRAMERATE_OK | 32 | the frame rate is at least 90% of *Target Fps* |

Bits 1 + 2 + 4 + 8 = **15** means healthy. To stop sending the line, untick **Send Status**. The line is optional.

---

## Optional: show the deployments

- **Wings.** Pose each wing **deployed** in the editor, then drag it into **Wing Plus Y** or **Wing Minus Y**. The script rotates each wing about **Wing Hinge Axis Local** by the *Stowed Angle* when the wing is stowed, and sweeps it out as `fraction` goes from 0 to 1 (about 30 s). If a wing folds the wrong way, flip the sign of its stowed angle or change the hinge axis.
- **Antenna.** Put a deployed-antenna model in **Antenna Deployed Model** and an optional stowed version in **Antenna Stowed Model**. The script shows whichever matches `antenna.deployed`.

---

## Using the data in your own scripts

Other scripts can read the newest frame:

```csharp
public VRLinkClient link;   // drag the VRLink object in

void Update()
{
    VRState f = link.LatestFrame;
    if (f == null) return;                       // nothing received yet
    bool dark = f.sun.in_eclipse;
    string phase = f.mission.phase;              // e.g. "LEOP", "NOMINAL"
    bool talking = f.mission.in_contact;         // e.g. draw a beam to f.mission.ground_station
    float altKm = f.orbit.alt_km;
}
```

`link.IsConnected` and `link.ConnectionInfo` tell you the link state, for example to show it on a wrist menu.

---

## Troubleshooting

| What you see | Likely cause and fix |
|---|---|
| `no connection (... refused ...)`, retrying | The stub isn't running, or the port is wrong. Start `vr_stub.py` and check that **Port** = 8100. |
| `connect timed out` on the headset | The headset can't reach the laptop. Check the same Wi-Fi network, the IP address and the firewall (Part D steps 1–2). Some campus networks block device-to-device traffic. If so, use a phone hotspot. |
| Connected, but `frames` stays at 0 | You connected to the WebSocket port 8101. TCP is **8100**. |
| `bad lines` goes up slowly | This is normal under `--chaos`. The client skips these lines. |
| The scene jitters or jumps between two poses | CsvPlayback is still enabled. See Part A step 5. |
| Earth is in the wrong place, or the satellite faces away from it | The axis conversion is already done for you, so check the model's own axes. Body +Z (the imager) must be the model's local **+Y** in Unity. Imager alignment should be about 1.000 once nadir-pointing. |
| The satellite moves in steps | Turn on **Interpolate**, or run the stub with `--rate 10`. At `--speed` above 10, the script snaps on purpose (ICD §3). |
| Error: `server speaks 'smo-vr/2'` | The server uses a newer protocol version, so the client refuses to run (ICD §4). Ask for an updated script. |


## Direction lines, ground stations and the onboard panels

- **Sun / Earth / ground station lines** (B on the right controller, or L): yellow to the Sun, blue to the Earth, green to the ground station.
  - The blue Earth line hides itself in the onboard view (untick *Hide Earth Line Onboard* on SunEarthIndicators to keep it).
  - The green line only appears while the satellite is in contact. It ends on a pulsing marker at the station, labelled with the station name and CONNECTED. The events panel also shows a green CONNECTED tag.
  - Station positions are in the **Ground Stations** list on the SunEarthIndicators component (name, latitude, longitude). If the simulator reports a station that isn't in the list, the Console says so; add a row for it.
- **Info panels in the onboard view** switch to a cockpit layout around your eyes: position on the left, events on the right, timing above, with the view straight ahead left clear. Adjust it with the *Onboard view layout* settings on SatelliteInfoPanel.

## Ground track map (4th panel)

A world map panel under the satellite (below straight ahead in the onboard view). Key **4** toggles it on its own; X / I toggles all panels.

- **White arrow**: where the satellite is now, pointing the way it is heading. The header line shows its latitude, longitude and altitude.
- **Orange line**: the expected track for about the next orbit; **blue dashes** where it will be in eclipse.
- **Grey dashes**: where it has been in the last 90 minutes.
- **Shaded area**: the night side of the Earth.
- **Blue dots**: ground stations (from the SunEarthIndicators list). The connected one turns green, with a line to the satellite.

With a recorded file, the past and expected tracks come from the recording itself. With live data, the past track builds up as frames arrive, and the expected track is predicted from the current position and velocity. The map image is taken from the Earth model's material. If your texture doesn't start at -180° on its left edge, set *Map Lon Offset Deg* on the GroundTrackMap component.

## Satellite model (EOSAT1-Assembly-FIXED)

At Play, **SatelliteModel** puts the EOSAT-1 model (`Assets/EOSAT/Resources/EOSAT1-Assembly-FIXED.prefab`) on the Satellite object and hides the placeholder cube (its collider stays).

- The solar panels fold out with `wing_py` / `wing_my` (0 % stowed → 100 % deployed), and the antenna swings out when it deploys (part-way if JAMMED). The prefab's **HingeDeployer** components do the turning; SatelliteModel sets how far open each one is.
- In the sample recording: antenna at T+0:10:00, +Y panel at T+0:21:40, −Y panel at T+0:23:20.
- The model's long axis (camera end) is lined up with body +Z (toward the Earth when nadir pointing) and its panel sides with body ±Y. If it looks wrong, add **SatelliteModel** to the Satellite object yourself and change *Model Forward* / *Model Up*, tick *Swap Panels*, or change *Body Length* (size in scene units).
