<p align="center"><img src="docs/brand/Chronoaeris.png" width="372" alt="CHRONOAERIS — The File Time Machine"></p>

# CHRONOAERIS 3.0.0-rc.6 · Windows x64

**Find. Trace. Recover. Preserve.**

Internal evaluation only. This standalone build includes .NET 10 and WPF. Extract the complete package on a healthy workstation. Compare the SHA-256 of Chronoaeris.exe with SHA256.txt before launching. The executable has no Authenticode signature. Windows may display a reputation or publisher warning. No clean Windows 11 acceptance test or download reputation test has been completed.

## Changes and validation

- Added distributed document and binary markers to File DNA. Exact matches still require a full SHA-256 and equal length. Review each proposed relationship before recovery.
- The previous 216 misses and three incorrect links now classify as intended. A separate new synthetic test contains 1,260 positive and 1,260 negative relationships. All matched the labels on three local runs. This result does not establish accuracy on other documents.
- 36/36 engine checks passed locally. Eight generated files were copied with matching SHA-256. During rc.5 testing, seven reopened successfully in Word, Excel or AutoCAD. The PDF received byte verification only.
- CHRONOAERIS now uses the approved clock and orbit emblem throughout Windows, the sidebar, About dialog and Search. The managed shortcut is Chronoaeris.lnk. The old executable and shared RecoverDesk profile remain in place.

## Limitations

Image tests cover selected synthetic NTFS, FAT32 and exFAT layouts. The internal build retains experimental export only to an identified separate physical disk. Public builds disable range export. Dedicated-device validation remains pending. Surviving copies may help when the original bytes were overwritten or discarded by TRIM. CHRONOAERIS cannot recreate those lost bytes. No geometry reconstruction or arbitrary filesystem repair.

Keep LICENSE, THIRD-PARTY.md, licenses/ and sbom.cdx.json together. Review the distribution conditions and account ownership before any external release.

## Distribution documentation

The readiness package adds upstream WPF and Windows Forms notices, the [component license inventory](LICENSE-INVENTORY.md), bilingual documentation and synthetic screenshots. The rc.5 inventory remains archived. Use the SBOM and checksum supplied with this build. Keep the complete folder. See the [French release notes](RELEASE-NOTES.fr.md).
