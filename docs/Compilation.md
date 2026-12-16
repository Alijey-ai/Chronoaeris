# Compilation et publication

Sur une machine saine, utilisez Windows 11 x64, le SDK .NET 10 corrigé (10.0.405 pour cette revue) et PowerShell 7. La solution utilise les bibliothèques de la plateforme Windows et .NET. Au premier `publish`, le SDK peut télécharger les packs d’exécution x64 depuis la source NuGet configurée. L’exécutable publié fonctionne ensuite hors ligne.

## Déploiement sur ce poste

Après chaque modification logicielle, exécutez la commande suivante depuis la racine du projet dans PowerShell 7.

```powershell
./scripts/Deploy-Local.ps1
```

La commande compile la solution en Release, exécute les tests du moteur et de l’interface, publie dans un dossier temporaire et déploie le binaire vérifié dans `%LOCALAPPDATA%\Programs\Chronoaeris\Chronoaeris.exe`. Si elle indique que l’installation est en attente, CHRONOAERIS continue sa session. Le programme de reprise installe la mise à jour dès la fermeture de l’application et peut reprendre à la prochaine ouverture de session Windows si nécessaire. Si la protection est active, utilisez **Quitter** dans la zone de notification pour mettre fin à la session CHRONOAERIS au moment de votre choix.

Le même raccourci `Chronoaeris.lnk` sur le Bureau utilise toujours ce chemin et l’icône intégrée à l’exécutable. Le déploiement conserve les données de l’application et la version installée en cas d’échec. L’entrée de démarrage temporaire de mise à jour est indépendante de l’option de lancement de CHRONOAERIS et disparaît quand l’installation se termine. Aucun droit administrateur n’est nécessaire.

### Migration et retour à la version précédente

Après vérification de la sauvegarde, le déploiement teste Chronoaeris.lnk en session isolée avant de déplacer le lien de SaveTrace dans %LOCALAPPDATA%\Programs\Chronoaeris\Updates. Le fichier SaveTrace.exe reste dans son répertoire antérieur. Pour revenir à la version précédente, quittez les deux programmes, vérifiez l’empreinte de l’ancien exécutable et ouvrez le lien archivé. Pour un retour durable, remettez uniquement ce lien sur le Bureau après avoir archivé le nouveau, et rétablissez la cible de démarrage si elle était activée. Gardez le profil partagé en place.

## Production locale du fichier portable, diffusion suspendue

Les commandes suivantes produisent la copie de revue interne du dossier `release` et détaillent les étapes de validation. Le déploiement local utilise son propre dossier de publication temporaire.

```powershell
dotnet --info
dotnet build RecoverDesk.slnx -c Release
dotnet run --project tests/RecoverDesk.Tests -c Release
dotnet run --project tests/RecoverDesk.UiChecks -c Release -- artifacts/visuels
./scripts/Publish.ps1
./scripts/Test-PortableTray.ps1
Get-FileHash -LiteralPath ./release/Chronoaeris.exe -Algorithm SHA256
```

Le script publie `release/Chronoaeris.exe`, `release/SHA256.txt`, `release/sbom.cdx.json` et les notices. Il utilise le RID `win-x64`, la publication autonome en fichier unique et l’intégration des bibliothèques natives. Le chargeur .NET extrait ses bibliothèques natives dans son cache sous `%TEMP%\.net` au premier lancement. WPF requiert la publication sans suppression statique des bibliothèques. [Documentation .NET sur les exécutables en fichier unique](https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file)

Le test de démarrage masqué utilise un profil Windows sans préférences RecoverDesk pour éviter d’activer une surveillance configurée sur le poste d’essai.

L’icône de l’exécutable est dans `src/RecoverDesk.App/Assets/Chronoaeris.ico`. Pour reproduire l’icône, lancez `./scripts/New-Icon.ps1`.

## Essais avec les applications installées

Utilisez un nouveau dossier de travail. Fermez vos instances de Word et Excel avant de générer les documents. Le script crée des documents dédiés à l’essai. AutoCAD Core Console utilise un profil d’essai isolé. Les copies Word et Excel s’ouvrent en lecture seule dans le script de vérification, avec les macros désactivées.

```powershell
$fixturePath = Join-Path (Get-Location) ("artifacts/integration-" + [guid]::NewGuid().ToString("N"))
./scripts/New-IntegrationFixtures.ps1 -Directory $fixturePath
dotnet run --project tests/RecoverDesk.Tests -c Release -- --integration $fixturePath
```

Le test affiche le dossier temporaire des copies sur la ligne `COPIES …`. Passez ce dossier au script `./scripts/Confirm-IntegrationCopies.ps1 -Directory <dossier>` pour rouvrir les fichiers Word, Excel et AutoCAD. Le test PDF peut être complété en ouvrant manuellement la copie dans Acrobat Reader. La création d’un PDF via COM reste facultative et nécessite une édition Acrobat compatible.

## Mesures

```powershell
dotnet run --project tests/RecoverDesk.Tests -c Release -- --million
./scripts/Measure-Portable.ps1 -Isolated -Executable release/Chronoaeris.exe -Output artifacts/mesure-portable.json
dotnet run --project tests/RecoverDesk.UiChecks -c Release -- artifacts/visuels --idle-monitor
```

Le premier script mesure l’apparition de la fenêtre avec un cache d’extraction neuf, puis trois démarrages avec ce cache. Il relève aussi la mémoire et le temps CPU au repos. Le second mesure le temps CPU pendant 125 secondes avec le service de surveillance et un dossier d’essai local. Les mesures varient avec la configuration d’affichage, la charge système et le support de stockage.

## Mesure interactive

```powershell
./scripts/Compare-Packages.ps1
dotnet run --project tests/RecoverDesk.Tests -c Release -- --filesystem
dotnet run --project tests/RecoverDesk.UiChecks -c Release -- artifacts/stress --stress
```

Chaque variante utilise trois caches d’extraction distincts. Chaque série comporte une première ouverture, une relance avec cache et trois ouvertures à chaud. La sonde attend le premier rendu, écrit dans la barre de recherche d’un profil isolé sans index et attend la réponse WPF après temporisation. Les horodatages utilisent le même compteur de performance entre processus. Les caches Windows restent intacts. Les essais mesurent le temps de réponse de la vue, sans simuler un redémarrage du PC.

Le réglage facultatif `SAVETRACE_SCAN_WORKERS` accepte de 1 à 4 lecteurs sur disque fixe, selon les ressources disponibles. La valeur par défaut est 2 sur une machine disposant de ressources suffisantes. Le rendu logiciel limite la consommation graphique en haute résolution. `SAVETRACE_RENDER=hardware` laisse WPF choisir le rendu.
