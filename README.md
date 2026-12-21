# HandHunt

Hand-tracked games for Android, built with Unity 2021.3.45f2 and MediaPipe (Hand Landmarker).
It is a lean rebuild of the `DuckHunt` prototype with the same mechanics, rewritten code and original art.

- **Bird Game**: aim with your palm. Open your hand to reload, then close it into a fist to shoot.
- **Finger Sequence**: touch your thumb to the index, middle, ring and pinky fingertips in order, against the clock.
- **Space Scout**: Neuroblast's endless space runner. You fly the alien up and down by raising and lowering your palm within your calibrated reach, dodging planets and collecting stars. See [Space Scout](#space-scout).

## Project layout

| Path | What it is |
| --- | --- |
| `Assets/HandHunt/Scripts/Tracking/HandTracker.cs` | Webcam → GPU transform → async readback → MediaPipe on a worker thread |
| `Assets/HandHunt/Scripts/Tracking/HandInput.cs` | Cursor (calibration + 1€ filter), open palm / fist, thumb-touch detection |
| `Assets/HandHunt/Scripts/Tracking/HandPose.cs` | Landmark geometry (palm center, finger bend, thumb distances) |
| `Assets/HandHunt/Scripts/Tracking/NdkCamera.cs`, `YuvConverter.cs` | Native Camera2 path: Android camera C API from C#, Burst YUV-to-RGBA converter |
| `Assets/HandHunt/Scripts/Tracking/CpuAffinity.cs` | Pins tracking threads to the fast CPU cores |
| `Assets/Plugins/Android/AndroidManifest.xml` | Unity's default manifest plus the OpenCL declarations for the GPU backend |
| `Assets/SpaceScout/` | Space Scout, ported from `proj/games/Space Scout`: its scene, scripts, art and sounds |
| `Assets/HandHunt/Scripts/Game/SpaceScoutHost.cs` | Loads and unloads the Space Scout scene inside HandHunt |
| `Assets/HandHunt/Editor/SpaceScoutSetup.cs` | Assembles the Space Scout scene from the copied project scenes (menu **HandHunt → Space Scout**) |
| `Assets/BroAudio/`, `Assets/TextMesh Pro/` | Space Scout's audio library and TextMeshPro resources |
| `Assets/HandHunt/Scripts/Game/` | Bird game and finger sequence |
| `Assets/HandHunt/Scripts/Art/Art.cs` | All sprites, drawn in code at startup (there are no image files) |
| `Assets/HandHunt/Scripts/App.cs` | Menu, calibration, camera preview, status |
| `Assets/HandHunt/Resources/` | `hand_landmarker.bytes` model and the camera blit shader |
| `Assets/HandHunt/Editor/ProjectSetup.cs` | Regenerates the scene and Android settings, and builds the APK (menu **HandHunt**) |
| `Assets/HandHunt/Editor/PipelineCheck.cs` | Headless check of the camera transform + MediaPipe against a still photo |
| `Assets/HandHunt/Editor/ModelBench.cs` | Compares model bundles and input sizes: speed, error and jitter under camera noise |
| `Assets/HandHunt/Settings/` | URP (2D renderer) trimmed for mobile: no HDR, MSAA, lights, shadows or post-processing |
| `Assets/Plugins/Android/*.gradle` | Gradle templates from DuckHunt. Required, because MediaPipe's OpenCV needs `libc++_shared.so` |
| `Packages/com.github.homuler.mediapipe` | MediaPipe Unity Plugin 0.16.3 runtime: Android arm64 + Windows editor libraries only |

All tuning values are Inspector fields on the components under the `HandHunt` object in `Assets/HandHunt/Scenes/Main.unity`.

## How tracking works

