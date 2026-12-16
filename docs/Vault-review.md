# Smart Shield review kit · rc.8

Project assessment only. Independent review is pending. Start with the [wire format and operating procedure](Encryption.md).

| Review surface | Expected invariant |
|---|---|
| [Frame codec](../src/RecoverDesk.Core/VaultCipher.cs) | New random HKDF salt and nonce prefix per write. A checked frame counter under the derived key separates the manifest and every block. Cross-write collision risk is probabilistic. Header, position and length are authenticated. Reject bad tags, incorrect total length and reordered frames. |
| [Key ring](../src/RecoverDesk.Core/VaultKeys.cs) | DPAPI CurrentUser protects generations. Rotation retains old keys, so it does not revoke an exposed key. Never substitute a fresh ring for a lost one. Back up after every rotation. |
| [Storage](../src/RecoverDesk.Core/Vault.cs) | Private new files, encrypted staging, flush, authenticated reread and same-directory commit. Ignore orphan stages. Check manifests on refresh or ring change. A manifest check cannot replace full verification of every payload. |
| [Failure tests](../tests/RecoverDesk.Tests/VaultTests.cs) | Test ciphertext, tag, header, truncation, order, wrong or missing keys, rotation, backup recovery and interrupted migration. |

## Reproduce in an isolated Windows account

Run `dotnet run --project tests/RecoverDesk.Tests -c Release -- --vault` and the full suite without arguments. Use synthetic data only. Observe the 16 MiB plus 327 byte case across frame boundaries. For migration, compare v1 hashes before and after cancellation. All three originals must have independently authenticated encrypted copies before the first import. Damage to one backup must block retry. Once repaired, resume the remaining two imports and repeat with zero new copies. Review migration.txt, then verify all payloads.

With monitoring stopped and clients closed, copy the entire pre-migration folder including hidden files into a fresh private NTFS parent as `RecoverDesk-Vault.v2`. Never merge it into an existing vault. Use the original Windows profile. Verify the copy and export to a new safe destination to compare SHA-256. This backup covers legacy entries only. Keep separate offline copies of the current v2 directory and protected Windows profile.

**Essai de secours.** Arrêtez la surveillance et fermez les clients. Dans un autre parent NTFS privé et vide, copiez tout le dossier de sauvegarde préalable, fichiers cachés compris, sous le nom `RecoverDesk-Vault.v2`. Vérifiez sur le profil d’origine puis comparez les SHA-256 après restauration vers un emplacement sûr. Conservez aussi le coffre v2 courant et le profil hors ligne.

## Residual risks

- The sibling backup has its own keys but shares the disk and DPAPI account. It does not protect against device loss, account loss or a compromised session. No successful test on a rebuilt profile or different account. Losing every usable key makes decryption impossible.
- Directory replay, deletion of complete entries and changes to advisory reports need an external inventory to detect. File sizes and access patterns remain observable. Storage exhaustion may stop a migration. Never delete plaintext automatically.
- A separate portable key envelope could use a maintained Argon2id implementation with random salts, bounded versioned costs and authenticated wrapping. Password guessing, recovery tests, dependency licensing and independent review must be addressed first. No passphrase mechanism ships here.

### rc.9 rotation regression

The alteration loop snapshots the envelope digest, requests rotation after each corruption and requires both rejection and an unchanged envelope digest. This covers damage beyond the manifest, including a swapped block and a changed last tag. A same-profile restore does not establish portability. Consult [offsets and framing](Encryption.md).
