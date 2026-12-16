# Smart Shield · vault v2

[English](#protect-and-restore) · [Français](#protéger-et-restaurer)

## Protect and restore

1. Choose a private local NTFS parent in Settings. Use an account you control. Smart Shield writes to `RecoverDesk-Vault.v2` after the first eligible capture. **Initialize** creates it earlier. Monitoring remains opt-in.
2. If Settings shows v1, keep an independent backup first. Choose **Encrypt legacy copies**. Allow space for two additional copies plus overhead. Before importing, rc.8 verifies a separate encrypted sibling named `RecoverDesk-Vault.pre-migration` with its own key ring. It shares the same device and Windows account. Keep an independent offline backup too. [Recovery drill](Vault-review.md) Stop writes from old clients. The reader leaves `RecoverDesk-Vault` unchanged. That folder and its authentication key still contain readable material. No secure SSD erasure is promised.
3. Check **Verify · SHA-256**. This scans both stores, so an original and its import count twice. Time Machine shows the encrypted copy preferentially. Migration checks every original hash, compares the decrypted manifest and sends every restored byte through the authenticated restore path to a hash sink. No plaintext migration draft is needed. Test a copy to a new safe folder and compare its SHA-256 independently. A failed item stops migration. Correct the source or restore a backup, then retry. Verified entries with matching IDs are rechecked and reused. Imports are pinned outside normal age and size pruning, even after v1 goes offline. The entry limit still applies.
4. With CHRONOAERIS closed, back up the entire v2 directory, including hidden files and `.chronoaeris-v2.dpapi`, using protected storage. Preserve the original Windows account, its DPAPI material and a tested system backup. **Rotate key** appends a generation for future entries. Earlier entries require earlier keys and remain readable. Refresh the backup after rotation. Rotation cannot revoke keys already copied.
5. To rehearse recovery, restore a complete matching backup into an empty, private parent on the original Windows profile. Keep the v2 folder name. Select its parent, verify it and export a copy with a fresh filename. Keep the previous directory untouched. If the DPAPI key is unavailable, stop writing. Do not replace or regenerate the ring. A new Windows account with the same name cannot be assumed to decrypt it. Loss of all usable keys prevents recovery. Portable passphrase escrow is deferred pending independent design review and recovery testing. There is no back door.
6. To roll back the application, stop monitoring and close it normally, retain both directories, then restore the previous validated executable through the local update procedure. rc.6 reads only v1 and writes plaintext. Leave its protection off. Return to rc.7 or later to read v2.

![Settings with one synthetic entry verified](screenshots/vault.png)

## Format and trust boundaries

| Field | Encoding |
|---|---|
| Header | 56 bytes. ASCII CHRVLT02, uint32 generation starting at one, 32 random salt bytes, 8 random nonce-prefix bytes, uint32 manifest length. Integers are big-endian. |
| Key | Windows DPAPI CurrentUser protects a concatenation of up to 1,024 independent 32-byte random master keys. Context is UTF-8 CHRONOAERIS/v2/keys. HKDF-SHA-256 derives 32 bytes per write with its fresh salt and info CHRONOAERIS/v2/entry. |
| Frame | AES-256-GCM ciphertext followed by a 16-byte tag. Nonce is the prefix and a checked uint32 index. Associated data binds the entire header, index and uint32 frame length. Frame zero is the encrypted JSON manifest, capped at 128 KiB. |
| Payload | Frames 1 onward hold 65,536 bytes except the last. Exact length, ID, original path, classification, dates, imported flag and SHA-256 are protected by the manifest. The reader checks the encoded file size and sequence, authenticates before returning each block and verifies restored bytes. No frame is resumed under an old key and nonce. |

Writes use exclusive new files, flush, authenticated reread and same-directory rename. A crash can leave encrypted .rdstage files. They are ignored and never promoted on trust. An old directory backup can be replayed and whole records can be removed. GCM cannot detect missing files without an independent inventory. File counts, sizes, timestamps, generation numbers and aggregate local reports remain visible. The last check is historical. The reports are advisory and are never trusted as input to authentication. Same-user malware, administrators, memory, paging and live endpoint compromise are outside this boundary.

See [GCM](https://csrc.nist.gov/pubs/sp/800/38/d/final), [AesGcm](https://learn.microsoft.com/dotnet/api/system.security.cryptography.aesgcm.encrypt) and [Windows data protection](https://learn.microsoft.com/dotnet/standard/security/how-to-use-data-protection). This format has project tests and still needs independent review.

## Protéger et restaurer

Dans **Paramètres**, choisissez un parent NTFS local privé. **Initialiser** crée le coffre immédiatement. La première sauvegarde le crée aussi. Le contrôle indique la génération de clé, la dernière vérification et la migration. Le dossier v1 reste lisible en clair et l’application le traite en lecture seule.

Sauvegardez d’abord les deux dossiers, fermez les anciennes versions et prévoyez deux copies supplémentaires. Avant tout import, rc.8 vérifie une copie chiffrée distincte dans `RecoverDesk-Vault.pre-migration`, avec son propre trousseau. Ce dossier partage le même disque et le même compte. Conservez aussi une sauvegarde hors ligne. [Essai de restauration](Vault-review.md) Choisissez **Chiffrer les anciennes copies**, puis **Vérifier · SHA-256**. Le contrôle compte séparément les originaux et les imports. Le rapport local `migration.txt` indique l’heure, les versions vérifiées et les échecs ou interruptions. Relancez après correction pour reprendre. Les imports restent hors rétention et hors quota. Testez une restauration vers un nouveau dossier sûr et comparez les empreintes. Le coffre v1 ne sera jamais effacé automatiquement.

Application fermée, conservez tout le dossier v2, y compris le trousseau caché, et une sauvegarde du profil Windows et de ses clés DPAPI. Actualisez la sauvegarde après chaque renouvellement de clé. Testez la restauration dans un autre parent vide avec le profil d’origine. En cas de perte de toutes les clés utilisables, le contenu chiffré est irrécupérable. Aucun mot de passe de secours ou transfert garanti vers une autre installation Windows. En cas de retour à rc.6, désactivez sa surveillance. Elle écrit en clair et ignore v2. L’index, les exports et les rapports agrégés restent lisibles.

## rc.9 review details

The format stays at v2. The header offsets are 0 (magic), 8 (generation), 12 (salt), 44 (nonce prefix) and 52 (manifest byte length). For sequence i the nonce is prefix || BE32(i) and associated data is header || BE32(i) || BE32(plaintext length). The encoded size is 56 + M + 16 + L + 16 × ceil(L / 65536) for manifest M and positive payload L. The implementation caps L at 65536 × (2³² − 2). No compression, padding or plaintext trailing bytes. JSON uses the application serializer for VaultRecord. Fields are Id, Origin, Length, ModifiedUtc, CreatedUtc, SavedUtc, Format, Hash and Imported. The file stem must match the authenticated ID. Consult [the record](../src/RecoverDesk.Core/Vault.cs), [codec](../src/RecoverDesk.Core/VaultCipher.cs) and [key envelope](../src/RecoverDesk.Core/VaultKeys.cs) together.

Before appending a key generation the client now decrypts every existing record to a discard sink, verifies all tags and compares SHA-256. A failure leaves the prior ring in place. Allow time proportional to vault size. A separately keyed sibling is still on the same disk. Keep an additional offline backup on another physical device.

**Français.** La rc.9 conserve le format v2. Toute rotation commence par une relecture authentifiée de toutes les entrées chiffrées, avec contrôle SHA-256 sans export. La durée dépend du volume total. En cas d’échec le trousseau existant reste en place. Conservez aussi une sauvegarde hors ligne sur un autre disque physique.