1. **By default** the native camera (Android Camera2) runs at 640×480, 30 fps, and every other frame is tracked. Its frames are converted on the CPU, rotated upright, mirrored (selfie view) and scaled to 640 px, straight into the buffer MediaPipe reads.
2. **With the Unity camera** (**Settings → Camera source**), each frame is instead transformed on the GPU in one shader pass and read back asynchronously into that buffer, with no copies. A one-time probe detects the GPU's row order, so MediaPipe always receives an upright image.
3. A background thread runs the Hand Landmarker in VIDEO mode on the newest frame only. Stale frames are dropped, so latency cannot build up.
   - **Backend auto-tuning:** on the first run on a device, the tracker cycles live frames through each candidate: GPU and NNAPI on Android, plus XNNPACK CPU with 4, 3 and 2 threads. It times the frames that have a hand in view and keeps the fastest by median. It remembers the choice for that device and app version.
   - Same model and results on every backend; only speed differs.
   - The stats line shows the chosen backend, and **Settings** shows every candidate's timing. **Settings → Retune** measures again.
4. **Aim** uses the palm center (wrist + 4 knuckles), which barely moves when the hand opens or closes. It goes through the reach calibration, then a 1€ filter (steady when still, responsive when moving).
5. **Gestures** use MediaPipe's 3D world landmarks after a light 1€ filter. Each finger's bend is measured in degrees, so detection works at any hand angle. Hysteresis and 2-frame confirmation remove flicker.
6. **Shots** aim where the cursor was just before the hand started closing, so the fist motion doesn't drag the aim off target.

### Target device: Lenovo TB331FC (Xiaoxin Pad 2024)

The tablet has a Snapdragon 685 (4× Cortex-A73 + 4× A53), an Adreno 610 GPU, and a 1920×1200 **90 Hz** display.

- Rendering runs at **45 fps**: the 90 Hz refresh divided evenly, so every frame is shown for exactly two refreshes. 60 fps on a 90 Hz panel would alternate between one and two refreshes and judder. Set **Max Frame Rate** on the App component to 90 for full refresh.
- Android frame pacing and incremental GC are on. Sustained-performance mode is a switch in **Settings**.
- Large transparent sprites (hills, clouds) use tight meshes, so the weak GPU skips their empty pixels.
- UI texts are rebuilt only when their content changes. The camera preview has its own canvas and updates at the tracking rate.

### Why the full model, at 960 px

Measured with `ModelBench` on a test photo, in the CPU Editor (phone numbers will differ, but the ratios hold):

- The **lite landmark model** is ~45% faster (5.1 vs 9.2 ms), but it jitters ~1.8× more (0.64% vs 0.35% of palm length) and sits 3.8% of a palm length off the full model.
- The **lite palm detector** can't be used with the Tasks API (its file lacks the normalization metadata). The detector only runs when the hand is lost anyway, so it barely affects the steady-state cost.
- MediaPipe's **default CPU path runs single-threaded**: 8.5 ms, the same as XNNPACK with 1 thread. **XNNPACK with 4 threads takes 4.1 ms**, with identical landmarks. The plugin's `BaseOptions` was extended with an `XNNPACK` delegate and a thread count for this.
- **960 px input** gave the lowest jitter (0.44% vs 0.61% at 640) and error for an arm's-length hand, at nearly the same inference time. The landmark model always works on a 224×224 crop, so a sharper source image means a sharper crop.
- **Lower resolution doesn't speed MediaPipe up.**
  - Tracking took 3.8 to 5.0 ms from 960 down to 320 px, with no trend.
  - Accuracy fell: landmark error vs a full-resolution reference was 0.5% at 960, 1.3% at 640, 1.6% at 480 and 3.1% at 320.
  - Far hands were lost more often.
  - The only saving is readback size: 2.0 MB per frame at 960, 0.9 MB at 640.
- **Monochrome doesn't work.**
  - On gray input the palm detector never found the hand, even in a close-up.
  - If the hand is found in color first, tracking on gray holds it in only 44% of frames (74% in color), with about 3× the error.
  - MediaPipe rejects single-channel (GRAY8) images, so a gray image would have to be expanded back to RGB anyway. That leaves no saving.
  - Run it yourself with `ModelBench -sections mono`.

## Building

From the Unity menu: **HandHunt → Build Android APK** (output: `Builds/HandHunt.apk`).

Or from the command line:

