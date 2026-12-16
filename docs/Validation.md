# Local qualification

## Source candidate 3.0.0-rc.8

Windows x64, SDK 10.0.405. Both profiles passed 40/40 checks. Eight synthetic integration files matched. Bilingual WPF checks passed in both themes including 40 stress cycles. On 1.2 million synthetic entries the warm P95 was 1.25 ms and unseen negative P95 was 42.57 ms. These figures describe local runs only. [File DNA results including missed cases](Qualification-DNA.md) · [Vault review](Vault-review.md). Clean Windows, independent review and physical-media recovery are still pending.

## Source candidate 3.0.0-rc.7

On Windows x64 with .NET SDK 10.0.405 the engine passed 40/40 checks in both profiles and 8/8 local synthetic integration copies matched SHA-256. WPF passed the bilingual workflow, theme checks, encrypted record verification and 40-cycle stress run. Regression coverage includes interrupted v1 migration, repeated import, rotation, missing seals, swapped frames, modified tags and a complete same-profile backup restore. The three frozen DNA runs reproduced 3,484 TP and 3,484 TN. An extra project schedule test distinguished a renamed copy, a plausible revision and a weak shared-header hint. These are synthetic cases. There is no independent field accuracy estimate.

Clean Windows, SmartScreen, cross-install key recovery, physical forensic media and third-party cryptographic review are unqualified. [Procedure](Encryption.md)

## Public source candidate 3.0.0-rc.6

Windows x64, .NET 10.0.405 SDK, public restrictions enabled. The engine passed 36 of 36 checks. The WPF suite passed in English and French, light and dark. See [the hosted runs](https://github.com/Alijey-ai/Chronoaeris/actions/workflows/windows.yml) for independent CI status. The reference measurements below belong to the earlier build.

## Historical qualification · 3.0.0-rc.5

Local Windows x64, SDK 10.0.405, PowerShell 7, runtime packs 10.0.16. The badges reflect this computer on 2026-12-15. Hosted Actions have not run. The Release build passed 36/36 core tests and 8/8 integration copy checks on generated inputs. The WPF checks include English and French, both themes, reduced motion, resizing, preview, sorting, recovery and restored settings. Word, Excel and AutoCAD reopened the seven corresponding copies. The PDF received byte verification only.

The [independent synthetic qualification](Qualification-DNA.md) is the release gate. The new holdout reached 100% precision and recall on 2,520 synthetic pairs. External validation remains pending. The table below documents the earlier generator for regression comparison. See [security](Security-review.md), [licensing](License-review.md) and [dependencies](Dependency-audit.md).

Run from a safe workstation only. Use the WPF checks for the [synthetic demo](File-Intelligence.md). See [benchmark procedures](Compilation.md) for the first interactive response and package comparison.

```powershell
dotnet build RecoverDesk.slnx -c Release
./scripts/Measure-IndependentDna.ps1 -Output artifacts/independent -Enforce
./scripts/Measure-IndependentDna.ps1 -Output artifacts/holdout -Audit -Enforce
dotnet run --project tests/RecoverDesk.Tests -c Release --no-build -- --scan-endurance
dotnet run --project tests/RecoverDesk.Tests -c Release --no-build
dotnet run --project tests/RecoverDesk.Tests -c Release --no-build -- --dna development
dotnet run --project tests/RecoverDesk.Tests -c Release --no-build -- --dna validation
dotnet run --project tests/RecoverDesk.Tests -c Release --no-build -- --million
dotnet run --project tests/RecoverDesk.Tests -c Release --no-build -- --filesystem
dotnet run --project tests/RecoverDesk.UiChecks -c Release --no-build -- artifacts/demo
./scripts/Apply-LocalUpdate.ps1 -SelfTest
./scripts/Publish.ps1
./scripts/Measure-Portable.ps1 -Isolated -Executable release/Chronoaeris.exe -Output artifacts/startup.json
```

| Set | TP | FP | TN | FN | Precision | Recall | F1 |
|---|---:|---:|---:|---:|---:|---:|---:|
| Development |256|0|256|0|100%|100%|100%|
| Held out |1024|0|1024|0|100%|100%|100%|

[Per-format development results](development.csv) · [Per-format validation results](validation.csv). Each split uses unique seeds and alternate layouts from the same generator. Cases include renamed versions, exact copies, shared templates and partial overlaps. These earlier splits are now regression sets. Minimal format samples do not represent independent customer data or native DWG. Zero observed false positives does not imply zero risk.

Benchmark synthetic metadata and generated files separately. The million-row command includes first, cached and unseen negative terms. The desktop probe requires the installed shortcut. Run it only after deployment on a healthy workstation.

```powershell
./scripts/Measure-Interactive.ps1 -DesktopShortcut -Output artifacts/shortcut.json
$env:SAVETRACE_EXTENDED_TEST='long'
dotnet run --project tests/RecoverDesk.UiChecks -c Release --no-build -- artifacts/stress --stress
```

The long mode runs 1,800 cycles with ten superseded searches per final query. The scan endurance test verified 424,448 hashes over 90 seconds under concurrent load. Multi-day behaviour remains open.

Minimal NTFS, FAT32 and exFAT image fixtures recovered matching reference bytes through the transfer primitive. The public export operation refused same-disk output. No physical-device qualification or clean runtime-free Windows acceptance. See [limits](Support.md).

## rc.9 local measurements

On 1.2 million synthetic entries the warm P95 measured 1.13 ms and unseen negative P95 48.78 ms. A separate 5,020-entry filesystem index took 101.75 ms to construct. [Office matrix](Qualification-DNA.md). No clean Windows 11 or dedicated physical-media qualification.
