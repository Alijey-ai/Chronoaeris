# CHRONOAERIS · local data and privacy

The desktop client works locally. It requires no account with the publisher, telemetry service, document upload or cloud index. Windows, a file association you choose to launch, a synced folder and build tools have independent network behavior. Choose local, unsynced storage and restrict the Windows account.

| Data | Location and controls |
|---|---|
| Search | The historical user profile under %LOCALAPPDATA%\RecoverDesk contains SaveTraceIndex\metadata.sti. The custom index is readable binary metadata, including names, paths and timestamps. There is no SQLite store in this version. Content analysis is bounded and optional. |
| Settings and integration | preferences.json may contain paths. layout-v2.json contains display preferences. Newly saved preferences and index files use private ACLs. Existing files keep their permissions until rewritten. Windows startup is opt-in. |
| Smart Shield | [Vault v2](docs/Encryption.md) protects new payloads and manifests. The DPAPI key ring belongs to the Windows user. Legacy versions, aggregate integrity and migration counts, sizes and timestamps remain sensitive. Versions are subject to retention and quota except pinned imports. |
| Restore and diagnostics | Restored files, temporary restore drafts in the chosen destination and user exports are readable. A crash can leave a partial draft. Diagnostic paths, screenshots and test evidence can identify documents and people. Never submit them unsanitized. |

Stop monitoring before retiring a folder. Keep verified backups and their keys before changing accounts or removing a profile. Rebuilding the index replaces its current metadata. Uninstalling the executable leaves user data in place. Do not rely on secure erasure on SSDs. See [security reporting](SECURITY.md).

## Confidentialité

Les recherches et sauvegardes restent locales. L’index, les chemins de configuration, les versions v1, les sorties restaurées et les rapports de contrôle restent lisibles. Le chiffrement concerne les nouvelles copies v2 et leurs manifestes. Évitez les dossiers synchronisés et protégez le profil Windows. La suppression du programme conserve les données. Ne joignez jamais de documents ni de clés à un signalement.

Legacy import creates an additional encrypted sibling, `RecoverDesk-Vault.pre-migration`, with a separate DPAPI ring. Preserve it and restrict access. Migration never removes plaintext originals. Project reports may identify files, dates and decisions. Keep them private.

The rc.9 fragment reader holds XML in memory and never writes a reconstructed archive. CRC detects accidental damage only. Rotation streams verified plaintext to a discard sink. Indexes, v1 data and selected metadata remain readable. Protect memory dumps and backups.
