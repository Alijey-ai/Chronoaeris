# Local release review · 3.0.0-rc.5

## Scope

Review covered the application, engine, Windows manifest, local deployment scripts, test harness, workflow configuration and dependency inventory. Entry points reviewed include selected files and folders, imports, recovered content, preferences, clipboard and shell actions, vault management, indexing, package installation and recovery outputs. The packager and app operate as the logged-in user. The manifest specifies asInvoker. No driver, system-wide service, remote inference or upload endpoint is required.

## Controls and evidence

| Area | Controls and evidence | Residual limits |
|---|---|---|
| Recovery and destinations | Local paths and ancestor attributes checked. New drafts, verification against SHA-256, collision-safe final moves. Internal profile excluded. Same-disk and ambiguous forensic exports refused. PublicRelease disables range exports in Destinations and excludes these results from project recovery. | Standard user ACLs matter. Concurrent path changes and other storage configurations require further review. |
| Parsing | Passive parsers, bounded text and binary reads, archive limits, prohibited DTDs and disabled XML resolution. Generated tests cover truncation, oversized ZIPs, malformed XML and encrypted inputs. | Readers share the application process. Partial formats can be misclassified. |
| Vault and index | Authenticated encryption for v2, read-only v1 compatibility, SHA-256 verification, private ACLs for new index and preference files. Temporary index commit preserves the previous snapshot on interruption. Query candidates are rechecked for current permissions. | Legacy originals, index, aggregate reports and explicit exports remain readable. Integrity checks provide no privacy from other programs with the same user rights. |
| File opening | Explicit user action, readable-file checks, confirmation for opening a file and investigation restrictions. | Windows file associations launch external software. Only open trusted material. |
| Deployment | Versioned source, checked icon resources, verified hash, atomic replacement, previous binary retained and pending update replay tested. | The executable is unsigned. Local checksums do not authenticate a distributor. |
| Git and privacy | New allowlisted staging area, local Gitleaks scans, prohibited-data exclusions, generated demos. The historical checkout is excluded, including its author metadata. | Original artwork retains provenance metadata. Public source releases require a fresh identity, provenance and repository settings check. |

The qualification found no outstanding critical or high-severity defect in the exercised controls. This was a local engineering review and regression test, without an external security certification. Review dependencies and licensing separately. Keep reporting private and use synthetic examples only.

[Dependency review](Dependency-audit.md) · [Distribution terms](License-review.md) · [Disclosure process](../SECURITY.md)

## rc.7 review

- High impact addressed for new writes. v2 encrypts documents, metadata and stored hashes. DPAPI binds the key ring to the account. Integrity checks cover tampering, swapped and duplicated frames and truncation. No SQLite engine or application network client was found in this source tree.
- Medium residual risk. A compromised user account can decrypt local data or roll back a complete directory. ACL and path checks cannot eliminate all filesystem races. Use dedicated private NTFS directories. Keep v1, the index and restored copies on protected storage. Restrict permissions on older installations.
- Medium operational risk. Loss of DPAPI material can prevent recovery. Verify full backups separately. Pinned imports need additional space. File associations may execute active content when explicitly opened from a live search. Do not open untrusted documents. Recovery never launches a copy.
- Low residual exposure. Aggregate status files, entry sizes and modification times are visible. A crash can leave encrypted stages or a readable restore draft in a destination. Diagnostic output may include local paths.
- Reviewed the local access boundary, registry startup setting, temporary writes, passive Office and archive parsing, cancellation, transfer verification and public export guard. No independent penetration test, isolated offline machine run, cryptographic certification or attack-resistance guarantee is implied.

## rc.8 review

[Vault assessment and reproduction](Vault-review.md). Keep the local update directory private. SHA-256 checks integrity against a trusted build, without publisher authentication. Treat exported reports, indexed paths and logs as sensitive. Passive parsers do not establish document safety. Use synthetic inputs in a disposable profile.

## rc.9 review

A valid manifest could previously allow rotation despite a damaged payload. Full verification now precedes rotation. XML part reads enforce length and CRC. Duplicate names and unsafe local-header paths are rejected in fragment inspection. Residual limits include shared-process parsing, multi-process directory races, visible file metadata and same-account compromise. [Review kit](Vault-review.md)
