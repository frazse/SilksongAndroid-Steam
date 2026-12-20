# SilksongAndroid-Steam

Dual-screen companion for the **original Steam Windows version of Hollow Knight: Silksong**, running through Proton on ArmadaOS. Adapted from [SilksongAndroid](https://github.com/jakobkhansen/SilksongAndroid). This is a companion mod, not an Android port or a replacement game. Your installed Steam copy continues to handle saves, achievements and Steam Cloud.

## Download and installation

**Tested build: v0.4.0** — [successful build and downloadable artifacts](https://github.com/frazse/SilksongAndroid-Steam/actions/runs/50659973102) · [all builds](https://github.com/frazse/SilksongAndroid-Steam/actions/workflows/steam-probe.yml)

The v0.4.1 cleanup removes the temporary colour/touch diagnostics and shows a neutral waiting state instead. It is pending device verification; use the latest successful build if available.

Download both **Silksong-Steam-linux-aarch64** and **Silksong-Steam-plugin** from the build. GitHub Actions downloads require a GitHub login and may expire; if necessary, run the workflow again.

- [Complete installation and update guide](steam/README.md#installation)
- [Performance settings](steam/README.md#performance-options)
- [Troubleshooting and removal](steam/README.md#troubleshooting)

## Tested configuration

| Component | Tested |
| --- | --- |
| Device | AYN Thor Max |
| OS | ArmadaOS Game Mode, bottom screen enabled |
| Game | Silksong Steam Windows 1.1.33404 via Proton |
| Mod loader | Silksong-specific BepInEx, loader 5.4.23.4 |
| Companion | v0.4.0, native ARM64 Qt panel |

On this configuration, the live area map and moving player marker work on the bottom display, touch input works, and the original top-screen gameplay/HUD remain visible. In Eco mode with a 60 FPS cap, the tester reported gameplay returning to nearly steady 60 FPS after v0.4.0's optimization. Map dragging is less responsive than gameplay because the companion defaults to a 15 FPS target. This is a tested configuration, not a guarantee of performance on every OS/game version.

## Features and limitations

- Five-tab companion shell: Map, Inventory, Crest, Tasks and Journal; read-only preview.
- Original Steam game, save data and Steam Cloud handling remain in place.
- Map and HUD capture, touch input, configurable bottom-screen refresh target.
- Save-modifying actions, equipment/crest changes, item use and marker editing are intentionally disabled; only one pointer is supported.
- The native bottom-screen integration is specific to ArmadaOS. Other devices/OSes and other Silksong versions have not been verified.
- No game files, game assets or credentials are distributed. You need your own installed copy of Silksong.

Upstream Android documentation: [README.android.md](README.android.md). See [LICENSE](LICENSE) and [Steam launcher attribution](steam/LICENSE-TwiceBaked).
