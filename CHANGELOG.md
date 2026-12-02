# Changelog

## v0.3.3-preview — 2026-12-01

- **Updates no longer leave the game on an earlier engine**: RecompLauncher (and an update by hand) replaced the launcher but kept the converted game with the engine libraries it was converted with, so players on v0.3.2 still ran v0.2's engine (no trigger strength). The conversion now writes `Output\anykyty\PlayroomNative.runtime`; when the runtime differs, Play (launcher or `--play`, with a progress window) converts the game again first. Saves and trophies stay.
- **The "DLSS SDK - DO NOT DISTRIBUTE" text is gone**: it comes from NVIDIA's development `nvngx_dlss.dll` (RecompLauncher users had it), which always draws it. Play now finds that DLL (`DlssProfiles.ContainsWatermark`) and offers to download NVIDIA's release DLL from NVIDIA's own GitHub (`NVIDIA/DLSS`, `lib/Windows_x86_64/rel`), checks its NVIDIA signature and that it has no watermark, and keeps the development one as `nvngx_dlss.development.dll` (`DlssFix.cs`).
- **Memory mode** (Advanced → Memory): Performance maps the game's memory up front as before; Saving maps it when first used (up to ~6 GB less RAM, `KYTY_DIRECT_MEMORY_PAGES=demand`); Automatic saves on PCs with 16 GB or less. The default stays Performance until Saving has more testing.
- **Performance recordings for bug reports** (Advanced → "Record performance", `0015-frame-times-memory-log.patch`): every frame time (`frames.txt`, `KYTY_FRAME_TIMES`) and a memory line every 10 s (`[kyty-memory]`: private bytes, working set, video memory against its budget, host-visible memory). When the game closes the launcher writes `report.txt` (PC, settings, frame pacing, memory; no folder paths) and shows it. `PlayroomNative.exe --report <folder>` writes it again; `Tools/frame_stats.py` sums up recordings for development.

## v0.3.2-preview — 2026-12-01

- **Trigger strength "Off" from RecompLauncher works**: slider values stored with decimals (`0.0`) were not read, so the game used full strength. All sliders read decimals now.
- **Updates from the launcher** (`Updater.cs`): About → Updates and a sidebar button; downloads the release package, checks GitHub's SHA-256, installs it over the folder without touching Output (saves, trophies, converted game) or the settings, restarts and refreshes the game. Hidden with RecompLauncher, which updates the game itself.
- The log notes when the game turns the motion sensor on and off (`[pad] port N motion sensor on/off`), for an automatic tilt later.
- AnyKyty stays at `334040173f`: the 2026-12-01 upstream (`0f365fc`) measured slower in Astro's Playroom (73% of the time at 58-60 fps against 90%).

## v0.3.1-preview — 2026-12-01

- **Trophies**: a Trophies page in the launcher (icons, names, dates, progress) and a PS5-style trophy notice over the game in every launcher language (`Toast.cs`, `0013-trophy-notice.patch`); `_trophy` is kept by RecompLauncher updates; a record with CRLF line ends no longer stops the game.
- Tips and curiosities on the Play page.
- Xbox pads: Back + R3 tilt mode, fine haptics off by default and faint ones left out (`0014-tilt-toggle-haptics-gate.patch`).
- Xbox pads and keyboard/mouse are not fully smooth in motion sections yet; a motion-sensor controller is recommended.

## v0.3.0-preview — 2026-12-01

- **New launcher**: a full-window launcher with a sidebar (Play, Graphics, Controls, Advanced, About), in English,
  Italian, Russian, French and Spanish, in a window or full screen (F11), with your own game's art as the background
  (read at run time from your converted game or dump, never shipped), sliders for vibration and triggers, your
  graphics card's abilities on the Play page and the Xbox controller tips.

