<p align="center"><img src="docs/brand/banner.svg" width="620" alt="CHRONOAERIS — The File Time Machine"></p>

# CHRONOAERIS
## The File Time Machine

**Find. Trace. Recover. Preserve.**

[![Windows x64](https://github.com/Alijey-ai/Chronoaeris/actions/workflows/windows.yml/badge.svg?branch=main)](https://github.com/Alijey-ai/Chronoaeris/actions/workflows/windows.yml) · [v3.0.0-rc.9](https://github.com/Alijey-ai/Chronoaeris/releases/tag/v3.0.0-rc.9) · [English](README.md) · [Français](README.fr.md)

Which drawing did you send on Friday? A week later, the name has changed and three folders contain different revisions. CHRONOAERIS searches local files, connects likely versions and shows what changed before you copy a candidate to a safe destination.

> **Source-only pre-release for Windows x64.** Build with the .NET 10 SDK. No installer, executable or bundled runtime is distributed. Test first with disposable files on a healthy computer.

![The installed application in an empty workspace](docs/screenshots/installed.png)

## From a filename to a version you can check

| Workspace | What to do |
|---|---|
| Universal Search | Index selected folders. Filter by name, extension, size or date. Natural Search understands a limited set of English and French phrases locally. |
| File DNA | Inspect suggested relationships across renames and edits. Exact duplicates require equal lengths and full SHA-256 matches. Review probable links yourself. |
| Time Machine | Step through dated observations, preserved versions and recovery events. A historical record can outlive the file it describes. |
| Project Recovery | Follow relationships in the project graph. Review missing items and copy selected files or a project into a separate destination. |
| Smart Compare | Check text, selected document structures, metadata or byte differences side by side. Confirm the copy in a trusted native viewer. |
| Smart Shield | Choose files or folders to monitor, set retention and quota limits, and verify the local version vault. Monitoring requires the application to be running. |

| Version history | Project relationships |
|---|---|
| ![Dark timeline](docs/screenshots/dark-timeline.png) | ![Project graph](docs/screenshots/projects.png) |
| **Compare revisions** | **Preview a match** |
| ![Comparison](docs/screenshots/compare.png) | ![Preview](docs/screenshots/preview.png) |

The opening screenshot shows the installed client with no indexed folders. All examples use synthetic files. [Dark mode](docs/screenshots/english-dark.png) · [Natural Search](docs/screenshots/natural-search.png) · [Smart Shield](docs/screenshots/shield.png)

## Build and run

Use a healthy Windows x64 machine with PowerShell 7 and a patched .NET 10 SDK. Extract the source ZIP and open PowerShell in the folder containing `RecoverDesk.slnx`. The SDK may need network access for restore. The app works offline.

```powershell
dotnet build RecoverDesk.slnx -c Release -p:PublicRelease=true
dotnet run --project tests/RecoverDesk.Tests -c Release --no-build
dotnet run --project src/RecoverDesk.App -c Release --no-build
```

Stop if a command fails. Keep `PublicRelease=true` for the public build to disable experimental range export. There is no need to run the maintainer's deployment scripts. Existing installations share their historical profile. Use a disposable Windows account for an independent trial.

1. Choose **Select folders** and add a folder containing a few synthetic revisions.
2. Search for `*.dwg`, inspect the preview and open **Time Machine**. Compare two available versions.
3. Copy to a new destination and verify the bytes with `Get-FileHash`. Enable **Smart Shield** explicitly if you want to keep future versions.

## Keep versions safely

Open **Settings** to check the DPAPI key and last integrity check. Choose **Encrypt legacy copies** to copy v1 without changing it. Back up the entire v2 folder and the original Windows profile. Verify the backup before relying on it. [Settings screenshot](docs/screenshots/vault.png) · [Installation and rollback](docs/Installation.md)

## Architecture

```mermaid
flowchart LR
  F[Selected folders] --> I[Local index]
  I --> S[Search and preview]
  S --> D[File DNA]
  D --> T[Time Machine and projects]
  V[Smart Shield vault] --> T
  T --> C[Smart Compare]
  C --> R[Verified copies]
  E[Surviving files] --> R
```

A WPF client calls the C# engine in the current user session. Internal RecoverDesk identifiers preserve existing settings and storage. See the [architecture](docs/Architecture.md) and [test procedures](docs/Validation.md).

## Coverage and limits

- **Files** — DWG, BAK and SV$ signatures and binary evidence, selected ASCII DXF structures, DOCX, XLSX and XLSM content, limited legacy Office, PDF, image and text inspection. No CAD reconstruction, macro execution, formula recalculation or OCR.
- **Filesystems** — Windows-accessible folders and experimental inspection of selected NTFS, FAT32 and exFAT image layouts. Dedicated physical-device qualification and clean Windows 11 validation are pending. See the [support matrix](docs/Support.md).
- **Preservation** — Never run, install, build or store results on a disk under investigation. Work from a read-only image on a healthy machine. Recover to another physical device. Physically overwritten bytes and data discarded by TRIM cannot be reconstructed. Search for a surviving copy.

## Measurements

On one Windows x64 workstation the public profile passed 40 engine checks. A synthetic scan of 12,000 entries took 1.58 seconds. Median times in that run were 23.58 ms for a 5,000-item timeline and 4.61 ms for a 200-line comparison. Hardware, caching and data shape affect these results.

File DNA scored **100% precision, recall and F1 on 6,968 labelled synthetic pairs** across three sets (2,048 validation, 2,400 replay, 2,520 audit). There were 3,484 true positives and 3,484 true negatives, with zero errors in those sets. The replay includes previously known cases. Real documents can differ substantially. [Method and limitations](docs/Qualification-DNA.md)

## Privacy, contribution and terms

File DNA remains experimental. The rc.8 Office replay now passes all 2,000 pairs, including 100 missing ZIP tails. On a new 2,400-pair synthetic set each of DOCX and XLSX had 540 TP, 600 TN, 0 FP and 60 FN (100% precision, 90% recall, 94.74% F1). All 120 misses had damaged member data. Evidence from intact parts of a truncated container cannot certify a usable document.

The app has no telemetry or cloud index. Local metadata, recovered files and vault contents can be sensitive. New Smart Shield versions and manifests use AES-256-GCM with a Windows user-bound key. The index, v1 originals and restores remain readable. Losing the keys can permanently prevent recovery. See [migration, rotation and backup](docs/Encryption.md) and [privacy](PRIVACY.md). Restrict access and never execute untrusted recovered files. [Report a security issue privately](SECURITY.md).

The [roadmap](docs/Roadmap.md) prioritizes independent validation, broader document coverage and preservation safeguards. [Contribute with synthetic examples](CONTRIBUTING.md) · [Changelog](CHANGELOG.md) · [Release notes](RELEASE-NOTES.md)

Original code and documentation © Ali Jamil under [MIT](LICENSE). The [working brand and artwork](BRAND.md) have separate terms. Trademark clearance remains pending. [Notices](THIRD-PARTY-NOTICES.txt) · [License inventory](LICENSE-INVENTORY.md) · [Source SBOM](https://github.com/Alijey-ai/Chronoaeris/releases/download/v3.0.0-rc.9/Chronoaeris-3.0.0-rc.9-source.cdx.json)
