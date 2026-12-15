# Local release review · 3.0.0-rc.5

## Scope

Review covered the application, engine, Windows manifest, local deployment scripts, test harness, workflow configuration and dependency inventory. Entry points reviewed include selected files and folders, imports, recovered content, preferences, clipboard and shell actions, vault management, indexing, package installation and recovery outputs. The packager and app operate as the logged-in user. The manifest specifies asInvoker. No driver, system-wide service, remote inference or upload endpoint is required.

## Controls and evidence

| Area | Controls and evidence | Residual limits |
|---|---|---|
| Recovery and destinations | Local paths and ancestor attributes checked. New drafts, verification against SHA-256, collision-safe final moves. Internal profile excluded. Same-disk and ambiguous forensic exports refused. PublicRelease disables range exports in Destinations and excludes these results from project recovery. | Standard user ACLs matter. Concurrent path changes and other storage configurations require further review. |
| Parsing | Passive parsers, bounded text and binary reads, archive limits, prohibited DTDs and disabled XML resolution. Generated tests cover truncation, oversized ZIPs, malformed XML and encrypted inputs. | Readers share the application process. Partial formats can be misclassified. |
| Vault and index | HMAC-authenticated vault metadata, SHA-256 verification and bounded retention. Temporary index commit preserves the previous snapshot on interruption. Query candidates are rechecked for current permissions. | Vault contents and metadata are local plaintext. Integrity checks provide no privacy from other programs with the same user rights. |
| File opening | Explicit user action, readable-file checks, confirmation for opening a file and investigation restrictions. | Windows file associations launch external software. Only open trusted material. |
| Deployment | Versioned source, checked icon resources, verified hash, atomic replacement, previous binary retained and pending update replay tested. | The executable is unsigned. Local checksums do not authenticate a distributor. |
| Git and privacy | New allowlisted staging area, local Gitleaks scans, prohibited-data exclusions, generated demos. The historical checkout is excluded, including its author metadata. | Original artwork retains provenance metadata. The public account, image rights and repository settings still require confirmation. |

The qualification found no outstanding critical or high-severity defect in the exercised controls. This was a local engineering review and regression test, without an external security certification. Review dependencies and licensing separately. Keep reporting private and use synthetic examples only.

[Dependency review](Dependency-audit.md) · [Distribution terms](License-review.md) · [Disclosure process](../SECURITY.md)
