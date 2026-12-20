# Silksong Steam companion – ArmadaOS

**Device-tested baseline: v0.4.0.** v0.4.1 removes the legacy colour/touch diagnostics and uses neutral status messages instead. Device verification of this cleanup is pending. The mod uses the existing Steam Windows version of Silksong under Proton, BepInEx and a native Qt 6 panel on the bottom screen. The game itself remains responsible for saves, Steam Cloud and achievements.

## Compatibility

- AYN Thor Max running ArmadaOS Game Mode, bottom screen enabled in Armada Control.
- Silksong **1.1.33404** Windows version through Proton; Unity 6000.0.61.7643309.
- Silksong-specific BepInEx loader 5.4.23.4 was verified.
- The build uses the published 1.1.33339 modding reference target; compatibility with other game builds is not verified.
- v0.4.0 was device tested: map/player marker updated smoothly; gameplay returned to nearly steady 60 FPS in Eco mode with a 60 FPS cap according to the tester. Dragging the map is less responsive than gameplay due to the companion's limited frame target. Actual performance varies by hardware and configuration.

## Installation

### 1. Install BepInEx (first time only)

Install your own Steam copy of Hollow Knight: Silksong. Use Steam's **Manage > Browse local files** to locate the game directory. Download the [Silksong-specific BepInEx pack](https://thunderstore.io/c/hollow-knight-silksong/p/silksong_modding/BepInExPack_Silksong/), extract it, and copy the **contents** of its BepInExPack folder to the game's installation directory (beside its Windows executable). Do not overwrite another mod loader installation without backing it up. The game directory should contain `winhttp.dll` and `BepInEx/`.

Windows Proton launch requires the `WINEDLLOVERRIDES="winhttp=n,b"` override (see step 4). If you already have this loader working, skip this step.

### 2. Download the two companion artifacts

