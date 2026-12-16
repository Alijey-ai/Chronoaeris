# Build, upgrade and rollback · rc.9

## Windows x64

This pre-release ships source only. Use Windows 11 x64, PowerShell 7 and a serviced .NET 10 SDK with the Windows Desktop targeting pack. Build on a healthy computer, ideally in a disposable account. Verify the named archive against its SHA-256 sidecar before extracting. PowerShell commands from the project root follow.

```powershell
dotnet build RecoverDesk.slnx -c Release -p:PublicRelease=true
dotnet run --project tests/RecoverDesk.Tests -c Release --no-build
dotnet run --project tests/RecoverDesk.UiChecks -c Release --no-build -- artifacts/ui
dotnet run --project src/RecoverDesk.App -c Release --no-build
```

Stop at any failure. Restore and build may need network access. Runtime search uses selected local folders. Try the instructions with disposable documents. A local build can use an existing historical profile. Keep the app closed while backing it up. See [vault migration](Encryption.md) before enabling protection or trying an upgrade.

The maintainer's local workflow prepares a self-contained x64 binary with an internal inventory and matching digest. Validation precedes replacement of the user-local executable. The updater retains a previous version and defers a busy installation. No public installer or signed Windows download is provided. A fresh Windows 11 system without a runtime, SmartScreen, installation, full rollback and removal remain unqualified.

For a source trial, close the client, disable managed startup if selected, and remove only the dedicated build directory you created. Leave the profile, recovery destination and both vaults untouched. To roll back, use a validated earlier build with monitoring disabled. Never let a pre-v2 writer resume plaintext captures. Restore v2 access with the full corresponding directory and Windows profile.

## Windows en français

Utilisez les commandes ci-dessus sur un poste sain. Vérifiez le SHA-256 avant extraction. Arrêtez-vous dès qu’une commande échoue. L’interface propose le français dans le volet. Sélectionnez un dossier de test puis contrôlez les résultats. La configuration publique désactive l’export des plages d’images expérimentales.

Fermez normalement le programme et sauvegardez le profil historique ainsi que les deux coffres avant mise à jour. Pour revenir à rc.6, désactivez sa protection et gardez v2 intact. Pour retirer une compilation d’essai, désactivez d’abord le démarrage automatique puis retirez uniquement son dossier de compilation. Conservez les données. L’essai sur Windows vierge reste à réaliser.
