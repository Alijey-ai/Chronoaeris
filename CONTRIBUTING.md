# Development

The repository is in private review. External contributions can begin when the source repository opens. Original contributions use the project’s MIT license. Keep changes scoped and document user-visible behavior in both READMEs and the changelog. Use SemVer and read [AGENTS.md](AGENTS.md).

Use a healthy Windows x64 machine, a patched .NET 10 SDK and PowerShell 7. Follow [build instructions](docs/Compilation.md) and [reproduce the tests](docs/Validation.md). Do not run the installer on CI. Use generated test files only. Keep test and validation corpora separate. Never tune on a holdout set. Report skipped checks and failures.

Review changes for source writes, privacy, unbounded parsing, cancellation, accessibility, bilingual layouts and backward compatibility. Use the verified GitHub noreply address. Never commit personal data, fixtures, logs or credentials. See [security reporting](SECURITY.md).

## Contribuer

Les contributions externes pourront débuter à l’ouverture du dépôt source. Les contributions originales relèvent de la licence MIT du projet. Utilisez un poste sain, des fichiers synthétiques, PowerShell 7 et un SDK .NET 10 corrigé. Consultez les [instructions de compilation](docs/Compilation.md), exécutez les deux lots de contrôle File DNA et les régressions, et documentez tout contrôle ignoré. Ne réglez jamais les seuils à partir d’un lot réservé.

Mettez à jour les deux README et le journal des changements. Vérifiez les droits d’accès, l’annulation, les limites des lecteurs et la compatibilité des données. N’ajoutez aucune donnée personnelle, pièce récupérée ou clé. Utilisez une adresse GitHub noreply vérifiée et suivez la [procédure de signalement privé](SECURITY.md).
