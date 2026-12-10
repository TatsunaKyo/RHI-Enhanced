# Architecture and upstream synchronization

## Upstream RHI baseline

The fork starts at RHI main commit 011c6b68be6a68450efef82b5080c47a230ec5a9. The desktop package includes RHI 2.9.6.8 and the upstream changes through 9bd0215b6b1255148d1bc498a7397e29ceeeb59f. The baseline uses WinUI 3 and .NET 10 with a WinUI application, a Windows DropHelper and a named-pipe CLI.

| Area | RHI implementation | Extension |
| --- | --- | --- |
| ReShade and game detection | AuxInstallService, GraphicsApiDetector, PeHeaderService, GameCardViewModel, VulkanFootprintService | Use RHI's per-game settings and install state. Check the real executable and deploy beside its ReShade add-on search location. |
| Manifests and updates | ManifestService, RemoteManifest, MainViewModel.Update, UpdateService, AutoUpdateService | Continue consuming the upstream manifest and normal component updates. AeonSR has a separately reviewed release descriptor and cache. |
| Game settings | GameNameService, GameKey, RhiPaths and SettingsViewModel | Store per-game preferences under the active RHI data directory using a stable game/store key. Store the executable path for offline confirmation. |
| Per-game UI | DetailLayoutHost and DetailPanelBuilder.Experimental | Two groups participate in the existing Classic, Tabs and Spotlight layouts. UI copy uses RHI localization. |
| Tune | TunePlanner, DetailPanelBuilder.Extras.Tune and MainWindow.Tune | An optional Tune extra reuses the ordinary installation checks. A receipt records Tune ownership. |
| Backup | BackupArchive and MainViewModel.Backup | Include Enhanced preferences and AeonSR.ini in regular configuration snapshots. Keep the installation receipt and previous config beside the game. |
| Frame components | OptiScaler, FrameWarp, HSF, RTX Encore, MFG unlocks, ReLimiter, Display Commander and NVIDIA profiles already have their own integration | Read inventory and available configuration, calculate a single recommendation, and apply only the AeonSR options implemented here. |

## Modules

**RHI.Enhanced.Core** holds the platform-independent selection policy, pinned asset verification, installation and rollback, INI editing, frame policy, and CSV analysis. Its Windows PE and Direct3D helpers isolate platform-specific detection. The desktop adapters supply actual RHI metadata and translate the core's structured results. The companion accepts a JSON game profile, reads Windows graphics and ReShade data, and calls the same core.

Availability is a preflight assessment. An unknown driver, unsupported executable or known protection can block relevant changes. The Direct3D probe checks the default adapter. The game may select another adapter. AeonSR and its vendor runtimes make the final device, feature, and per-game interop decisions inside ReShade.

## Installation and recovery

The AeonSR v1.4.0 release descriptor pins the official HTTPS asset, its SHA-256 and length. The downloader restricts release redirect hosts and verifies the archive before moving it into the cache. Installation extracts an explicit path list. It selects one add-on bitness plus required runtime files, shaders, hosts and notices. No ReShade proxy DLL is overwritten.

The game directory holds a .rhi-enhanced sidecar with an exclusive deployment lock, a receipt of owned paths and SHA-256s, original configuration bytes and the latest previous INI. The pending receipt precedes file moves. Runtime files and configuration precede the loadable add-on. Repeating the same settings resumes an interrupted install when files still match. Rollback first stops the managed add-on from loading, then removes matching files and restores the original config. A foreign file or reparse point blocks mutation. Safe Launch moves the add-on out of the loader's search location and verifies it before moving it back.

The pin is fixed for this release. Applying the same release can restore missing assets. A future pin change should retain old receipt readers and verify upgrades on Windows. The recovery path for version changes is rollback followed by install after keeping the previous INI. Ship expanded release metadata only after checking the actual ZIP and its notice files.

## Frame policy

The planner takes the display mode, VRR range, multiplier, selected stage, confirmed active tools and optional measurements. Balanced and Maximum Motion Clarity require an observable base rate and use different base floors. GPU Busy and CPU Busy provide bottleneck hints. GPU utilization, VRAM pressure, pacing and reliable latency samples can steer the recommendation away from generation. Custom lets the user choose a ceiling and supplies explicit external stage selection.

The 0.25 ms VRR headroom is a planning choice for AeonSR and generic caps. ReLimiter recommendations use the same refresh-dependent VRR formula documented in upstream RHI. At 154 Hz and 2×, an AeonSR plan estimates a 148 displayed FPS ceiling and chooses a 74 FPS real-frame cap. The engine converts an integer base cap downward. The ReLimiter planning ceiling under its formula is 147 FPS, so a verified pre-generation ReLimiter would use 73 FPS. A verified post-generation limiter takes the displayed target directly. A verified active Reflex cap controls the session and leaves the numeric write target empty. Confirm the effective rate using telemetry.

The managed AeonSR policy edits the v1.4.0 pre-generation cap and shader generator settings. It can select AeonSR low latency when applicable. Vulkan and some exclusive presentation paths disable that feature in AeonSR. Native, driver and external limiter options are evaluated for guidance. Apply changes for those technologies through their existing RHI or game controls. No runtime switching is required for this release. The upstream AeonSR pacer already adapts to timing changes. Further dynamic policy needs a verified in-process control interface, sustained observations, cooldowns and multiple reproducible GPU traces.

## Merge future upstream changes

Keep the upstream remote intact and fetch a dated upstream commit before updating. Merge it into the reconstruction branch first. Merge that branch into the frame-management branch. Review RHI changes to Experimental layout, Tune, game detection, backup, ReShade packaging and INI readers at each merge. Run the regular Windows CI suite, the separate Enhanced tests, and smoke-test both architecture paths and a representative game before publishing.

Keep the desktop app in a separate portable install. The normal RHI app updater offers upstream builds. Applying one over RHI Enhanced replaces the experimental app files. Use the matching fork build for a fork update. Existing component and manifest updates continue through upstream RHI.
