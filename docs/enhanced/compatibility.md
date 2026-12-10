# Compatibility and known limitations

| Backend | Deployment and runtime requirements | Workload behavior | Experimental status |
| --- | --- | --- | --- |
| Native game integration | Game and vendor requirements apply. RHI can identify installed DLSS files. Confirm the feature in the game. | A lower internal resolution can reduce workload. Native anti-aliasing keeps full render resolution. | Preferred when the game exposes the feature. Uses the game's controls. |
| AeonSR v1.4.0, x64 | x64 Windows, x64 game, matching ReShade add-on build, Direct3D 12-capable GPU and working driver even on bridged APIs. | Native temporal AA or post-processing reconstruction. Compatible DX10/11 render-scale detection can alter actual game workload. | Verified asset deployment and configuration. Windows runtime validation pending. |
| AeonSR v1.4.0, x86 | x64 Windows, x86 game, x86 ReShade add-on build and AeonSR's included x64 host. Same engine capability requirements. | Same categories as x64. Sharing and copy overhead vary by API and game. | Verified architecture-specific deployment. Game interoperability pending. |
| DLSS5 ReShade AIO v2.2.4 | Its x64 pipeline requires a coherent private NR, DLSS and bridge DLL set at startup. x86 also needs a second ReShade installation in its carrier. | Game resolution can be changed separately. AIO's source override affects its own input. | Both official ZIPs were verified. The backend shows its initialization blocker and is unavailable for managed installation in this release. |

### API support

| API | AeonSR documented route | RHI Enhanced handling |
| --- | --- | --- |
| DirectX 9 | ReShade plus Direct3D 12 bridge | x86 and x64 preflight. Confirm the bridge and depth availability in-game. |
| DirectX 10 and 11 | Shared resources with Direct3D 12. Compatible game render scale can be used. | x86 and x64 preflight. Actual game render-scale success requires a matching target. |
| DirectX 12 | Native engine device or x86 host route | x86 and x64 package selection. Runtime results need Windows testing. |
| Vulkan | ReShade layer and external-memory bridge | Requires RHI's Vulkan layer or a verified portable Vulkan ReShade registration. A competing local DXGI proxy blocks the route in this release. |
| OpenGL | External-memory bridge | x86 and x64 preflight. Confirm extensions and host interop in-game. |
| Unknown API, unsupported executable bitness or Arm64 host | Outside this release's deployable matrix | Installation is blocked. |

### Reconstruction features

| Feature | Behavior in this release |
| --- | --- |
| DLSS, DLAA, Transformer presets | RTX hardware and a readable NVIDIA driver version for DLSS. Native quality selects DLAA. Default and presets J, K, L and M follow AeonSR v1.4.0. Exact runtime and driver support is decided by NVIDIA NGX and the add-on. |
| FSR | AeonSR's shipped FSR providers select the runtime supported by the device. Provider selection, FSR Lite and user-supplied variants are outside the managed controls. |
| XeSS | Direct3D 12 Shader Model 6.4 or newer where reported, with Intel's actual support query in the add-on. |
| Render input and motion | AeonSR quality modes, optional game render scale where applicable, shader optical flow, jitter, sharpness and interface preservation. Per-title arbitrary custom resolution, NVIDIA hardware Optical Flow, guaranteed native motion vectors and explicit depth-buffer selection are outside managed AeonSR controls. Use the overlay for diagnostics and controls available there. |
| Neural Rendering | Independently off by default. Local compatible vendor runtime and hardware are prerequisites for enabling. The experimental package contains no NR library. |
| ReShade with custom add-on paths, wrappers, Luma, FrameWarp or AIO | Some combinations use a competing loader or presentation route. The desktop integration blocks known conflicting deployments. Further combinations require per-title testing. |

### Frame-management features

| Feature | Detection and control |
| --- | --- |
| AeonSR frame generation | Applies its own shader generator, multiplier, pre-generation cap and supported AeonSR low latency. Vendor-specific generators remain available in the AeonSR overlay subject to its requirements. |
| Native DLSS FG/MFG, FSR FG, XeSS FG | Plans against supported API, multiplier and known device requirements, plus user-confirmed current state. Game keeps control of activation and hardware availability. |
| HSF, RTX Encore, Universal MFG, OptiScaler, NVIDIA Smooth Motion | RHI scans existing installations and supported NVIDIA profiles. Installed competing injectors block automated AeonSR generation. Use their existing controls for changes. |
| ReLimiter, Display Commander, game cap, driver cap | Plans a single cap and honors verified pipeline stage. An external cap with an unverified stage and active FG receives no numeric write target. |
| Reflex, AMD Anti-Lag and XeLL | A verified Reflex automatic cap takes precedence and has a driver-selected target. The game, driver and existing controls retain management of native latency modes. |
| FrameWarp and reprojection | Potential conflict with frame generation. The engine blocks applying that combination to AeonSR. |
| VRR, VSync and HAGS | Exact active rates where Windows reports them, manual VRR range and active sync confirmation, and HAGS registry state where available. Per-monitor VRR capabilities, game HAGS requirement and driver-level activation need confirmation. |
| PresentMon | File import and A/B comparisons. Captures without useful instrumentation show unavailable metrics. CSV frame types track only what the selected release and provider can identify. An external FG window can require a second capture. |

Automatic protection checks cover RHI's known blacklist, available Steam VAC metadata in the desktop app, and recognized protection files. Use experimental add-on deployment only in unprotected offline games. The companion's inventory is narrower than the desktop's. Confirm driver frame generation, cap state and other injectors before applying its policy.
