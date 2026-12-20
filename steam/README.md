# Silksong Steam: Armada display probe (experimental)

**Device verification:** the 0.1.0 probe was tested successfully on the AYN Thor Max in ArmadaOS Game Mode through Proton: the panel appeared, the colour field updated, and taps increased the acknowledgement count. The Unity version reported by BepInEx was 6000.0.61.7643309.

Stage 0.1.0 is a **transport test**, not the complete dual-screen menus. It runs the existing Steam game through Proton with BepInEx and a native Qt 6 panel on ArmadaOS. It does not contain game assets, modify saves, move the HUD, or send any gameplay inputs.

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
4. Launch Silksong through Steam. The bottom panel should report "Unity frame received" with an incrementing frame number. Tap the colour area; its colour should change and the acknowledgement counter should increment without moving or interacting with Hornet.

The probe renders a synthetic 320x280 camera image at 5 FPS with synchronous readback for diagnostics only. It sends small JPEG datagrams on localhost with a per-launch token; touch messages only change the probe's colour. This is intentionally not the final high-frame-rate renderer.

## Troubleshooting

- Panel log: `~/.local/state/silksong-steam/panel.log`.
- BepInEx log: `BepInEx/LogOutput.log` in the game directory. Look for "Silksong Steam probe ready" and "Sent first rendered probe frame."
- If no BepInEx log is created, verify the custom loader, game directory and DLL override before debugging the panel.
- If the panel displays but waits for Unity, report both logs and the Proton version.
- To disable, remove the wrapper and probe DLL; keep existing game/mod loader launch options as appropriate. Do not remove saves. No game files are distributed.

## Next stages

1. **Confirmed on device:** rendering and touch round-trip across Proton and the second Gamescope instance. Performance and input isolation during gameplay still need broader testing.
2. Match the Steam game version to the modding reference assemblies, then adapt the upstream MIT dual-screen C# layout, data and map components from `tools/silksong-patches/src/dualscreen` to a BepInEx bootstrap. Replace Android-specific guards, presentation, input, and settings. Use offscreen camera output and a bounded transport; evaluate asynchronous GPU readback and lower-copy alternatives before increasing frame rate.
3. Read-only map and health first, retaining the game's existing HUD as fallback. Then inventory, crest, tasks and journal. Add interaction only after save safety and gameplay constraints are validated.

Android sources remain unchanged. The native X11 bottom-window claim and launcher are adapted from [TwiceBaked-Steam](https://github.com/frazse/TwiceBaked-Steam) (MIT); see root LICENSE and LICENSE-TwiceBaked. No game assets or Steam credentials are bundled.