- **DualSense speaker audio** over USB and Bluetooth, with haptics over the same Bluetooth connection, by
  [miomjon](https://github.com/miomjon) (pull request #4, `0010-dualsense-speaker-hotplug.patch`).
- **Controller hot-plugging on Windows**, also by miomjon. Controllers can connect after startup, reconnect during
  play, and take over player 1 when connected or used (launcher: "The controller last connected or used is player 1").
- **Adaptive trigger strength** (`0011-trigger-strength.patch`, launcher "Trigger effects", `ANYPS5_TRIGGER_STRENGTH`):
  Off, Weak (33%), Medium (66%), Strong (100%), set with a slider from 0 to 100. The PS5 has the same setting ("Trigger Effect
  Intensity") and its default is **Medium**; PlayroomNative used to send every effect at full strength, so triggers
  pushed back much harder than on a console (reports: "vibrate like they are going to explode", and the gacha machine
  trigger "would not squeeze all the way" / R2 did not work there). The new default is Medium. Off turns the effects
  off and works out the trigger state from the trigger's travel, as for other controllers. Xbox trigger rumble follows
  the same percent. `ANYPS5_TRIGGER_LOG=1` prints each trigger effect and state for bug reports.
- **Gacha capsules break on R2 again** (silver and gold ones too): a feedback effect from position 0 reported
  "pushing" on an untouched trigger, so the game never saw a new hit; a vibration effect from position 0 reported
  "firing" the same way. Both now need the trigger moved (8 of 255), as KytyPS5 found for the same game
  (KytyPS5/KytyPS5#1132). Diagnosed with the new `ANYPS5_TRIGGER_LOG=1`, which also logs each L2 / R2 press depth.
- **NVIDIA GTX cards**: hardware ray tracing stays off (the driver would run it in software, far too slowly); ray
  tracing is computed in the game's shaders, as on cards without ray tracing.
- **Touchpad swipe on Xbox and other pads** (`0012-stick-touchpad-swipe.patch`, `ANYPS5_STICK_TOUCH`): hold Back and
  flick the left stick; the finger starts in the middle of the touchpad and follows the stick. Back alone is still the
  touchpad button.
- **Vibration sliders**: "Vibration" (every controller) and "Xbox pad haptics" (the DualSense's fine haptics on other
  pads' motors, default 20) are sliders in the launcher and in RecompLauncher.
- **Tilt angle** for Back + right stick and the mouse is now in the launcher (10-90 degrees, default 45).
- **Hardware ray tracing on/off** in Advanced (`KYTY_NATIVE_RT=0` computes ray tracing in shaders on any card).
- **Clearer notice for cards without DLSS**: the game runs normally on AMD, Intel and older NVIDIA cards with its own
  antialiasing; only DLSS needs an NVIDIA RTX card.

## v0.2.6-preview — 2026-11-30

- **Tilt that works without a DualSense** (`Source/anykyty-patches/0009-held-tilt-trigger-rumble.patch`). Xbox
  controllers (One, Series, 360) and most other pads have no motion sensor. Holding **Back** and pushing the right
  stick now sets the controller's angle and keeps it while the stick is held, with the accelerometer leaning too:
  before, only the turning speed was sent with gravity straight down, so the game saw the pad level again at once
  (report: the robot on the zip line did not lean). The mouse holds its tilt the same way. Tested with an Xbox One
  controller and the mouse.
- **Softer vibration on Xbox and other pads**: the DualSense's audio haptics, which the game plays almost all the
  time, rumbled their motors hard; off a DualSense they now reach the motors at 30% (`ANYPS5_HAPTICS_RUMBLE`). The
  game's own rumble keeps full strength, and Xbox triggers vibrate only for vibration effects.
- Also brings v0.2.5-preview (withdrawn before publishing, see below): NVIDIA DLSS by @miomjon, DLSS only on NVIDIA RTX,
  AMD FSR 2 and 3 coming soon, R2 weapons and the jetpack with any controller, microphone choice, and more.

## v0.2.5-preview — withdrawn (2026-11-30)

_Withdrawn before it was published: it was still building when the zip-line tilt and the Xbox vibration fixes were
ready, so it was replaced by v0.2.6-preview, which has everything below plus those fixes. Its tag was removed._

- **NVIDIA DLSS Super Resolution** on NVIDIA RTX cards, contributed by [miomjon](https://github.com/miomjon/PlayroomNative-DLSS):
  the game's own TAA pass is replaced by DLSS, fed with the game's motion vectors, depth and camera jitter; the HUD
  and the map stay at full resolution. Modes Quality, Balanced, Performance, Ultra Performance (scene sizes set by
  checked game patches, `Source/patches/PPSA01325-dlss-*.toml`). Patches `0005`–`0007`.
- **Fix that makes DLSS start at all** (`0008-cuda-before-guest-arena.patch`): NVIDIA's DLSS runs on CUDA, and
  `cuInit` failed with out of memory once AnyKyty had reserved every free address below 0xFC00000000 for the PS5
  memory map (`vkCreateDevice` with `VK_NVX_binary_import` returned `VK_ERROR_INITIALIZATION_FAILED`). CUDA now starts
  first, while the range below 512 GB (where the game maps memory at fixed addresses, from 0x300000000) is held.
  Tested on an RTX 5080: "Super Resolution evaluation succeeded", 60 fps.
- DLSS only where it can run: on graphics cards other than NVIDIA RTX the choice is greyed out and the game's own
  antialiasing is used (otherwise the lower DLSS scene size would show without the upscaler). The launcher says so in
  bold: "DLSS needs an NVIDIA RTX card. AMD FSR 2 and 3 are coming soon!"
- **AMD FSR 2 and 3 are coming soon**, for every graphics card (AMD, Intel and NVIDIA), from the same motion vectors
  and depth DLSS uses.
- RecompLauncher downloads `nvngx_dlss.dll` from NVIDIA's GitHub for RTX players (shared `nvidia.dlss` input, into
  `runtime\dlss`). It is never in the package.
- **NVIDIA Frame Generation is not offered yet**: it is in the code (miomjon's Streamline integration) but DLSS-G
  does not start in AnyKyty (`NGX create feature failed 0xbad0000b`) and switches DLSS off with it. Developers can
  try it with `PLAYROOM_FRAME_GENERATION_EXPERIMENTAL=1`.
- Also brings the v0.2.4-preview changes, built but not published on their own: R2 weapons (the minigun) fire with
  any controller, motion with Back + right stick or the mouse, touchpad swipes with the mouse captured, microphone
  choice, and the v0.2.3 ones ("Compiling shaders" notice can be hidden, Big Picture full screen).
- AnyKyty updated to `334040173f` (2026-11-30, 29 commits after `2b1505e408`); patch application through a
  temporary git index (`Tools/anykyty_patches.ps1`).

## v0.2.4-preview — 2026-11-30

- **Fix: R2 weapons with controllers other than the DualSense** (report: the minigun aimed but never fired, with two
  different pads). The game asks for the DualSense's adaptive-trigger state ("fired" once the trigger passes the
  weapon's break point); only a real DualSense reported it, every other pad and the keyboard always said "off". It is
  now worked out from the trigger's travel and the effect the game set
  (`Source/anykyty-patches/0004-trigger-state-without-dualsense.patch`). A DualSense still reports its own.
- **Motion with any controller**: on controllers without motion sensors (Xbox and others), hold **Back** (View) and
  move the right stick to tilt, as in other PC ports (`Source/anykyty-patches/0002-stick-gyro.patch`,
  `ANYPS5_STICK_GYRO=1`, on by default). Back alone still presses the touchpad; DualSense, DualShock 4 and Switch Pro
  keep their own sensor.
- **Motion with the mouse**: new option (off by default) that makes the captured mouse also tilt the controller, with
  AnyKyty's own `ANYPS5_MOUSE_GYRO`, and a **Strength** setting (default 0.5, tester: full scale was too sensitive;
  `ANYPS5_MOUSE_GYRO_SCALE`, `Source/anykyty-patches/0003-mouse-gyro-scale-touch-key.patch`).
- **Touchpad swipes with the mouse captured**: hold the **Touchpad key** (Left Alt by default; Left Ctrl, Caps Lock or a
  mouse side button in the launcher) and move the mouse; the camera stays still meanwhile (`ANYPS5_MOUSE_TOUCH_KEY`,
  same patch). The free-cursor left-button drag works as before.
- **Microphone choice** in the launcher: the Windows default, or any microphone plugged into the PC (headset, webcam,
  DualSense on USB), passed as `ANYPS5_AUDIO_IN_DEVICE`. One that is missing when the game starts falls back to the
  Windows default.
- RecompLauncher: settings for motion with any controller and with the mouse, its strength, and the touchpad key.
- Also brings the v0.2.3-preview changes, which were built but not published on their own: the "Compiling shaders"
  notice can be hidden, Big Picture mode starts full screen, and the README explains how your copy is checked.

## v0.2.3-preview — 2026-11-30

- **The "Compiling shaders" box can be hidden**: new setting **Show the "Compiling shaders" notice in game** in the
  launcher (Advanced) and in RecompLauncher (`compileNotice`, environment `ANYPS5_COMPILE_NOTICE=0`). It hides only
  the small in-game box shown while new shaders compile; the short stutter it explains stays, and the full-screen
  progress at startup always shows. This is the first change to AnyKyty itself:
  `Source/anykyty-patches/0001-compile-notice-switch.patch`, applied by `Tools/build_anykyty.ps1` and carried in the
  package's `licenses/anykyty-patches/`.
- **RecompLauncher Big Picture mode starts the game full screen** (`RECOMPLAUNCHER_MODE=bigpicture`) when the window
  setting is "Windowed", so a controller player never needs F11. Desktop mode and the other window settings are
  unchanged.
- README: RecompLauncher and verified-developer badges (light and dark, as RecompLauncher's guide gives them); the
  game is listed in RecompLauncher.
- README: "Checking your copy" explains what RecompLauncher, PlayroomNative.exe and the conversion check, and why
  RecompLauncher's verified-copy badge (`dumps`, a Redump CRC32 of one disc image) does not apply to a PS5 dump folder.

## v0.2.2-preview — 2026-11-30

- **Dumps packed as .zar** (ZArchive), which take about 13 GB instead of more than 30 GB
  ([request](https://github.com/KakaoXI/PlayroomNative/issues)). `PlayroomNative.exe` accepts a single `.zar` of the
  dump folder (button **.zar...**, or `--prepare --game <file.zar>`), or a dump folder with `eboot.bin`, `sce_module`
  and `sce_sys` loose and the rest packed in a `.zar` beside them (also usable from RecompLauncher). The conversion
  copies eboot.bin, sce_module and sce_sys out of the archive with the new `runtime\zarextract.exe` (built on
  AnyKyty's own ZArchive and zstd libraries) and places the archive beside the game as `app0.zar`, which AnyKyty reads
  directly: a hard link when it is on the same drive, else a symbolic link (Windows developer mode), else a copy.
  An archive that keeps the game inside a subfolder is refused with an explanation.
  Tested: conversion from a `.zar`, from a mixed folder and from a plain folder, switching between them, with
  `AstroPlayroom.exe` byte-identical each time. Not yet played through with a full `.zar` of the game.
- **Fix: Convert in the launcher window** could fail at once with "Invoke or BeginInvoke cannot be called on a control
  until the window handle has been created" ([#1](https://github.com/KakaoXI/PlayroomNative/issues/1)). The
  conversion now starts once its window is shown. `--prepare` was not affected.

## v0.2.1-preview — 2026-11-29

- **Release packages built by GitHub Actions** (`.github/workflows/release.yml`): every tag builds AnyKyty and
  `PlayroomNative-<tag>-Windows-x64.zip` on a GitHub runner and attaches it to the tag's release, created as a draft
  until the package is tested. RecompLauncher then installs and updates from the published releases.
- **No build-machine folder names in the binaries**: `Tools/build_anykyty.ps1` compiles AnyKyty, including its
  separate Kyty core build, with `-ffile-prefix-map`, and `Tools/package_release.ps1` refuses a package that still
  contains the build folder, the user profile or the user name. (The v0.2.0 package, never published, had the build
  folder in 13 libraries.)
- Fonts are downloaded by the shared `Tools/get_fonts.ps1` (pinned commit, SHA-256 checked) for `install.ps1` and
  the package.
- Package checked for hidden dependencies: every DLL its 420 binaries import is in the package or part of Windows.

## v0.2.0-preview — 2026-11-29

- **Windows release package** `PlayroomNative-v0.2.0-preview-Windows-x64.zip` (about 180 MB, no game files):
  `PlayroomNative.exe` and a prebuilt runtime (AnyKyty `2b1505e408` built unmodified, MinGW runtime, game patches,
  keyboard/mouse profile, Noto Sans fonts) with license texts and `SOURCE.txt`. Unzip, choose your dump, Convert, Play:
  no Python, compiler or download needed. Made by `Tools/package_release.ps1`.
- **Conversion without Python**: `PlayroomNative.exe --prepare --game <dump>` and the Convert button use C# ports of
  AnyKyty's `unwrap_self.py` and of `prepare_eboot.py` (`Source/launcher/SelfUnwrap.cs`, `Prepare.cs`).
  `Tools/check_unwrap_port.ps1`: eboot.bin and both bundled modules come out byte-identical to the Python tools.
  Tested from the extracted package in a clean folder: conversion in 9 seconds, `AstroPlayroom.exe` byte-identical to
  the source build, same 418 libraries and app0 layout; the dump unchanged (same file count before and after).
- **RecompLauncher manifest** `recomplauncher.json` in the package (inputs, prepare, start, settings, saves, logs,
  exit codes), valid against RecompLauncher's schema. Not yet submitted to RecompLauncher.
- Not yet checked by a tester: starting the game from the package.

## v0.1.4-preview — 2026-11-29

- **Settings launcher `PlayroomNative.exe`** (`Source/launcher/PlayroomNative.cs`, built by `Tools/build_launcher.ps1`
  with the C# compiler that ships with Windows, so nothing has to be installed). A window with the dump folder and
  Convert / Update, resolution, window mode, frame-rate limit, VSync, upscaling, HDR, mouse speed, touchpad swipe,
  vibration, game language, overlay, shader-compiling mode, GPU and frame-time recording, plus Play, Saves and Logs.
  Settings in `PlayroomNative.settings.json`. Command line: `--play`, `--prepare --game <dump>` (progress lines,
  for RecompLauncher later), `--print-env`.
- `install.ps1` builds the launcher and points the desktop shortcut to it.
- Checked: settings file round trip, the environment for every option, invalid values ignored, a broken settings file
  reported, the window at 100 % scale. Not yet checked by a tester: starting the game from the launcher.

## v0.1.3-preview — 2026-11-29

- **AnyKyty updated** from `978fc506c8` (2026-11-28) to `2b1505e408` (2026-11-29): 57 upstream commits, among them
  fixes for GPU memory hooks and buffer budgets and performance work on the GPU command thread and shader tables.
  Tester run on the update (CPU Plaza and five worlds, about 3 minutes): no crash; median 60 fps, 86 % of
  30-frame windows at 55 fps or more; world loads 1–3 s as before.
- **Mouse camera**: sensitivity 2 → 4, linear response (`MouseCurve` 1), higher minimum tilt
  (`MouseDeadzoneOffset` 0.3) so slow movements always turn the camera, `MouseMaxSpeed` 1.5.
- **Touchpad swipe with the mouse**: the launchers set `ANYPS5_MOUSE_TOUCHPAD=1`; with the cursor free, holding the
  left mouse button and dragging swipes the touchpad.

## v0.1.2-preview — 2026-11-29

- **One-step installer**: `install.ps1` (or double-click `install.bat`) checks Git, Python, CMake and Ninja (offers to
  install only what is missing), finds and checks your dump, builds AnyKyty, downloads the Noto Sans font substitutes
  (pinned commit, SHA-256 checked), backs up the saves, converts the game and creates a desktop shortcut.
- `Tools/build_anykyty.ps1 -DownloadToolchain` no longer downloads a toolchain that is already extracted.
- README: roadmap (stability and native performance first, then a graphical launcher, then FSR / frame generation and
  DLSS / Reflex as licenses allow); stale mentions of the withdrawn read patch removed.
- AnyKyty is still unmodified; game patches unchanged.

## Withdrawn read patch — 2026-11-29

- An earlier `v0.1.2-preview` added an AnyKyty patch for world loading (one host handle per file, positional reads
  of up to 1 MiB; reads for entering GPU Jungle 108,288 → 24,235, busy disk time 10 s → 8 s). It crashed at start
  (heap corruption) and was withdrawn; its release was removed and the version number reused above. AnyKyty is
  unmodified again.

## v0.1.1-preview — 2026-11-29

- **PC-style keyboard and mouse controls**: `Source/input/anyps5-input.PPSA01325.ini` is copied beside the
  executable (WASD to move, mouse camera after pressing the middle mouse button or F7, Space to jump, left mouse
  to punch; table in BUILD.md). Checked that the game starts with the profile; the in-game button meanings still
  need a tester's confirmation.
- **Benchmark without a controller**: `Tools/bench_anykyty.ps1` boots the game with a scripted pad, picks CONTINUE,
  pans the camera in CPU Plaza and reports fps, slow chunks, long frames and every world load time
  (`Tools/bench_report.py`). Baseline measurements are still to be made.
- Tester report (keyboard and mouse): mostly 55–60 fps with occasional microstutter.

## v0.1.0-preview — 2026-11-28 — AnyKyty

- **Runtime is now [AnyKyty](https://github.com/simnJS/AnyPS5/tree/AnyKyty)** (commit `978fc506c8`): the AnyPS5
  relinker and system libraries with the Kyty graphics core in pipelined threads. Built on Windows with
  WinLibs GCC 15.2.0 r7 and LLVM 23.1.6 (`Tools/build_anykyty.ps1`).
- New `Tools/build_anykyty_game.ps1`: unwraps and prepares the dump's executables, relinks with the game patches and
  assembles `Output\anykyty`. New launchers `Tools/play_anykyty.bat` and `Tools/play_anykyty_measure.bat`.
- New game patch `silence_asserts` (assert reporter returns 0), replacing per-site workarounds for the physics
  NaN asserts.
- Preliminary results: CPU Plaza about 45–60 fps, GPU Jungle 60 fps in several sections with some drops,
  DualSense haptics working, no black flashes or audio distortion observed; freezes of a few seconds when worlds load.
- Removed the earlier runtimes and their scripts, configuration and source patches (AnyPS5's own Vulkan driver path and
  the Kestrel emulator), and the development logs that described them.

## 2026-11-28 — earlier work (summary)

- Dump extracted from the owner's debug package with Packwright (built from source).
- First runtime: AnyPS5 relinker with its own AGC → Vulkan driver. The game booted and was playable in CPU Plaza
  but ran at about 10 fps (CPU-bound graphics translation).
- Game patches written: real-time timestep (ported from Kestrel's patch data), physics assert continue.
- Evaluation runtime: the Kestrel emulator (KytyPS5 fork) reached 30–50 fps; Cooling Springs was completed there,
  but its single graphics thread, missing DualSense features and black flashes led to the move to AnyKyty.