Open the [successful v0.4.0 build](https://github.com/frazse/SilksongAndroid-Steam/actions/runs/50659973102) (or [all builds](https://github.com/frazse/SilksongAndroid-Steam/actions/workflows/steam-probe.yml)). Download:

- **Silksong-Steam-linux-aarch64** — native ARM64 panel and launcher (ZIP containing a tar.gz).
- **Silksong-Steam-plugin** — BepInEx DLL (ZIP).

GitHub requires you to sign in to download Actions artifacts. They can expire; in that case select **Run workflow** to regenerate them or use a newer successful run. No Android APK or game files are needed.

Copy both ZIPs to the Thor's home directory. For example, from a PC with SSH configured:

~~~bash
scp ~/Downloads/Silksong-Steam-linux-aarch64.zip \
    ~/Downloads/Silksong-Steam-plugin.zip armada@YOUR_THOR_HOST:~/
ssh armada@YOUR_THOR_HOST
~~~

Replace `YOUR_THOR_HOST` with the device's hostname or IP address. SSH is optional; the remaining commands can also be run in the Thor's local terminal.

### 3. Install panel and plugin

On the Thor:

~~~bash
mkdir -p ~/Games/Silksong-Steam
unzip -o ~/Silksong-Steam-linux-aarch64.zip -d ~/Games/Silksong-Steam
cd ~/Games/Silksong-Steam
tar -xzf Silksong-Steam-linux-aarch64.tar.gz

GAME="$HOME/.local/share/Steam/steamapps/common/Hollow Knight Silksong"
mkdir -p "$GAME/BepInEx/plugins/SilksongSteamProbe"
unzip -o ~/Silksong-Steam-plugin.zip -d "$GAME/BepInEx/plugins/SilksongSteamProbe"
ls -l "$GAME/BepInEx/plugins/SilksongSteamProbe/SilksongSteamProbe.dll"
ldd "$HOME/Games/Silksong-Steam/bin/silksong-panel" | grep 'not found'
~~~

If your Steam library is elsewhere, change `GAME` to the actual directory. The final `ldd` check should not print any missing libraries. The native panel requires Qt 6 and X11 libraries on ArmadaOS.

### 4. Set Steam launch options

In Game Mode, **Silksong > Properties > General > Launch Options**. Keep the existing Armada launcher and add the companion wrapper and BepInEx override. For the standard ArmadaOS launcher and username:

~~~bash
WINEDLLOVERRIDES="winhttp=n,b" /var/home/armada/Games/Silksong-Steam/launch.sh /usr/libexec/armada/armada-game-launch %command%
~~~

If you already have a DLL override, merge `winhttp=n,b` without discarding other required DLLs. Preserve any other existing arguments and your Proton version. Do not duplicate or remove an existing Armada launcher. Use the actual absolute companion path if you installed somewhere else.

### 5. Launch and verify

Enable the bottom display in Armada Control. Launch Silksong from Steam and load a save in an area for which you own a map. The companion shows the original in-game map and a player marker when available, plus a five-tab read-only UI (Map, Inventory, Crest, Tasks, Journal). The top-screen HUD remains visible.

One pointer is bridged for touch; pinch zoom is not implemented. Item use, equipment and crest changes, marker editing and other save-modifying actions are disabled. The original game continues to handle saves; no save import/export or Steam Cloud modification is needed.

## Updating

Close Silksong first. Download the two artifacts from the same new successful build and repeat step 3 to replace the panel, launcher and companion DLL. Do not reinstall BepInEx or change working Steam launch options unless needed.

## Performance options

v0.4.0 schedules the offscreen UI/map/HUD cameras only when a new companion frame is due. It uses asynchronous GPU readback when supported, background JPEG encoding and bounded localhost transport. Busy frames are skipped rather than queued. The default second-screen target is **15 FPS**; actual delivery depends on the device. The top-screen game is not capped by this mod.

Prepend optional environment variables to your existing Steam launch options:

| Option | Effect |
| --- | --- |
| `SILKSCREEN_FPS=10` | Lower companion target, valid range 5–30 (default 15) |
| `SILKSCREEN_FPS=30` | Experimental higher refresh; can increase load |
| `SILKSCREEN_ASYNC=0` | Force synchronous GPU readback with 5 FPS compatibility cap |
| `SILKSCREEN_FLIP=1` | Flip captured rows if the companion image appears upside down |
| `SILKSCREEN_UI=0` | Fallback to the earlier live area-map mode (5 FPS) |
| `SILKSCREEN_MAP=0` | Disable companion rendering; show a neutral status |

If async readback fails, the plugin automatically falls back to 5 FPS. JPEG encoding and transmission for the full shell still run off-thread. The older map-only mode uses synchronous readback. The colour/touch diagnostic mode was removed in v0.4.1.

For comparing performance, measure the same scene with and without the mod, keeping refresh cap, power profile and game settings identical. [SDC Benchmark ARM64](https://github.com/frazse/SDC-Benchmark-arm64) is an optional Gamescope benchmarking plugin verified on the Thor.

## Troubleshooting

- If the bottom panel does not appear, ensure the second screen is enabled and `armada-run-bottom` is available. The launcher uses XWayland (`xcb`) to claim the bottom Gamescope layer.
- Panel log: `~/.local/state/silksong-steam/panel.log`.
- Game plugin log: `$GAME/BepInEx/LogOutput.log`. Look for “Silksong Steam companion ready” (v0.4.1), “Silksong Steam probe ready” (v0.4.0), “Upstream dual-screen shell initialized”, and “Shell transport” messages, including frame counts and async mode. If no BepInEx log appears, check the loader, DLL override and game directory.
- If the panel remains blank or waiting, try `SILKSCREEN_UI=0` for map-only compatibility,; there is no animated diagnostic fallback.
- If the game works but the companion does not, include the two logs, game version, device/OS and Proton version when reporting a problem.

### Disable / uninstall

Quit the game. Remove only the companion wrapper from Steam launch options, preserving the original Armada launcher and any other mod-loader options. For example, if you no longer need BepInEx for other mods, restore the original:

~~~bash
/usr/libexec/armada/armada-game-launch %command%
~~~

Remove only `$GAME/BepInEx/plugins/SilksongSteamProbe/` and optionally `~/Games/Silksong-Steam/`. Do not remove saves, the Steam game or other mods. BepInEx may remain installed if used by other mods.

## Attribution and scope

Adapted from [SilksongAndroid](https://github.com/jakobkhansen/SilksongAndroid); upstream documentation is preserved in [README.android.md](../README.android.md). The native X11 bottom-window claim and launcher are adapted from [TwiceBaked-Steam](https://github.com/frazse/TwiceBaked-Steam) (MIT); see root LICENSE and LICENSE-TwiceBaked. No game assets or Steam credentials are bundled.
