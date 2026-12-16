<p align="center"><img src="docs/brand/Chronoaeris.png" width="350" alt="CHRONOAERIS — The File Time Machine"></p>

[![Local Windows x64 build](docs/brand/build.svg)](docs/Validation.md) [![Core regression tests](docs/brand/tests.svg)](docs/Validation.md)

# CHRONOAERIS 3.0.0-rc.6

**Find. Trace. Recover. Preserve.**

Local candidate only. Trademark review and distribution approval are pending. Use the SBOM shipped with this build. The managed shortcut Chronoaeris.lnk retains the existing RecoverDesk profile. Open Settings → About for the build number.

## Release verification

[French guide](README.fr.md) · [Release notes](RELEASE-NOTES.md) · [License inventory](LICENSE-INVENTORY.md) · [Archived rc.5 SBOM](docs/rc5/sbom.cdx.json) · [Security](SECURITY.md) · [Contributing](CONTRIBUTING.md)

| Area | What is covered | Qualification boundary |
|---|---|---|
| Search | Local metadata, filters, optional content and duplicates | Access rights apply. Refresh before relying on an older index. |
| Recovery | Accessible source copies, backups and retained versions | No reconstruction of bytes lost after overwriting or TRIM. |
| Time Machine | Recorded and inferred events from available sources | Missing sources leave gaps. |
| File DNA and Smart Compare | Identity by SHA-256 and length, possible lineage by content | 100% precision, recall and F1 on 2,520 synthetic pairs only. Review working documents manually. |
| Projects and Smart Shield | Restore selected copies and keep stable versions | Short-lived changes can be missed. Protect the plaintext vault. |
| Offline analysis | Selected NTFS, FAT32 and exFAT layouts in isolated images | Experimental. Dedicated-device validation remains pending. |

[Format and filesystem matrix](docs/Support.md) · [Test protocol](docs/Qualification-DNA.md) · [Reproduction hashes](docs/rc5/reproduction.txt)

Extract the archive only on a healthy Windows x64 machine. Check its SHA-256 against the corresponding sidecar first. Keep the notices and documentation alongside the executable. The supplied runtime is bundled. [Windows 11 acceptance without a preinstalled runtime](docs/rc5/Windows-11.md) remains pending. The original code and documentation use MIT. Publishing the branded assets and distributing the autonomous binary are separate decisions. See the [full notices](THIRD-PARTY-NOTICES.txt).

Local Windows x64 candidate. File DNA made no errors on the new 2,520 synthetic pairs. Real-world accuracy remains unverified. Review each proposed relationship before restoring a project. The standalone executable is unsigned.

Search reuses the last verified index. Press **F5** to reconcile offline changes immediately. The automatic refresh runs after a minute when Search is visible.

Find a file, trace its history and compare surviving copies on your own Windows computer. This candidate is for local evaluation only.

![CHRONOAERIS in English, dark mode](docs/screenshots/english-dark.png)

[Local results](docs/Validation.md) · [Supported formats](docs/Support.md) · [Design](docs/Design.md) · [Roadmap](docs/Roadmap.md) · [MIT for original source](LICENSE)

For the standalone build, extract the complete package on a healthy machine. Compare `Get-FileHash .\Chronoaeris.exe` to `SHA256.txt` before opening Chronoaeris.exe.

CHRONOAERIS searches existing files and folders, inspects local recovery candidates, reads selected forensic exports, compares historical versions and protects recognized application backups. The search screen opens first. Select one or more folders to build a local metadata index. Use Ctrl+F to search or enable Ctrl+Alt+F for this session. New profiles start in English and light mode. Select **Français · FR** or **English · EN** at the bottom of the sidebar to switch languages. Use **Dark mode** or **Light mode** independently. Both preferences persist. Some legacy diagnostics can remain in French.

## Investigate a file

1. Select a result and open **Time Machine**. Select **File DNA** to check the limited batch against your reference. Select **Related** to inspect matching content. An exact hash match indicates identical bytes, while shared passages or blocks only suggest a relationship. Confirm or reject associations for this session.
2. Select another file to compare against the reference or Ctrl-select two versions. **Smart Compare** reads supported fields without executing the documents. It cannot interpret DWG geometry.
3. In **Projects**, search by approximate name, `path:folder`, `after:2026-01-01` or `before:2026-12-31`. Review the graph. Restore a selection or the displayed set to a new directory. Review the SHA-256 report for skipped or missing content.
4. In **Smart Shield**, add individual files or enable project document coverage for watched folders. Verify the vault and set a retention period and quota. A preserved version is only available after a successful stable read.

Try “Find AutoCAD drawings modified yesterday” or “Show deleted PDF files from November”. Select **Edit filters** to correct the local interpretation. Search uses available evidence and cannot infer deleted content from a filename.

[Limits and reproducible demonstrations](docs/File-Intelligence.md) · [Timeline](docs/screenshots/time-machine.png) · [Project graph](docs/screenshots/projects.png) · [Comparison](docs/screenshots/compare.png)

## Workspace

Use Ctrl+B to collapse or expand navigation, Alt+P to toggle preview and Ctrl+F to focus search. Drag the preview divider or resize and reorder column headers. Right-click a result for available actions. The top-right menu restores the default search columns and preview width. Layout, theme, language and animation preferences are stored separately from recovery settings. Motion follows Windows by default.

**Safety.** Use a healthy workstation and a working copy. Never run Windows, extract the executable, build, index or store results on a physical disk being investigated. On the separate workstation set SAVETRACE_INVESTIGATION=1 to suspend application writes, deployment and monitoring. This flag cannot prevent OS writes. Never open an untrusted result. An entry in a journal is evidence of an event, with no guarantee of surviving bytes. Overwritten or TRIM-discarded data cannot be restored by CHRONOAERIS.

Use the permanent CHRONOAERIS desktop shortcut after local validation. To build on a safe Windows development machine with PowerShell 7 and a patched .NET 10 SDK, run `./scripts/Deploy-Local.ps1`. This compiles Release, runs the core and WPF suites, publishes a self-contained Windows x64 EXE and verifies its checksum before installation. Source folders and namespaces retain the RecoverDesk name. Existing data remains under the original user profile.

[Guide français](README.fr.md) · [Architecture](docs/Architecture.md) · [Build and test](docs/Compilation.md) · [Roadmap](docs/Roadmap.md)

No public release is approved. The previous RecoverDesk publication staging area is obsolete. Standalone redistribution terms and the final privacy and licensing review remain open.

![CHRONOAERIS in English, light mode](docs/screenshots/english-light.png)
