# Reference audit

The snapshots below were checked on 2026-12-10. The defaults and issues are from the upstream projects. Release URLs and exact release source were used for AeonSR and DLSS5 ReShade AIO rather than deriving INI keys from the latest default branch.

| Project | Verified head | Release or SDK checked | Licensing and integration finding |
| --- | --- | --- | --- |
| [RHI](https://github.com/RankFTW/RHI) | 011c6b68 | [RHI-2.9.6.7](https://github.com/RankFTW/RHI/releases/tag/RHI-2.9.6.7) | GPL-3.0. Existing WinUI entry points, updates, Tune, backups and add-on management serve as the base. |
| [AeonSR](https://github.com/BarbatosAWLS/AeonSR) | 9ae29cc0 | [v1.4.0](https://github.com/BarbatosAWLS/AeonSR/releases/tag/v1.4.0) at 9ae29cc0 | MIT for original code. Vendor runtimes have their own terms. All release notice files are installed with the selected architecture. |
| [DLSS5 ReShade AIO](https://github.com/kibblerz/DLSS5-Reshade-AIO) | 09301f55 | [v2.2.4](https://github.com/kibblerz/DLSS5-Reshade-AIO/releases/tag/v2.2.4) at 5947a3d1 | Apache-2.0 and upstream NOTICE for the original code. The pinned initialization uses a private NR runtime even with NR disabled. Both ZIPs omit NVIDIA runtime binaries. |
| [ReShade](https://github.com/crosire/reshade) | 3d182107 | [6.8.0](https://reshade.me/) from the official site | BSD-3-Clause. The full add-on build loads from the configured ADDON search directory. |
| [OptiScaler](https://github.com/optiscaler/OptiScaler) | a00b7229 | [v0.9.5](https://github.com/optiscaler/OptiScaler/releases/tag/v0.9.5) | GPL-3.0. Replaces an existing upscaler integration with varying DX11, DX12 and Vulkan support. RHI already manages it. |
| [Streamline](https://github.com/NVIDIAGameWorks/Streamline) | 625db07d | [v2.14.16](https://github.com/NVIDIAGameWorks/Streamline/releases/tag/v2.14.16) | MIT-style source notice with separate SDK and binary terms. Requires cooperation with the application's render and presentation flow. |
| [NVIDIA Optical Flow SDK](https://developer.nvidia.com/optical-flow-sdk) | SDK documentation | [5.0](https://docs.nvidia.com/video-technologies/optical-flow-sdk/) | NVIDIA's SDK and driver terms apply. Hardware Optical Flow depends on supported NVIDIA hardware and driver. The AeonSR route uses shader flow. |
| [PresentMon](https://github.com/GameTechDev/PresentMon) | 02aa0982 | [v2.6.1](https://github.com/GameTechDev/PresentMon/releases/tag/v2.6.1) | MIT for PresentMon source. The console CSV and its released frame labels are documented integration boundaries. |
| [Special K](https://github.com/SpecialKO/SpecialK) | 56d99dc7 | [SK_26_10_10](https://github.com/SpecialKO/SpecialK/releases/tag/SK_26_10_10) | GPL-3.0. Its pacing and Reflex integrations are alternatives with a separate presentation hook. This release adds no Special K deployment. |

### Release files

- AeonSR v1.4.0 has a single ZIP with both add-on architectures and shared runtimes. Verified SHA-256 **c60bd3d6d7ea5117744faeef264c71c659bb39e34ea38a816bb4695e56089cba**. The download is 161,190,987 bytes. [Release asset](https://github.com/BarbatosAWLS/AeonSR/releases/download/v1.4.0/AeonSR-v1.4.0.zip)
- DLSS5 ReShade AIO x64 SHA-256 **38493d801646fce46c6caa5f0d9869c5079d09247c94368e163a7c5fb8fd38ee**. The x86 carrier ZIP SHA-256 is **4fc48ccd5e6ca144b20d47fd049cfbc9b888d4f0fb7e87847a6d72a967491fed**. Both layouts and digest values were checked. [Official checksum asset](https://github.com/kibblerz/DLSS5-Reshade-AIO/releases/download/v2.2.4/DLSS5-ReShade-AIO-v2.2.4-SHA256.txt)
- PresentMon v2.6.1 x64 console asset SHA-256 **809c339627136cb618b1c702a330045614d90bed42a9a4c74f0d817d8142845a** per the upstream release. Install it separately to capture data. [Official release](https://github.com/GameTechDev/PresentMon/releases/tag/v2.6.1)

### Known issues reviewed

- AeonSR reports a Vulkan startup crash in Red Dead Redemption 2 and a 32-bit OpenGL FG display issue. Gameplay validation is required for these presentation routes. [AeonSR issue 19](https://github.com/BarbatosAWLS/AeonSR/issues/19) · [AeonSR issue 15](https://github.com/BarbatosAWLS/AeonSR/issues/15)
- AIO has reports of a standalone feature creation exception and Vulkan chapter-load stalls. The required runtime check is visible in the v2.2.4 source before its NR toggle is used to evaluate a frame. [AIO issue 6](https://github.com/kibblerz/DLSS5-Reshade-AIO/issues/6) · [AIO issue 2](https://github.com/kibblerz/DLSS5-Reshade-AIO/issues/2) · [AIO initialization source](https://github.com/kibblerz/DLSS5-Reshade-AIO/blob/v2.2.4/addon/src/nr-standalone.cpp#L2894-L3034)
- OptiScaler tracks an intermittent RDR2 DX12 startup error and a Linux/NVIDIA OptiFG overlay issue. [OptiScaler issue 1381](https://github.com/optiscaler/OptiScaler/issues/1381) · [OptiScaler issue 1374](https://github.com/optiscaler/OptiScaler/issues/1374)
- Streamline has open Vulkan lifetime, driver fallback and pacing issues relevant to any dynamic switching proposal. Its Reflex guide exposes explicit frame timing settings for a cooperating game. [Streamline issue 138](https://github.com/NVIDIAGameWorks/Streamline/issues/138) · [Streamline issue 132](https://github.com/NVIDIAGameWorks/Streamline/issues/132) · [Reflex guide](https://github.com/NVIDIAGameWorks/Streamline/blob/v2.14.16/docs/ProgrammingGuideReflex.md)
- PresentMon v2.6.1 has reports of missing display captures on a Windows 11 build and zero simulation FPS with FSR/AFMF. Its console code labels Intel XeSS-FG and AMD AFMF explicitly and may fold repeated or unclassified rows into Application. The importer keeps generated counts unavailable without explicit labels. [PresentMon issue 748](https://github.com/GameTechDev/PresentMon/issues/748) · [PresentMon issue 742](https://github.com/GameTechDev/PresentMon/issues/742) · [CSV output implementation](https://github.com/GameTechDev/PresentMon/blob/v2.6.1/PresentMon/CsvOutput.cpp)
- Special K has an open Vulkan Reflex/present-ID issue. [Special K issue 445](https://github.com/SpecialKO/SpecialK/issues/445)

### Distribution and attribution

The fork retains RHI's GPL-3.0 license and credits. The companion distribution includes the .NET license and third-party notices. AeonSR stays a separate pinned official download. The release ZIPs are never repackaged into the companion. All extracted AMD, Intel, NVIDIA and AeonSR license files are retained. User-supplied NVIDIA software requires a source and terms that permit its use. [AeonSR notice files](https://github.com/BarbatosAWLS/AeonSR/blob/v1.4.0/THIRD-PARTY-NOTICES.md) · [AIO notice](https://github.com/kibblerz/DLSS5-Reshade-AIO/blob/v2.2.4/NOTICE) · [PresentMon license](https://github.com/GameTechDev/PresentMon/blob/v2.6.1/LICENSE.txt)
