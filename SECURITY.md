# Security

Security reports are accepted for the latest public source candidate. Windows binaries remain internal. Use [private vulnerability reporting](https://github.com/Alijey-ai/Chronoaeris/security/advisories/new) or contact Ali Jamil through a verified private channel. When GitHub private vulnerability reporting is enabled, use the Security tab. Never open a public issue with a vulnerability, secret, real file, path, crash dump or recovery log.

Supply the candidate version, Windows build, expected result and minimal synthetic reproduction. Use a healthy isolated lab. Never run the application from an investigated disk. Prefer working images. Investigation mode cannot prevent Windows, drivers or the runtime writing. Never launch recovered code or active content. Protect the readable index, legacy vault, v2 key ring and reports with user-only permissions.

Before publication verify identity, all Git refs, package signatures, runtime advisories, SHA-256, notices, signing status and distribution rights. Enable and verify private reporting, dependency graph, Dependabot alerts, secret scanning and push protection in repository settings. A configuration file alone does not enable those controls.

## Vault threat model

Read the [format and recovery procedure](docs/Encryption.md) and [data inventory](PRIVACY.md). Report key handling, restore, import or parsing failures privately with a synthetic case. Never attach a DPAPI ring or vault. Treat the endpoint as trusted only if you control the account and storage. The checks cannot detect a rollback of a whole directory. Retain independent backups. An independent cryptographic review is pending.

## Signalement confidentiel

La préversion rc.9 est diffusée en code source uniquement. Signalez un problème à Ali Jamil par un canal privé vérifié. Une fois le signalement privé GitHub activé, utilisez l’onglet Security. N’ouvrez jamais un ticket public contenant des détails sensibles, des chemins locaux, un document, un journal ou un secret. Joignez la version, l’environnement, l’effet observé et une reproduction synthétique minimale.

Exécutez les essais sur un poste sain et isolé. Un réglage de l’application ne bloque pas les écritures du système. L’index, les originaux v1 et les exports restent en clair. Le coffre v2 utilise AES-256-GCM et DPAPI. Restreignez leur accès au compte utilisateur. N’ouvrez pas un fichier restauré non fiable. Les protections GitHub hébergées doivent être vérifiées avant diffusion.

The rc.9 Office reader treats incomplete ZIPs as evidence only. CRC is not authentication. Rotation verifies payloads as well as headers. For disclosure, send a minimal synthetic reproducer and version through the private channel. Never attach keys, raw documents or an actual vault.
