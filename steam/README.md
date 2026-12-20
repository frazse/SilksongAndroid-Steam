# Silksong Steam: Armada display probe (experimental)

**Device verification:** the 0.1.0 probe was tested successfully on the AYN Thor Max in ArmadaOS Game Mode through Proton: the panel appeared, the colour field updated, and taps increased the acknowledgement count. The Unity version reported by BepInEx was 6000.0.61.7643309.

Stage 0.3.0 adds an experimental port of the upstream five-tab interface, including its native map and health/silk HUD. Version 0.2.0 added an experimental live area-map preview using upstream DsMapView and DsGameData. It is not the complete dual-screen menus. The build references the published Sea of Sorrow 1.1.33339 modding reference target, with 1.1.33404 as the intended device test version; an exact 1.1.33404 reference package was not verified. The v0.2.0 area map was tested successfully on 1.1.33404, with the original top-screen map working and no obvious performance loss. The v0.3.0 shell worked on-device, but increased game frame-time variance. Version 0.4.0 is an experimental performance update; device performance is not yet verified. It runs the existing Steam game through Proton with BepInEx and a native Qt 6 panel on ArmadaOS. It does not contain game assets, modify saves, move the HUD, or send any gameplay inputs.

## Prerequisites

- AYN Thor / ArmadaOS, with the bottom screen enabled in Game Mode.
- Your own installed Steam copy of Hollow Knight: Silksong, Windows version through Proton.
- The [Silksong-specific BepInEx pack](https://thunderstore.io/c/hollow-knight-silksong/p/silksong_modding/BepInExPack_Silksong/). Download it manually, extract it, and copy the **contents** of its BepInExPack folder to the game's installation directory (beside its Windows executable). Do not overwrite another mod loader installation without backing it up. Use Steam's Manage > Browse local files to identify the correct directory.

## Installation

1. Open [Steam display probe Actions](https://github.com/frazse/SilksongAndroid-Steam/actions/workflows/steam-probe.yml), select a successful build and download **Silksong-Steam-linux-aarch64** and **Silksong-Steam-plugin**. Extract the first into your home directory (the outer ZIP contains a tar.gz), then:

       mkdir -p ~/Games/Silksong-Steam
       unzip -o ~/Silksong-Steam-linux-aarch64.zip -d ~/Games/Silksong-Steam
       cd ~/Games/Silksong-Steam
       tar -xzf Silksong-Steam-linux-aarch64.tar.gz
       ldd bin/silksong-panel | grep 'not found'

2. Extract the plugin ZIP and copy only `SilksongSteamProbe.dll` into the game's `BepInEx/plugins/SilksongSteamProbe/` directory. Create that directory if necessary. Keep existing mods intact.
3. In Steam > Silksong > Properties > General > Launch Options, preserve your current arguments, adding the companion wrapper and the BepInEx winhttp override. For ArmadaOS with the usual launcher:

       WINEDLLOVERRIDES="winhttp=n,b" /var/home/armada/Games/Silksong-Steam/launch.sh /usr/libexec/armada/armada-game-launch %command%

   If you already have a DLL override, merge this setting rather than discarding it. Keep your existing Proton version.
4. Launch Silksong through Steam and load a save in an area for which you own a map. The upstream shell should show its health/silk header and five icon tabs. Test Map, Inventory, Crest, Tasks and Journal. Drag the map and try its zoom slider. Only one pointer is currently bridged: pinch zoom is not implemented. Check the original top display and gameplay controls. The original HUD stays visible; item use, crest changing, equipment, unlocks and marker editing are disabled in this preview.

   If the shell does not work, prepend `SILKSCREEN_UI=0` to the launch options to select the proven v0.2 area-map mode.

   For the original transport test, prepend `SILKSCREEN_MAP=0` to the launch options. If the map adapter throws, the plugin falls back to the tested colour probe. The game itself remains responsible for map ownership and save data. No playable game assets ship in the mod.

The shell renders at 1240x1080 and packages a 930x810 JPEG image in bounded loopback datagrams. In v0.4.0 its UI, map and HUD cameras are scheduled only when a new frame is due. GPU readback is asynchronous where supported, and JPEG compression and UDP transmission run on a worker thread. Only one frame is in flight; busy frames are skipped rather than queued. The default target is 15 FPS, not a guarantee of actual delivery rate. If asynchronous readback is unavailable or fails, synchronous readback is capped at 5 FPS, with encoding still off-thread. Touch is sent only to the companion's own hit-testing.

### Performance options

Prepend these optional environment variables to the existing Steam launch options:

- `SILKSCREEN_FPS=10` — lower the companion target to reduce load; supported range 5–30 (default 15). `SILKSCREEN_FPS=30` is an experimental higher rate.
- `SILKSCREEN_ASYNC=0` — force the 5 FPS compatibility readback path if the async path fails.
- `SILKSCREEN_FLIP=1` — flip rows if the captured frame appears upside down.

The BepInEx log reports the selected readback mode and encoded/sent frame counts every ten seconds. These counts do not guarantee display delivery. Compare game frame times in the same room with the mod on and off before raising the target.

 The initial map renders a 620x540 texture using the upstream map cameras, then transfers completed frames at 5 FPS with bounded JPEG quality. The colour probe renders a synthetic 320x280 camera image at 5 FPS. The map-only and colour fallback modes still use synchronous readback. It sends small JPEG datagrams on localhost with a per-launch token; touch messages only change the probe's colour. The area-map renderer temporarily activates the game's existing map display objects without editing map unlocks or markers. This is intentionally not the final high-frame-rate renderer.

## Troubleshooting

- Panel log: `~/.local/state/silksong-steam/panel.log`.
- BepInEx log: `BepInEx/LogOutput.log` in the game directory. Look for "Silksong Steam probe ready" and "Sent first rendered probe frame."
- If no BepInEx log is created, verify the custom loader, game directory and DLL override before debugging the panel.
- If the panel displays but waits for Unity, report both logs and the Proton version.
- To disable, remove the wrapper and probe DLL; keep existing game/mod loader launch options as appropriate. Do not remove saves. No game files are distributed.

## Next stages

1. **Confirmed on device:** rendering and touch round-trip across Proton and the second Gamescope instance. Performance and input isolation during gameplay still need broader testing.
2. Match the Steam game version to the modding reference assemblies, then adapt the upstream MIT dual-screen C# layout, data and map components from `tools/silksong-patches/src/dualscreen` to a BepInEx bootstrap. Replace Android-specific guards, presentation, input, and settings. Offscreen camera output and a bounded transport are implemented; validate the asynchronous readback path and evaluate lower-copy alternatives for further performance improvements.
3. Read-only map and health first, retaining the game's existing HUD as fallback. Then inventory, crest, tasks and journal. Add interaction only after save safety and gameplay constraints are validated.

The two shared camera scheduling changes are guarded by `SILKSCREEN_STEAM` and do not change Android behavior. The native X11 bottom-window claim and launcher are adapted from [TwiceBaked-Steam](https://github.com/frazse/TwiceBaked-Steam) (MIT); see root LICENSE and LICENSE-TwiceBaked. No game assets or Steam credentials are bundled.
