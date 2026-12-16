# Architecture · CHRONOAERIS 3

The Windows UI orchestrates local operations through RecoverDesk.Core. The assembly and state directory names preserve compatibility with earlier releases. The application runs as the current user. There is no privileged indexer, upload service or remote model.

```mermaid
flowchart LR
  F[Selected folders] --> I[SearchIndex and IndexWatch]
  I --> Q[SearchQuery and NaturalSearch]
  Q --> UI[WPF Explorer]
  B[Accessible backups] --> S[Discovery and Scanner]
  S --> E[Evidence]
  P[Partition copy or exported records] --> V[VolumeImage and OfflineMft]
  V --> E
  W[ProtectionMonitor] --> A[Verified vault]
  A --> E
  UI --> D[FileDna and FormatReaders]
  E --> D
  D --> T[Chronology and project graph]
  T --> C[SmartCompare]
  T --> R[ProjectRecovery]
```

The persistent metadata index is separate from content fingerprints. Scoped enumeration skips unsafe paths. Query-time checks revalidate access. Small notifications are merged in memory. Directory changes, overflow or invalid state require rebuilding the affected view. Watchers cannot guarantee continuity across disconnects. Imported USN v2 records describe history. They do not form a persistent live journal cursor.

Evidence carries source, timestamps and optional byte ranges. A structural check can recognize a format without establishing completeness. Ranking considers readable bytes, fragment status, integrity, relationships, vault and timestamp evidence. The related-content count excludes repeated hashes and rejected suggestions. Neither indicates statistical recovery odds.

```mermaid
flowchart TD
  M[Metadata only] --> H[Historical view]
  A[Available bytes] --> B{Image ranges?}
  B -->|Yes| C{Distinct known physical disks?}
  C -->|No| X[Refuse]
  C -->|Yes| D[New output path]
  B -->|No| D
  D --> E[Copy and verify SHA-256]
  E --> F[Record result or failure]
```

Keep local state, keys and retention data in the historical profile. UI preferences have a separate layout file. No destructive migration is needed. Ordinary copies never replace existing user files. Protect reports, index metadata, vault contents and screen captures with restrictive Windows ACLs. See [support limits](Support.md).

### Startup and search

The packaged application shows the supplied artwork until WPF first renders. Tray and forensic launches skip this window. The Recovery view is a deferred template. The local search service verifies the existing metadata snapshot on a worker and attaches watchers to previously selected roots. Incremental changes remain in memory. A deferred reconciliation handles offline changes. The user can request a rebuild with F5.

A completed selective scan can remember up to 64 page offsets for each of 12 byte strings, associated with the immutable snapshot digest. Refining the literal may reuse those offsets. Updates, filters, permission checks and content checks are always evaluated. The cache contains no document bytes. An optional first page of 40 accessible results can be presented while slower queries finish. Search and Smart Shield have independent lifecycles.

The scanner groups up to 32 paths per batch and merges candidates in enumeration order. It hashes with a bounded buffer and checks cancellation between reads. The default on a fixed drive with sufficient CPU and memory is two workers. No parallel raw-device access is introduced.

## Vault boundary

Smart Shield passes stable local candidates to Vault. VaultKeys selects a DPAPI-protected generation. VaultCipher authenticates a bounded encrypted manifest and ordered frames with AES-GCM. A fresh salt and prefix are generated per write. File DNA reads a verified frame stream. Recovery writes only to an explicit destination and verifies the final hash. Legacy reads keep the v1 layout intact. A restartable import reuses only verified entries. The local search index is separate and readable. See [the format and rollback guide](Encryption.md).

## rc.8

The secondary Office signal is bounded and independent of full-hash identity. Tied or unknown dates cannot establish replacement order. Project exports retain the evidence class and user decisions. The workspace rejects stale comparison results. The index can choose the smallest compatible set of candidate pages. [Vault boundaries](Vault-review.md)

## rc.9 bounded ZIP evidence

File DNA can read [local ZIP32 records](../src/RecoverDesk.Core/OfficeFragments.cs) in memory when the directory ends early. The parser walks forward from offset zero, limits names and entries and requires a central header prefix. Only stored or deflated parts with explicit sizes qualify. Selected XML shares a 4 MiB budget and the normal depth and node limits. CRC errors discard evidence. There is no extraction to disk. The original file hash and partial classification are retained. The name index skips a second decoding pass for a single matched literal. Dynamic filter resources are rebound only when the state changes.
