# User guide

## RHI desktop

1. Extract the Windows x64 desktop ZIP to a writable folder and open **RHI.exe**. Select local data storage in RHI Setup to keep the portable copy's data beside it. [GitHub downloads](https://github.com/TatsunaKyo/RHI-Enhanced/releases)
2. Select a game that can be played offline and has no anti-cheat protection. Set its real executable and rendering API in Game Settings if RHI guessed incorrectly.
3. Install or select RHI's ReShade channel with add-on support. The supported layout uses the game executable's folder for add-ons. If the game uses Vulkan, configure RHI's Vulkan ReShade layer first.
4. Open **Experimental → Universal Super Resolution → Configure**. If the game has a native integration, try its game menu first. Select **AeonSR** to try captured-frame reconstruction. Set the algorithm, quality and any advanced options, then confirm the game's protection and offline status.
5. Click **Install or apply**. RHI downloads the pinned archive on first use and verifies it before copying files. Start the game normally and open **ReShade → Add-ons → AeonSR** to confirm the active backend and inspect its diagnostics.
6. In **Intelligent Frame Management**, confirm the display refresh and VRR range, enter the base rendered FPS, and select a profile. Check actual native and external frame-generation, sync and limiter settings. Use **Apply to AeonSR** when enabled. Leave one generator and one limiter active.
7. For repeat use, **Save preferences** saves the current game. **Save as global defaults** fills settings for games without a saved preference. In a Tune preset, enable **Universal Super Resolution** under Extras after saving the game's offline confirmation and AeonSR choice. Untune rolls back AeonSR when that Tune operation installed it.

### Understand the reconstruction modes

- **Native game integration** uses the game's own rendering pipeline. Changing its actual internal resolution can lower render workload.
- **Native resolution** in AeonSR uses the full rendered frame for temporal anti-aliasing. NVIDIA DLSS at this setting is DLAA.
- **Quality, Balanced, Performance and Ultra Performance** in AeonSR select reduced input for the reconstruction pass. The game pays its existing render cost. **Use the game's render scale** can reduce actual workload only if a DirectX 10 or 11 game exposes a compatible scale target. Check AeonSR's overlay for the effective behavior.
- AeonSR captures motion with shader-based optical flow and can add jitter and attempt to preserve the interface. Use the AeonSR overlay for motion and depth diagnostics. HUD separation depends on the game.
- Neural Rendering starts off. AeonSR can use a locally supplied, compatible library on eligible hardware. Obtain it under applicable terms and leave it off unless Windows and the game can validate it. DLSS, DLAA, FSR, XeSS and AeonSR's shader frame generation run independently of that pass.

### Safe Launch and rollback

Close the game. Click **Safe Launch mode** to suspend the managed AeonSR add-on. Use the game's regular launcher, then use **Restore AeonSR** to restore its file for a subsequent run. This mode applies to AeonSR. Use the game and RHI's earlier component controls to manage the rest of the graphics stack.

**Roll back AeonSR** removes the verified files it deployed and restores the original AeonSR INI if one existed. The latest managed INI is saved in the game's .rhi-enhanced directory. If another program replaced an owned file, move that changed file aside before retrying rollback so you keep a copy. For an interrupted installation, apply the same selections to finish or roll back first.

RHI backups carry Enhanced preferences and AeonSR.ini. On another PC, put the game on the correct API, confirm offline eligibility again when the executable path differs, and apply the backend to redeploy the pinned package. The game-side receipt stays with that deployment.

## Portable Windows companion

Extract the ZIP to a writable folder on x64 Windows. Use the companion with an installed copy of ReShade with add-on support. The companion can use the same game deployment as the desktop fork.

1. Copy **example-profile.json** to **my-game.json**. Set **gameName**, **executable** and **api**. Set **gameRoot** when the executable is nested. Enter the real path and keep the JSON escaping for backslashes.
2. With the game closed, set **offlineUnprotected** and **reShadeWithAddons** only after confirming both. Set the in-game frame settings you actually use in the **frame** section.
3. Run these commands in PowerShell from the extracted directory.

~~~powershell
.\RHI.Enhanced.exe inspect .\my-game.json
.\RHI.Enhanced.exe install .\my-game.json
.\RHI.Enhanced.exe frame-plan .\my-game.json
.\RHI.Enhanced.exe frame-apply .\my-game.json
~~~

**install** accepts the path to the exact official AeonSR ZIP as a third argument. **verify** checks that ZIP against the pinned length and SHA-256. **frame-apply** requires an eligible managed install, an applicable plan and confirmation of external settings. **frame-off** disables AeonSR's own generator and its cap. **safe-launch**, **restore** and **rollback** take the same profile path.

## Benchmarks

Use the official PresentMon CLI. Run the same scene twice, with the same game build, display mode, graphics settings, benchmark duration and swap chain route. Close the game before changing add-on settings.

~~~powershell
.\PresentMon-2.6.1-x64.exe --process_name Game.exe --v2_metrics --track_frame_type --timed 60 --terminate_after_timed --no_console_stats --output_file baseline.csv
.\PresentMon-2.6.1-x64.exe --process_name Game.exe --v2_metrics --track_frame_type --timed 60 --terminate_after_timed --no_console_stats --output_file candidate.csv
.\RHI.Enhanced.exe compare baseline.csv candidate.csv Game.exe
~~~

The desktop **Compare benchmarks** button opens two CSVs and can use the candidate as input to the recommendation. Inspect the reported PID and swap chain. A separate AeonSR presentation window can have a different process or swap chain. In that case, record and inspect the game process for render cadence and the actual presentation route for displayed cadence. Use AeonSR's overlay or suitable instrumentation when the capture misses the output.

Base FPS is estimated from distinct application start timestamps where available. Displayed FPS and display frame times are computed from recorded display intervals. GPU Busy, CPU Busy and latency values come from the corresponding telemetry columns. The Windows capture must actually provide input-to-photon or PC latency to report it. Frame time never supplies either metric. VRAM and total GPU utilization can be entered from separate measurements. [PresentMon v2.6.1 console reference](https://github.com/GameTechDev/PresentMon/blob/v2.6.1/README-ConsoleApplication.md)