```
Unity.exe -batchmode -quit -projectPath . -buildTarget Android -executeMethod HandHunt.EditorTools.ProjectSetup.SetupAndBuild
```

In the Editor you can play with a webcam. When no hand is visible the mouse is used: click to shoot. Press **C** to calibrate.

## Performance settings (in game)

**Settings** in the top bar opens a panel. Every row applies live, shows its current state, and is remembered on the device. The Inspector fields on the Hand Tracking, Hand Input and App components are only the defaults.

**Defaults:**
- Camera 640x480 30fps > 640
- Camera source native
- Model Full
- Tracking every other frame
- Cursor prediction off
- Fast cores only on
- GPU input readback
- Sustained mode on

When the defaults change, `HandTracker.DefaultsVersion` is bumped. Devices then forget their saved choices for these settings once, so the new defaults apply.

| Setting | What it does |
| --- | --- |
| **Camera** | Cycles through `HandTracker.CameraModes`: camera resolution, frame rate, and the size passed to MediaPipe ("1280x720 30fps > 960"). Recalibrate after switching between 16:9 and 4:3; the field of view changes. |
| **Camera source** | **Unity** uses WebCamTexture, a GPU blit and a GPU-to-CPU readback. **Native** uses Android's Camera2 API through `libcamera2ndk`/`libmediandk`, called straight from C# (`NdkCamera`). Its YUV frames are converted on the CPU into MediaPipe's buffer by a Burst-compiled converter (`YuvConverter`), which rotates, mirrors and scales in one pass. No GPU round trip. With Native, latency is measured from the sensor exposure, so it is higher than the Unity path's figure but more honest. |
| **Model** | **Full** or **Lite** landmark model (`Resources/hand_landmarker_lite.bytes`: the same palm detector, lite landmarks). Lite is faster per frame, with more jitter. It is swapped in without stopping tracking. |
| **Tracking** | **Every other frame** halves the tracking cost and adds one camera frame of delay. Cursor prediction hides most of that delay. |
| **Cursor prediction** | Draws the cursor ahead along the hand's velocity. **Auto:** by the age of the tracking data plus one display frame. **Strong:** 50 ms more, for the camera's own delay that the Unity path can't measure. The stats line shows the current lead. |
| **GPU input** | **Direct** hands the camera texture straight to MediaPipe when the GPU backend is in use: no readback, no re-upload. A 1-pixel async readback acts as a GPU fence before MediaPipe reads the texture. It needs the GPU backend; otherwise the row says why it is inactive. |
| **Fast cores only** | Pins the tracker's thread to the fast CPU cores, chosen by max frequency, ncnn's rule. MediaPipe's executor and XNNPACK threads are created from that thread and inherit the pinning. |
| **Sustained mode** | Android's sustained-performance mode. It can cap clocks on some devices; the row says if the device doesn't support it. |
| **Retune backends** | Measures GPU, NNAPI and XNNPACK again. The timings are listed at the bottom of the panel. |

**OpenCL for the GPU backend:** `Assets/Plugins/Android/AndroidManifest.xml` declares `libOpenCL.so`. Since Android 12, apps can't load the vendor OpenCL library without that declaration. TFLite's GPU delegate then quietly fell back to its slower OpenGL path.

**Crash guards:** the native camera, direct GPU input and the GPU/NNAPI backends are new native code on each device.
- Each one is "on trial" until it has worked for a few seconds or frames.
- If the app stops during a trial, the next launch leaves that path out and says so in the status line. A crash in one of them therefore can't repeat on every launch.
- **Retune** re-includes left-out backends. The other paths can be switched on again in **Settings**.

**Checks:** **HandHunt → Check YUV Converter** verifies the native camera's rotation and mirror math against plain image rotations, for all 8 cases.

## Space Scout

Neuroblast's Space Scout, ported from `proj/games/Space Scout` with its gameplay, art, sounds and HUD unchanged. Only the controller is replaced: the palm's height within the calibrated reach drives the alien.

