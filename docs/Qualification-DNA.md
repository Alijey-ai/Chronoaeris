# File DNA qualification · 3.0.0-rc.5

The rc.4 batch became a regression set when its failures were investigated. All 216 previous misses and three false links changed to the intended classification. No other decision changed on those 2,400 pairs.

| rc.4 failure | Families | Count | Change |
|---|---|---:|---|
| Three-byte insertion | BIN, BMP, DWG | 24 each | Unaligned content sampling |
| Every third 32-byte block replaced | BIN, BMP, DWG | 24 each | Distributed short windows |
| Alternating rows rewritten | C#, CSV, ASCII DXF | 24 each | Whole rows and layer names |
| Common opening only | TXT, DOCX | 2 and 1 | Downweight localized overlap |

Exact identity requires a full SHA-256 match and equal length. A probable relationship can use the existing phrase, identifier, numbered series or aligned block evidence. Additional signals use case-sensitive line, paragraph, PDF string, spreadsheet value and DXF layer/name hashes, or content-selected eight-byte windows for binary inputs from 4 KiB to 1 MiB. This new route requires at least 10 common record markers or 80 binary markers, half of the larger set and evidence across both outer quarters on both sides. Limits on readers, sampling, copied templates and incomplete input can still cause errors. Neither similarities nor hash equality prove authorship.

## New synthetic holdout

