# Larp-Aurora

**Windows x64 · Direct3D 12 · by Aiyou**　[简体中文](README_CN.md)
## No proprietary title files or copyrighted game assets are included. You must supply your own legally owned Xbox Series (GDK) title directory.
Larp-Aurora runs supported Xbox Series GDK titles on Windows. It translates shaders, manages graphics resources and provides a portable launcher with in-game settings. Based on [LarpMoreBetter-0.8.1](https://github.com/larp-more-better/larp-more-better/tree/82a3657af3d76bd4daaa305663344a59ff32d8b5), modified by Aiyou on 2026-12-26.

## Getting started

1. Extract **Win64 Full** into a writable folder outside the source tree. Copy the whole folder when moving to another PC. Full includes the eight base runtime files. **Lite** prompts you to download them on first use. Neither includes games.
2. Run `Larp-Aurora.exe` and select your own legally obtained game executable or `MicrosoftGame.config`. The launcher remembers the path in `data/launcher.xml`. When a selected feature needs optional components, review the prompt and confirm the download. XeSS and DLSS are optional in both packages.
3. Choose a hardware profile, resolution, upscaler, quality mode, frame generator and multiplier. **Series X/S** selects the emulated hardware. **PS5 Pro** is a graphics preset for textures, water and reflections. Available features depend on the GPU, driver and installed components.
4. Start the game. Allow extra time for initial shader compilation. Runtime libraries stay in `bin/` and the launcher directs shader and pipeline caches to `bin/cache/`. Keep the cache local to the PC.

## What changed

| Area | Implementation and effect |
| --- | --- |
| Water reflections | D3D12 barriers respect the source buffer's access flags when copying reflection parameters. This avoids a command-list close failure on buffers without unordered access. |
| Descriptor reuse | Cached byte views check the source descriptor table version. Reusing a table address after a rewrite no longer returns the previous view. |
| Texture streaming | Ready uploads are checked and removed under one queue lock. The lock is released before waiting on an unfinished read so other work can proceed. |
| Shader memory | After warmup, idle pipeline compilation time is used to release newly cached DXIL copies that can be recovered from disk. This targets redundant resident bytecode. |
| Graphics controls | Upscaling and frame generation are independent settings. The launcher separates engine and multiplier, prompts for missing components at selection time and checks file hashes. On the RX 9070 XT, standard XeSS FG offers 2×. MVFG offers 2×–6× with possible motion artifacts and added latency. |
| Overlay and input | The compact HUD separates base and output FPS, frame intervals, upscaler quality and FG multiplier. The settings panel and launcher support both Chinese scripts. Driving and aircraft controls are context-sensitive. |

### Controls

- **F9** cycles through the left card, centered single line and hidden state in the modern HUD's Follow F9 mode. Milliseconds are frame intervals. They do not measure input latency.
- **F10** opens settings. Check the restart indicator when changing rendering options.
- **Left Alt** maps to D-pad right. **V** changes the view. While driving, hold **Q** for D-pad left and turn the wheel to change pages. Release **Q** to restore normal controls. In aircraft, **A/D** control yaw and **Numpad 4/6** control roll.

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
