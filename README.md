# Larp-Aurora V0.7

**Windows x64 · Direct3D 12 · by Aiyou**　[简体中文](README_CN.md)

Larp-Aurora runs supported Xbox Series GDK titles on Windows. It translates shaders, manages graphics resources and provides a portable launcher with in-game settings. Based on [LarpMoreBetter-0.8.1](https://github.com/larp-more-better/larp-more-better/tree/82a3657af3d76bd4daaa305663344a59ff32d8b5).

## No proprietary title files or copyrighted game assets are included. You must supply your own legally owned Xbox Series (GDK) title directory.

## OpenRR · experimental D3D12 ray reconstruction

1. For a Radeon RX 9000 series GPU, start with Adrenalin 26.11.2 or later. In launcher settings, select FSR and Quality, then tick **OpenRR Ray Reconstruction**. Leave frame generation off for the first check. The option is off by default. Save and restart to apply it.
2. Use a compatible `nvngx_dlssd.dll` you have permission to use (310.7.128, 310.9.0, 310.9.1 or 310.9.16). The launcher checks `bin/openrr/` and `bin/dlss/` and offers local import if needed. Approve the [OpenRR 0.2.4 runtime](https://github.com/OpenNeuralRendering/OpenRR/releases/tag/v0.2.4) download. The launcher checks SHA-256 before installing under `bin/openrr/`. The model DLL and generated weights are excluded from Aurora packages. Keep `bin/cache/openrr/` private.
3. Check **F9** in gameplay. FSR sets the render scale and covers warmup or missing inputs. Once the D3D12 runtime and G-buffer guides are ready, OpenRR performs reconstruction and upscaling in one pass. The HUD switches to **OpenRR** on successful recording. The NVIDIA DLSS RR control in F10 is independent. For diagnosis, search the engine log for `OpenRR:` and consult `bin/openrr/opennr_rr.log`.
4. **F2** toggles between OpenRR and FSR during play after OpenRR has initialized. Press once to pause and again to resume. The switch takes effect at the next upscale and resets temporal history. The DLL and its resources stay loaded. This session-only shortcut leaves the saved launcher setting unchanged. F2 remains available to the game when OpenRR was not initialized.
5. The left **F9** panel shows **Larp-Aurora**, the version and a separate **Ray reconstruction** row. It identifies **OpenRR** or **DLSS RR** when active and reports **Warming up**, **Paused**, **Fallback** or **Off** otherwise. Check the upscaler row to see when FSR takes over. The centered strip stays on one line.

This integration is experimental. No RX 9070 XT gameplay, stability, visual quality or performance results have been verified for this feature. To revert, clear the checkbox and restart.

## What’s new in V0.4

- With Classic PC, hold Tab until the weapon wheel opens. Scroll to cycle weapons or tap Q to switch to items. In a car, hold Q and scroll to change pages. The side icons now show scroll up and down. Q remains visible at the top of the weapon wheel.
- On foot, hold the right mouse button and scroll to zoom with binoculars or a scope. This sends D-pad up and down. Physical direction inputs take priority. Only the combined Up/Down icon changes during aim. Other aiming screens that use the same icon may also show the wheel.
- Pending presses clear when the wheel closes so releasing Tab before Q does not open a vehicle menu or fire an aircraft weapon.
- Removed the green bars for weapons, vehicle paging and zoom. The wheel icons scale with the native HUD. Releasing the key or leaving the scene restores the regular icons. If a wheel icon is unavailable, the original device prompt stays in place.

## What’s new in V0.3

- Fixed weapon cycling while driving. Tab and scroll work even with the accelerator or brake held. Releasing Tab restores pedal input. Q and scroll still page through vehicle menus.
- Modern F9 calculates 1% lows from the mean of the slowest 1% of up to 255 base frame intervals. With frame generation active, the value appears after 100 intervals. RAM shows the process working set, including shared resident pages. Rates refresh roughly every 250 ms and memory every 500 ms.
- Held GPU submissions now leave the queue without shifting the remaining items. Fence handling and the Present fallback remain in place. With pool expansion enabled, at least 14 GiB of VRAM, 22 to under 24 GiB of visible RAM and the original 6236 MiB budget, automatic growth is capped at 7 GiB. Low free RAM or commit headroom keeps the original budget.
- Enable **Stutter diagnostics** in Settings and relaunch. A gap above 33.5 ms or a pre-submit delay above 20 ms triggers a rate-limited asynchronous dump of up to 64 frames under `logs/flight-*.log`. Compare `queue_lock_ms`, `queue_drain_ms`, `forced_values`, `forced_fences` and `submit_gpu_wait_ms`. Counts alone cannot establish the cause and timings may overlap.

## Getting started

1. For a new installation, extract **Win64 Lite** to a writable folder outside the source tree. The launcher prompts you to download the eight base runtime files on first use. To upgrade an existing V0.6 open installation, close Aurora, back up your settings and extract **Update** over the installation folder. Keep the folder structure intact. For older versions, start with Lite.
2. Run `Larp-Aurora.exe` and select your own legally obtained game executable or `MicrosoftGame.config`. The launcher remembers the path in `data/launcher.xml`. When a selected feature needs optional components, review the prompt and confirm the download. XeSS and DLSS are optional for both packages.
3. Choose a hardware profile, resolution, upscaler, quality mode, frame generator and multiplier. **Series X/S** selects the emulated hardware. **PS5 Pro** is a graphics preset for textures, water and reflections. Available features depend on the GPU, driver and installed components.
4. Start the game. Allow extra time for initial shader compilation. Runtime libraries stay in `bin/` and the launcher directs shader and pipeline caches to `bin/cache/`. Keep the cache local to the PC.

## Optional external tool · RedOtter

For neural rendering on Radeon, we recommend exploring [RedOtter by TheAutomatic](https://github.com/TheAutomatic/dlss-5-amd-project) and its [official releases](https://github.com/TheAutomatic/dlss-5-amd-project/releases). This independent tool has its own installation instructions and license. Aurora ships none of its code, plugins, models or installers.

1. Start with a clean copy of Aurora. In RedOtter, select the rendering executable `bin/larp.exe`. The top-level `Larp-Aurora.exe` is the launcher.
2. In Aurora Settings, enable **RedOtter compatibility**, save and launch through Aurora. This option defaults to off. It recognizes OptiScaler with WinMM or DXGI and the DXGI Standalone layout. For these layouts the engine starts in `bin`. For WinMM it also disables automatic MFG discovery for that launch to avoid misidentifying the graphics bridge. Saved graphics and frame generation settings stay intact.
3. If the launcher reports a missing plugin, multiple bridges or an external MFG conflict, it skips the compatibility changes. Search `logs/engine.log` for `RedOtter compatibility` and check the selected executable and installation in the upstream tool. Unchecking the option only restores Aurora’s launch behavior. Use the upstream uninstaller or a clean copy to restore the original files.

File recognition and launch parameters were tested with simulated installations. A detected layout does not confirm that the plugin is running. In-game testing on the RX 9070 XT is pending.

## What changed

| Area | Implementation and effect |
| --- | --- |
| Water reflections | D3D12 barriers respect the source buffer's access flags when copying reflection parameters. This avoids a command-list close failure on buffers without unordered access. |
| Descriptor reuse | Cached byte views check the source descriptor table version. Reusing a table address after a rewrite no longer returns the previous view. |
| Texture streaming | Ready uploads are checked and removed under one queue lock. The lock is released before waiting on an unfinished read so other work can proceed. |
| Shader memory | After warmup, idle pipeline compilation time is used to release newly cached DXIL copies that can be recovered from disk. This targets redundant resident bytecode. |
| Graphics controls | Upscaling and frame generation are independent settings. The launcher separates engine and multiplier, prompts for missing components at selection time and checks file hashes. Standard XeSS FG offers 2× on the RX 9070 XT and up to 4× on compatible Intel Arc hardware, subject to the [SDK limit](https://github.com/intel/xess/blob/main/doc/xess_fg_developer_guide_english.md). MVFG offers 2×–6× with possible motion artifacts and added latency. |
| Overlay and input | The compact HUD separates base and output FPS, frame intervals, upscaler quality and FG multiplier. The settings panel and launcher support both Chinese scripts. Driving and aircraft controls are context-sensitive. |

### Controls

- **F9** cycles through the left card, centered single line and hidden state in the modern HUD's Follow F9 mode. Milliseconds are frame intervals. They do not measure input latency.
- **F10** opens settings. Check the restart indicator when changing rendering options.
- **Tab + mouse wheel** cycles weapons in the Classic PC preset. Hold Tab on foot or while driving until the wheel appears, then scroll up or down. The mouse buttons still work on foot. Release Tab to restore normal scrolling. Tap Q while the wheel is open to switch to items.
- **Left Alt** maps to D-pad right. **V** changes the view. While driving, hold **Q** for D-pad left and turn the wheel to change pages. Release **Q** to restore normal controls. In aircraft, **A/D** control yaw and **Numpad 4/6** control roll. In the pilot seat **Tab** sends LB and left click sends RB. A dedicated radar lock binding is unconfirmed. With diagnostics enabled, search the engine log for `Aurora pilot input`.

## Performance sample

**Only one test configuration is represented** — AMD Radeon RX 9070 XT (16 GB), Ryzen 7 9800X3D and **24 GB system RAM**. The supplied log is from an earlier Aurora session on 2026-12-26. This release has yet to be benchmarked in-game on that PC.

Series X profile, FSR 4.1.2 Quality, 2560 × 1440 internal resolution at first dispatch, 3840 × 2160 output, XeSS FG 2×. Of 101 roughly five-second XeSS reports, 92 recorded neither missing inputs nor paused generation. Each retained report has equal weight.

| Logged rate | Mean | Median | Range of interval averages |
| --- | ---: | ---: | ---: |
| Base presents | 41.2 FPS | 40.15 FPS | 30.0–53.7 FPS |
| Displayed frames including generation | 82.3 FPS | 80.3 FPS | 60.0–107.4 FPS |

Frame generation delivered about two displayed images per base frame. Among the retained reports, one gap between presents exceeded 50 ms and the longest was 71.5 ms. Eight local video memory readings ranged from **10.81 to 11.81 GiB**. The warm shader cache recorded 19,421 hits and two misses.

One cleanup released 19,421 resident DXIL copies (**577.4 MiB**) with zero reported reload failures. This counts bytecode released in that pass, not a net change in process memory.

The sample has no matching baseline from the same scene. It cannot establish a percentage improvement in rendering speed or system RAM use. The table reports averages over intervals, so its lower bounds are not 1% lows. To reproduce the summary from a compatible log, run `python tools/summarize-log.py engine.log` in the source tree.

## Building on Windows

Use an x64 MSVC developer shell with  C++ tools, Windows SDK, Rust as pinned in `rust-toolchain.toml`, DXC, .NET Framework 4.8 and Windows PowerShell. Run from the source root.

```powershell
cargo build --locked --release --target-dir target/aurora -p larp
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\launcher\aurora\build.ps1
```

In a separate empty folder, place `target/aurora/desktop/Larp-Aurora.exe` at the root and `target/aurora/release/larp.exe` in `bin/`. Start the launcher to prepare dependencies. The source archive contains the launcher, runtime sources, build scripts and dependency manifests.

## License

[GPL-3.0-or-later](LICENSE), without warranty. Retain [credits](CREDITS.md) and [third-party notices](packaging/frontier-launcher/THIRD-PARTY.txt). When distributing binaries, provide the matching source archive under the GPL. Vendor libraries retain their own terms.