The [generator](../tests/RecoverDesk.Tests/AuditBatch.cs) was fixed and its bytes fingerprinted before matcher changes. Each of ten families (TXT, C#, CSV, DOCX, XLSX, PDF, ASCII DXF, BMP, DWG signature, binary) has 126 references, 126 derivatives and 126 controls. Three local runs gave 126 TP, 0 FP, 126 TN and 0 FN per family. Overall 1,260 TP, 0 FP, 1,260 TN, 0 FN. Precision, recall and F1 were 100% on this finite set. The thresholds are 99% precision and 95% recall.

The seven positive categories have 180 examples each. They cover rename, move, restructuring, content changes, removed metadata, limited payload damage and insertion. Controls include unrelated data (260) and four groups of 250 with a common beginning, ending, scattered rows or layout. Both candidates use the same path in turn. Metadata tests include timestamp replacement, removal of comments, properties or synthetic header bytes. Damage is local to generated payloads. These cases do not establish native format repair or geometry support. The samples are synthetic and the same engineering team designed the protocol. External blind review and real-world qualification are still pending.

Run on a healthy Windows host after a Release build.

```powershell
./scripts/Measure-IndependentDna.ps1 -Output artifacts/replay -Enforce
./scripts/Measure-IndependentDna.ps1 -Output artifacts/holdout -Audit -Enforce
```

New corpus SHA-256 over ordered input digests

`2086F9DC5358FED5288FDCAC1F2AD0B715645813124C60B385F311D68F2FFF87`

Reserve another unseen set for any future tuning. The following historical results describe the previous candidate only.

## Historical results · 3.0.0-rc.4

The release gate requires precision of at least 99% and recall of at least 95%. The second gate failed. The relationship rules were frozen before this evaluation. The historical validation split remains separate from this corpus.

| Family | TP | FP | TN | FN | Precision | Recall | F1 |
|---|---:|---:|---:|---:|---:|---:|---:|
| Text |120|2|118|0|98.36%|100%|99.17%|
| C# |96|0|120|24|100%|80%|88.89%|
| CSV |96|0|120|24|100%|80%|88.89%|
| DOCX parts |120|1|119|0|99.17%|100%|99.59%|
| XLSX parts |120|0|120|0|100%|100%|100%|
| PDF streams |120|0|120|0|100%|100%|100%|
| ASCII DXF |96|0|120|24|100%|80%|88.89%|
| BMP |72|0|120|48|100%|60%|75%|
| DWG signature |72|0|120|48|100%|60%|75%|
| Generic binary |72|0|120|48|100%|60%|75%|
| **Total** |984|3|1197|216|99.70%|82.00%|89.99%|

## Protocol

The separate generator in [IndependentDna.cs](../tests/RecoverDesk.Tests/IndependentDna.cs) creates 120 distinct references per format. Each has one derivative and one independently labelled control. The label follows lineage before scoring. Both candidates use the same filename and location in succession. The generator uses SHA-256-derived data, new layouts and new transforms. The decision rule counts only Identical and Possible as positive. No thresholds changed during this evaluation.

The three false positives involved shared source paragraphs. The two text pairs and one Word pair were independently labelled documents that reused 14 of 32 lines. The 216 misses include 72 binary shifts and 144 extensive revisions. Shifts interrupt aligned block matching. Rewriting half of the lines disrupts shared phrases and layer names. Exact renames were included in the positives. A corpus that removes identical copies would be more demanding.

These are synthetic relationships with known provenance, not a blind external evaluation. Office and PDF reader inputs are deliberately minimal. The DWG sample tests signature and byte comparison only. Results cannot be transferred to production CAD drawings, macros, legacy Word or Excel containers, PNG, JPEG, GIF or archives. Independent labels for these families remain open. Keep this split frozen. Future tuning requires another unseen holdout.

## Reproduce on a healthy Windows machine

```powershell
dotnet build RecoverDesk.slnx -c Release
./scripts/Measure-IndependentDna.ps1 -Output artifacts/independent -Enforce
```

The script emits a pair-level CSV, aggregate CSV and corpus fingerprint before checking the gate. Omit `-Enforce` to collect measurements in a diagnostic run. The corpus hash covers the concatenated individual SHA-256 digests in iteration order. Repeated runs produced the same pair decisions and corpus digest.

`6F3A5CB8FE3617CEC39AFCF2C7AED6C4B21689BC07F458EAD53457605917E4AE`

## rc.8 Office challenge

File DNA is experimental. On a separate synthetic Office set, DOCX and XLSX each scored 450 TP, 500 TN, 0 FP and 50 FN (100% precision, 90% recall, 94.74% F1). All misses involved truncated ZIPs. Keep these results separate from the 6,968 reference pairs.

Run `dotnet run --project tests/RecoverDesk.Tests -c Release -- --office` on Windows. Standard output is a pair-level CSV with both input hashes. Metrics go to standard error. [Generator](../tests/RecoverDesk.Tests/OfficeHoldout.cs). Fifty new synthetic families per format each yield ten positives and ten controls. Pairs within families are correlated. These are generated OOXML parts, not an external field study. The large case includes XML padding. Labels reflect lineage even when the last 32 ZIP bytes are lost. Do not repair or lower a threshold to fit this set. Use fresh families for future tuning assessments.

The two rc.7 misses in the separate ten-pair schedule exercise changed 48 of 72 rows, removing whole-row evidence near the start. The new [secondary signal](../src/RecoverDesk.Core/OfficeRows.cs) needs ordered mixed-content prefixes across both ends plus corroborating intact rows. It can only suggest a relationship. Both revisions now qualify, with 8 TP and 2 TN including the original controls. This is regression evidence only.

## rc.9 independent survey challenge

Run `dotnet run --project tests/RecoverDesk.Tests -c Release -- --office-independent`. The [generator](../tests/RecoverDesk.Tests/OfficeIndependent.cs) creates 60 distinct synthetic survey families for each format. Each has ten related variants and ten controls. The earlier Office set has become a regression test. The new set was scored after implementing fragment inspection. Neither is a field estimate.

| Suite | Format | TP | FP | TN | FN | Precision | Recall | F1 |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| rc.8 replay | DOCX | 500 | 0 | 500 | 0 | 100% | 100% | 100% |
| rc.8 replay | XLSX | 500 | 0 | 500 | 0 | 100% | 100% | 100% |
| Survey | DOCX | 540 | 0 | 600 | 60 | 100% | 90% | 94.74% |
| Survey | XLSX | 540 | 0 | 600 | 60 | 100% | 90% | 94.74% |

The 240 positive survey directory truncations include unchanged and edited XML. All matched. All 120 positive payload corruptions failed CRC and were missed. These remain false negatives for lineage. The shared templates, similar text, overlapping rows, same formulas, relocation, renames, changed cells and paragraph edits are synthetic. The 2,400-row decision CSV reproduced SHA-256 CEDC3203A9C6DD35E31CF8BBA96838699ED17B11A772DDBEA18575C5F2954F35 on the tested Windows SDK and runtime. Keep these families out of subsequent tuning.
