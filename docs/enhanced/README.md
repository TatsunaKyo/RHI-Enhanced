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

The source base is RHI commit **011c6b68be6a68450efef82b5080c47a230ec5a9**, with upstream desktop version 2.9.6.7. The companion was cross-published for x64 Windows. The desktop source passed a compiler-only WinUI reference check. Building and running the regular WinUI desktop app requires Windows tooling. Game and GPU validation is pending.
