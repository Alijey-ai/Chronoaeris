# Support and recovery limits

**Qualified in the lab** covers stable, accessible copies with verified hashes, version retention, supported search and manual comparison on the documented fixtures. File DNA associations require human review. **Experimental** includes recovered image ranges, incomplete document interpretation and the filesystem subsets below. Public-release builds permit inspection only for image ranges including MFT bytes and carved fragments. **Unsupported** includes restoration of physically overwritten data, arbitrary filesystem repair, encryption bypass and reconstruction of missing DWG geometry.

| Source | Supported scope | Boundaries |
|---|---|---|
| Windows directory enumeration | Accessible local files, folders, Unicode, extensions, hidden and system entries, optional content and duplicates | Permission checks, exclusions and reparse points limit coverage. Removable and reachable network paths depend on Windows access. Live USB and SMB qualification is pending. |
| Existing backups | Application locations, selected caches, accessible Recycle Bin items, protected versions, supplied history and snapshot folders | Only local surviving copies. No creation or deletion of VSS snapshots, cloud download or bypass of locked files. |
| USN v2 and MFT exports | Imported names and timestamps, compatible resident bytes | No continuous privileged journal access. An MFT modification date cannot date deletion. |
| NTFS partition image | VBR at offset zero, 512-byte sectors, 1024-byte records, contiguous MFT and bitmap, bounded resident and mapped free non-resident runs | Experimental. Fragmented user data can be joined when the map survives. Unsupported layouts, encrypted or sparse streams and allocated ranges excluded. |
| FAT32 image | Deleted short entry in supported root directory, one free cluster | No arbitrary directory tree, long-name reconstruction or fragmented chains. |
| exFAT image | Supported root entry set, allocation bitmap and contiguous data | No arbitrary FAT chains or general volume repair. |
| Raw image | Contiguous PDF and JPEG signature candidates | May include allocated bytes, fragments or false positives. A signature cannot prove deletion. |

Use a read-only working image on a healthy machine. Image extraction requires an identifiable separate physical disk. Ambiguous destinations are refused. Synthetic tests do not establish real hardware support. Once physically overwritten or unavailable after TRIM, bytes cannot be reconstructed. Use another surviving copy.

| Family | Investigation and comparison |
|---|---|
| DWG, BAK, SV$ | Signature, version, hash, available metadata and binary comparison. Native opening remains necessary. No geometry. |
| DXF | Selected ASCII entity, layer and block codes. No CAD rendering. |
| DOCX, XLSX, XLSM | Selected XML paragraphs, worksheet membership, cells, stored values and formulas. No layout fidelity, recalculation or macros. |
| DOC, XLS, ASD, WBK | Recognition where applicable, container checks, surviving copies and binary evidence. No complete semantic diff. |
| PDF | Limited page markers and readable strings. No dependable per-page rendering, OCR, decryption or general compressed text extraction. |
| Images | Header and dimension checks where supported. Pixel changes limited to compatible uncompressed 24-bit BMP of matching size. |
| Text and source | Bounded text, line changes, identifiers and sequences. |
| Archives and generic files | Signatures where known, size, SHA-256, sampled blocks and positional changes within reader limits. No general archive restoration or execution. |

A proposed relationship is reviewable. A confirmed link records a user decision for this session. Equal file hashes establish byte identity within the read scope. Neither proves authorship. Time Machine displays known or explicitly inferred events. It cannot supply a complete history without sources. Smart Shield retains versions after a stable read and may miss short-lived replacements. See [usage and limits](File-Intelligence.md).

## Storage compatibility

Smart Shield stores new versions on local Windows storage with ACL support. Use NTFS for the vault even when source media use another filesystem. Legacy RecoverDesk-Vault is read-only. v2 requires the Windows DPAPI profile. [Backup, migration and verification](Encryption.md). The readable index and user-selected exports have separate privacy requirements.

Smart Compare can show paragraph style identifiers, worksheet order, direct PDF page-object references for simple text, DXF entity counts and supported BMP pixels. PDF object IDs are not visual page numbers. No OCR, formula evaluation, CAD geometry or guaranteed Office lineage. [Office challenge](Qualification-DNA.md)

| rc.9 input | Evidence | Limit |
|---|---|---|
| DOCX / XLSX with truncated ZIP directory | Complete CRC-checked parts in File DNA | Partial evidence only. No repair, encryption, ZIP64 or data descriptors in this fallback. |
| Deleted records and signatures | Bounded offline image inspection | Experimental. A record does not establish recoverable content. Physical media remain unqualified. Stable and PublicRelease builds block experimental range export. |
| Overwritten or TRIM-discarded regions | No content recovery | Preserve the source and use an independent destination. |