**How it plugs in**
- It is its own scene, `Assets/SpaceScout/Scenes/SpaceScout.unity`. HandHunt loads it additively from the menu and unloads it as a whole when you leave, so nothing stays behind.
- While it runs, HandHunt's camera is off: the game sizes and places everything from `Camera.main`. HandHunt's top bar, stats and preview stay on top.
- 2D physics stepping is on only while it runs. Its hits and pickups are 2D triggers; HandHunt itself keeps 2D physics off.
- The game's **Restart** reloads only its scene, and **Main menu** returns to HandHunt's menu.

**What was changed from the original**
- **Input** (`SpaceCoupler`): instead of the Neuroblast controller (`GameCoupler`), it sends `HandInput.Cursor.y` through the same 0–1 single-axis event. That value already includes the reach calibration, the 1€ filter and cursor prediction. `PlayerPID` and its PID motion (the `com.neuroblast.controllers` package, referenced from `proj/games/common`) are unchanged.
- **Hand lost:** if no hand is seen for 0.75 s, the game pauses itself, like the controller's forced pause. It resumes when the hand returns. Reach calibration also pauses it.
- **Settings** (`SpaceSettings`): a plain stand-in for the Neuroblast settings SDK page, with the same members and the original defaults. The selectors are Inspector fields on the scene's **Settings** object. The leaderboard is kept in PlayerPrefs.
- **Singletons** (`GameManager`, `SoundManager`, `PauseController`, `Leaderboard`): moved from Space Scout's menu scene into the game scene. They no longer use `DontDestroyOnLoad`, and they initialize before the gameplay objects.
- **Not ported:** Space Scout's own menu, the Neuroblast device stack (`~NBDEVICES`, `InstanceGuardian`) and the SDK's settings and audio-settings pages.

**Re-importing:** `Tools/port_spacescout.py "<Space Scout project>" "<HandHunt project>" --apply` copies the game scene, the menu's system objects' dependencies and the scripts, keeping GUIDs. It refuses to copy if any GUID collides. **HandHunt → Space Scout → Build Space Scout scene** then assembles the scene, adds the tags `enemy`, `star`, `shield`, `gun` and `fireball`, and registers it in the build.

## AI tooling

### Unity MCP

[MCP for Unity](https://github.com/CoplayDev/unity-mcp) lets an AI assistant drive the open Editor: scenes, components, console, builds and play mode.

- The Unity side is the `com.coplaydev.unity-mcp` package in `Packages/manifest.json`. It is pinned to `v10.3.0` to match the server version. The bridge starts when the Editor opens. To see its status, open **Window → MCP for Unity → Toggle MCP Window** (Ctrl+Shift+M).
- The server is `.mcp.json`, which a Claude Code CLI session started in this folder picks up. It runs `uvx --from mcpforunityserver==10.3.0 mcp-for-unity`. The Claude desktop app already has the same server configured globally. When you upgrade, change both versions together.
- The package pulls in the 3D and 2D physics modules. The game uses neither, so both are set to never step: **Auto Simulation** is off in `DynamicsManager.asset`, and 2D **Simulation Mode** is `Script`. No physics work runs per frame.

### graphify

[graphify](https://pypi.org/project/graphifyy/) keeps a knowledge graph of the code in `graphify-out/`. `GRAPH_REPORT.md` is the overview and `graph.html` is an interactive view. Claude Code uses it before reading files.

- **Installed for this project only:**
  - the `/graphify` skill in `.claude/skills/`;
  - the rules section in `CLAUDE.md`;
  - `PreToolUse` hooks in `.claude/settings.json`, which point searches and reads at the graph.
- `.graphifyignore` leaves out Unity output and binaries. It also excludes MediaPipe's generated protobuf code and P/Invoke stubs, which would otherwise make up most of the graph.
- After code changes, rebuild the graph locally (AST only, no LLM, about 10 s):
  ```
  graphify update .
  ```
- Query it:
  ```
  graphify query "thumb touch finger"
  graphify explain "HandTracker"
  graphify path "BirdGame" "HandTracker"
  ```
- The communities are unnamed ("Community N"). To name them and add the docs, run `/graphify .` in Claude Code; that step uses the LLM.
