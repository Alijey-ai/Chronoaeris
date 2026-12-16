# CHRONOAERIS 3.0.0-rc.9 — The File Time Machine

**Find. Trace. Recover. Preserve.**

Source-only pre-release for Windows x64. Start with [the build guide](https://github.com/Alijey-ai/Chronoaeris/blob/v3.0.0-rc.9/README.md) or [les instructions en français](https://github.com/Alijey-ai/Chronoaeris/blob/v3.0.0-rc.9/README.fr.md).

## What changed

Key rotation now authenticates the payload of every existing v2 entry before appending a generation. A damaged record blocks rotation. Office analysis checks member CRCs and reads selected intact XML in memory when the ZIP directory is incomplete. Search avoids redundant name decoding and filter redraws. Before legacy imports Smart Shield verifies a separately keyed encrypted backup in the same parent. Reserve space for two extra copies and keep an offline backup. Chronology requires strictly ordered dates for replacement suggestions. Comparison covers additional Office structures, simple PDF text objects, DXF counts and BMP pixels. Settings offers integrity checks, DPAPI key rotation and restartable copying from a read-only v1 vault. Local tests restored all three synthetic imports after a forced interruption. Eight integration copies matched their reference hashes. The format awaits independent review.

File DNA remains experimental. The rc.8 Office replay now passes all 2,000 pairs, including 100 missing ZIP tails. On a new 2,400-pair synthetic set each of DOCX and XLSX had 540 TP, 600 TN, 0 FP and 60 FN (100% precision, 90% recall, 94.74% F1). All 120 misses had damaged member data. Evidence from intact parts of a truncated container cannot certify a usable document.

## What to try

- Search selected folders, preview a match and compare candidate versions with File DNA, Time Machine and Smart Compare.
- Trace a project, review missing files and copy surviving versions to a safe destination.
- Configure Smart Shield for future changes. Switch between English and French, light and dark themes.

## Verify the download

Download the named source ZIP and its SHA-256 sidecar. From PowerShell in the download directory, run the following check before extracting.

```powershell
$zip = 'Chronoaeris-3.0.0-rc.9-source.zip'
if ((Get-FileHash $zip).Hash -ne (Get-Content "$zip.sha256").Split(' ')[0]) { throw 'Checksum mismatch' }
```

That digest applies only to the named ZIP. GitHub generates its own additional source archives. The CycloneDX source inventory lists each tracked file and SHA-256. The notices preserve third-party attribution. No Windows executable, installer or bundled .NET runtime is provided.

## Validation and limits

41/41 local engine checks passed along with WPF checks in both languages and themes. File DNA reached 100% precision, recall and F1 across 6,968 labelled synthetic pairs, including known regression cases. This gives no guarantee on real files.

Physical media recovery and a fresh Windows 11 environment remain unqualified. The documented public build disables experimental image-range export. Use only a healthy workstation and synthetic inputs for testing. Never write to an investigated disk. Overwritten or TRIM-discarded bytes cannot be recovered. New vault entries use AES-256-GCM. The index, v1 originals and extracted copies remain readable. Key loss can permanently prevent decryption. Back up the v2 folder and Windows profile together. See [migration and recovery](https://github.com/Alijey-ai/Chronoaeris/blob/v3.0.0-rc.9/docs/Encryption.md).

Original code and documentation use MIT. Artwork and third-party terms are separate. CHRONOAERIS remains a working name pending trademark verification. Binary redistribution remains under review.
