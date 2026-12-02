# Playroom VR

Experimental same-frame stereo PC VR port for **Astro's Playroom** (PS5, `PPSA01325`, `01.905.000`), built on [PlayroomNative](https://github.com/KakaoXI/PlayroomNative), [AnyKyty](https://github.com/simnJS/AnyPS5), and OpenXR.

> **No game files are included.** You must provide your own legally obtained, decrypted PS5 dump of Astro's Playroom (`eboot.bin` and `sce_sys`).

## Features

- **Same-Frame Stereo OpenXR VR:** True binocular stereo rendering with 6-DOF head tracking, asymmetric headset eye projections, and stereo-safe shader resolution (eliminating stereo execution stalls).
- **True Full-Resolution Per-Eye Rendering:** Runtime binary patch for Playroom's display output and graphics memory pools (`parent arena`, `RT pool`, `scratch pool`), allowing true 1:1 native VR per-eye resolutions up to 3520+ px per eye without OOM.
- **NVIDIA DLSS & DLAA:** Full DLSS Super Resolution (Ultra Performance through Quality) and 1:1 **DLAA** support at the configured VR eye resolution.
- **OFXR VR Frame Generation:** Supports OpenXR optical-flow frame generation (`OFXR`) with 1:1 guest flip phase-locking (`PaceForOfxr`) matched to the headset's half-refresh submission cadence (36 Hz on 72 Hz / 45 Hz on 90 Hz).
- **VR-Friendly HUD:** Centers menus and tooltips into the inner 65% of the FOV while preserving full VR field of view around them.
- **Dedicated VR Launcher:** Streamlined Windows launcher (`PlayroomNative.exe`) with VR eye resolution, DLSS/DLAA mode, and VR frame generation controls.

## Quick Start (Windows x64)

1. Download and extract `Playroom-VR-v0.1.0-Windows-x64.zip` from [Releases](https://github.com/evertec82/Playroom-VR/releases) to a path without special characters.
2. Make sure your OpenXR runtime (SteamVR, Virtual Desktop / VDXR, Meta Link, etc.) is active and your VR headset is connected.
3. Run `Play_VR_Launcher.bat` (or `PlayroomNative.exe`), point it to your decrypted Astro's Playroom dump folder (containing `eboot.bin` and `sce_sys`), and click **Convert**.
   - Conversion takes under a minute and links your dump without copying game assets.
4. Choose your **VR Resolution**, **DLSS / DLAA** mode, and **VR Frame Gen** setting, then click **Play** (or launch directly with `Play_VR.bat`).

Saves are stored in `Output\anykyty\_sd_mem` and logs in `Logs\anykyty_run.log`.

## Building from Source

- **Launcher (`PlayroomNative.exe`):** C# sources are in `Source/launcher/`.
- **AnyKyty VR Runtime (`libSceAgcDriver.prx`, `libSceVideoOut.prx`, etc.):**
  1. Clone `https://github.com/simnJS/AnyPS5` (branch `AnyKyty`, commit `334040173fef0325fb709057b67420898caf360d`) with submodules.
  2. Clone [KhronosGroup/OpenXR-SDK](https://github.com/KhronosGroup/OpenXR-SDK) into `3rdparty/openxr`.
  3. Apply `Source/anykyty-vr/anykyty-vr.patch` and copy the new files from `Source/anykyty-vr/files/` into the AnyKyty tree.
  4. Build the `libs` target using the WinLibs MinGW-w64 toolchain (see `Tools/build_anykyty.ps1` and `BUILD.md`).

## Credits & License

- Built on [PlayroomNative](https://github.com/KakaoXI/PlayroomNative) by KakaoXI and [AnyKyty / AnyPS5](https://github.com/simnJS/AnyPS5) by simnJS.
- Licensed under the **GNU General Public License v2.0** (see [`LICENSE`](LICENSE) and [`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md)).
