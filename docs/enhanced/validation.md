# Validation

## Completed in the build environment

- Unmodified RHI at 011c6b68 built its x64 CLI. The translation check produced zero errors and 288 upstream warnings.
- The unmodified desktop and regression suite were invoked before implementing the changes. Linux could restore the Windows packages. The desktop and tests stopped when the Windows-only WinUI XAML compiler failed to execute. The managed XAML task route also failed. The Windows regression suite requires the original Windows build environment.
- The 37 Enhanced tests pass with .NET SDK 10.0.405. They cover capability selection, executable and GPU classification, settings serialization, dependency failure, file ownership, interrupted deployment, rollback, protection checks, timing profiles, Reflex precedence and benchmark parsing.
- The C# desktop sources compiled against the WinUI and Windows SDK references using temporary stand-ins for XAML-generated names. This checked the C# bindings and method calls. The generated stand-ins are excluded from the build and distribution.
- A file-system smoke test used the actual SHA-256-verified AeonSR ZIP. It verified the x86 and x64 add-on PEs and host bitness, applied a 74 FPS base cap, suspended, restored and rolled back each deployment while restoring the exact original INI. No GPU runtime or game was started.
- The self-contained x64 Windows companion was cross-published from Linux. The first self-contained desktop package was built on Windows, passed 37 Enhanced tests, and opened RHI Setup after extraction. The desktop workflow runs this startup check again for the merged upstream source. GPU and game rendering are pending. [First Windows build and startup check](https://github.com/TatsunaKyo/RHI-Enhanced/actions/runs/48505692021)

## Windows verification

Build and test the desktop from the exact source revision using [Build](build.md). Use a separate portable RHI profile. Start every test in an offline, unprotected game with competing generation, VSync and frame caps recorded. Save the original working config.

| Scenario | Procedure and pass conditions |
| --- | --- |
| Red Dead Redemption 2, DX12, Story Mode | Confirm DX12 in the game and RHI. Verify actual renderer, native DLSS mode and native component versions. Run the separate cases below. |
| Dishonored 2, DX11 | Install the correct ReShade add-on build and AeonSR. Compare full-resolution AA with an AeonSR reduced quality mode. Confirm that game render settings stay fixed during the post-process-only run. Check HUD, depth and motion. |
| The Elder Scrolls IV: Oblivion (2006), native DX9 | Confirm the real x86 game executable, x86 ReShade and x64 AeonSR host. Verify the bridge in the overlay. Compare FSR Native versus disabled. Exercise Safe Launch and rollback. |
| X4: Foundations, Vulkan | Select the Vulkan layer and verify the actual process and relevant extensions. Exercise fullscreen, borderless and menu transitions. Capture the selected presentation process. |
| Dolphin, x64, Vulkan or OpenGL | Use a known offline title and document the emulator graphics backend. Check startup, backbuffer recreation, menus and HUD stability at constant emulation speed. |
| Cyberpunk 2077, DX12 with native DLSS and FG | Confirm native DLSS and FG on eligible RTX hardware. Compare native FG off/on, then a verified limiter or Reflex at the same screen mode. Keep add-on FG off for native runs. |

For each case, collect a 60-second baseline and at least three repeat samples per configuration. Record the Windows, GPU, driver, game, ReShade and backend versions plus display route, refresh and VRR range. Capture startup and exit, fullscreen and alt-tab, display mode change, overlay, HDR and HUD behavior, and rollback. Record actual base FPS, displayed FPS, sample coverage, frame time, 1% lows, GPU Busy, VRAM and instrumentation-specific latency. Verify native render workload changes using the game's own rendering counters or a GPU capture before reporting a performance win.

## Red Dead Redemption 2 and 154 Hz VRR

RHI upstream associates the title with Vulkan and a Vulkan RenoDX entry. Confirm the DX12 setting inside RDR2 and select DX12 in RHI for these runs. Use Story Mode with online features out of the scenario. The RHI source notes that URTI did not draw when HSF was installed in upstream's RDR2 tests. OptiScaler also has a documented intermittent DX12 startup issue. These findings inform the isolation sequence. [RHI URTI integration](https://github.com/RankFTW/RHI/blob/011c6b68be6a68450efef82b5080c47a230ec5a9/RenoDXCommander/DetailPanelBuilder.Experimental.Urti.cs) · [OptiScaler issue 1381](https://github.com/optiscaler/OptiScaler/issues/1381)

1. Record a clean native DX12 Story Mode baseline and the game's own DLSS and frame-generation menu. Record the associated DLL versions and a baseline without mods. Use native DLSS as a second controlled run.
2. With the game closed, evaluate OptiScaler independently. Keep any overlay disabled for the first startup checks, then repeat with the overlay if needed. Start several times to detect the documented intermittent error. Restore the native DLL set after this case.
3. Test AeonSR AA by itself and confirm that the original internal resolution is retained. Then test its shader FG at 2× and the 74 FPS real-frame cap for 154 Hz VRR, using sufficient uncapped base FPS. Capture the game and AeonSR output separately if the latter presents in another process. Check whether practical pacing reaches the nominal 148 FPS display target.
4. Evaluate Smooth Motion, HSF and RTX Encore in separate runs. Use the existing RHI controls, verify the loaded proxy and HDR presentation for each, and restore the previous route after each case. Disable driver Smooth Motion before adding a generation injector. Never stack FG routes in these runs.
5. Use the existing URTI RDR2 profile and validate its standalone rendering. Keep HSF out of the URTI run based on the upstream observation. If HDR is in scope, compare the effective output color space separately from image motion.
6. Verify whether Reflex is active and whether it is enforcing an automatic cap. With a confirmed Reflex cap, leave secondary caps off and measure the actual rate. Without it, test one stage-confirmed limiter and document its placement. Keep screenshots of each setting and a capture of the actual display cadence.

All game scenarios above are pending execution on Windows hardware.
