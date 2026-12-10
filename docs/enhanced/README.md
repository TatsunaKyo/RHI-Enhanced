# RHI Enhanced 0.1.0 experimental

RHI Enhanced adds two per-game groups to RHI's **Experimental** section. Universal Super Resolution manages AeonSR v1.4.0. Intelligent Frame Management calculates a pacing target, can apply AeonSR frame generation, and compares PresentMon CSV captures. The portable Windows companion offers the same AeonSR deployment and pacing code from a terminal alongside an existing ReShade installation.

| Document | Contents |
| --- | --- |
| [User guide](user-guide.md) | Desktop and portable usage, configuration, rollback and benchmark capture |
| [Architecture](architecture.md) | Upstream extension points, file ownership, timing rules and upstream merges |
| [Compatibility](compatibility.md) | APIs, GPUs, backend capabilities and limitations |
| [Validation](validation.md) | Build and test evidence, Windows game matrix and Red Dead Redemption 2 checklist |
| [Build](build.md) | SDK, build commands and Windows packaging |
| [Reference audit](references.md) | Upstream snapshots, known issues and licenses |
| [Changelog](changelog.md) | Experimental release scope |

The fork includes RHI 2.9.6.8 and upstream changes through **9bd0215b6b1255148d1bc498a7397e29ceeeb59f**. On x64 Windows, extract the desktop ZIP and open **RHI.exe**. The Windows build workflow compiles the desktop app and verifies its setup window. Game and GPU validation is pending. [GitHub downloads](https://github.com/TatsunaKyo/RHI-Enhanced/releases)
