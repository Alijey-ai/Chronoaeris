<p align="center"><img src="docs/brand/banner.svg" width="620" alt="CHRONOAERIS — The File Time Machine"></p>

# CHRONOAERIS
## The File Time Machine

**Find. Trace. Recover. Preserve.**

[![Windows x64](https://github.com/Alijey-ai/Chronoaeris/actions/workflows/windows.yml/badge.svg?branch=main)](https://github.com/Alijey-ai/Chronoaeris/actions/workflows/windows.yml) · [v3.0.0-rc.9](https://github.com/Alijey-ai/Chronoaeris/releases/tag/v3.0.0-rc.9) · [English](README.md) · [Français](README.fr.md)

Quel plan avez-vous envoyé vendredi dernier ? Le fichier a changé de nom et trois dossiers contiennent des révisions différentes. CHRONOAERIS recherche les fichiers locaux, rapproche les versions probables et montre les différences avant la copie.

> **Préversion pour Windows x64 publiée en code source uniquement.** La compilation nécessite le SDK .NET 10. Aucun installateur, exécutable ou moteur .NET n’est fourni. Commencez avec des fichiers fictifs sur un poste sain.

![Application installée, espace de recherche vide](docs/screenshots/installed.png)

## Retrouver une version et la vérifier

| Espace | Utilisation |
|---|---|
| Recherche universelle | Indexez les dossiers choisis. Filtrez par nom, extension, taille ou date. La recherche naturelle interprète localement un ensemble limité de formulations en français et en anglais. |
| File DNA | Examinez les liens proposés malgré les renommages ou les modifications. Les doublons exacts exigent une taille identique et la même empreinte SHA-256 complète. Confirmez les autres liens vous-même. |
| Time Machine | Parcourez les observations datées, les versions conservées et les récupérations. Une trace peut subsister après la disparition du fichier. |
| Récupération de projet | Suivez le graphe des relations. Vérifiez les éléments manquants et copiez une sélection ou le projet vers une destination distincte. |
| Smart Compare | Comparez côte à côte du texte, certaines structures documentaires, les métadonnées ou les octets. Contrôlez la copie dans un logiciel de confiance. |
| Smart Shield | Choisissez les fichiers ou dossiers surveillés, réglez la durée de rétention et le quota, puis vérifiez le coffre local. La surveillance nécessite que l’application reste ouverte. |

| Historique des versions | Relations du projet |
|---|---|
| ![Chronologie sombre](docs/screenshots/dark-timeline.png) | ![Graphe du projet](docs/screenshots/projects.png) |
| **Comparer les révisions** | **Prévisualiser un résultat** |
| ![Comparaison](docs/screenshots/compare.png) | ![Aperçu](docs/screenshots/preview.png) |

La première capture montre l’application installée sans dossier indexé. Les exemples utilisent des fichiers synthétiques. [Mode sombre](docs/screenshots/english-dark.png) · [Recherche naturelle](docs/screenshots/natural-search.png) · [Smart Shield](docs/screenshots/shield.png)

## Compiler et lancer

Utilisez un poste Windows x64 sain, PowerShell 7 et un SDK .NET 10 à jour. Décompressez le ZIP source et ouvrez PowerShell dans le dossier contenant `RecoverDesk.slnx`. Le SDK peut accéder au réseau pour restaurer ses composants. L’application fonctionne hors ligne.

```powershell
dotnet build RecoverDesk.slnx -c Release -p:PublicRelease=true
dotnet run --project tests/RecoverDesk.Tests -c Release --no-build
dotnet run --project src/RecoverDesk.App -c Release --no-build
```

Arrêtez-vous si une commande échoue. Conservez `PublicRelease=true` pour désactiver l’export expérimental de plages d’octets. Les scripts de déploiement du mainteneur ne sont pas nécessaires. Le logiciel retrouve le profil historique. Pour un essai indépendant, utilisez un compte Windows temporaire.

1. Choisissez **Français** dans le volet, puis **Choisir des dossiers**. Ajoutez quelques versions fictives.
2. Recherchez `*.dwg`, examinez l’aperçu et ouvrez **Time Machine**. Comparez deux versions disponibles.
3. Copiez vers une nouvelle destination et vérifiez les octets avec `Get-FileHash`. Activez **Smart Shield** pour préserver les versions futures.

## Préserver les versions

Dans **Paramètres**, contrôlez la clé DPAPI et la dernière vérification. Choisissez **Chiffrer les anciennes copies** pour copier v1 sans le modifier. Sauvegardez le dossier v2 complet et le profil Windows d’origine. Testez ensuite la restauration. [Capture](docs/screenshots/vault.png) · [Installation et retour arrière](docs/Installation.md)

## Architecture

```mermaid
flowchart LR
  F[Dossiers choisis] --> I[Index local]
  I --> S[Recherche et aperçu]
  S --> D[File DNA]
  D --> T[Time Machine et projets]
  V[Coffre Smart Shield] --> T
  T --> C[Smart Compare]
  C --> R[Copies vérifiées]
  E[Fichiers subsistants] --> R
```

Le client WPF appelle le moteur C# dans la session de l’utilisateur. Les identifiants internes RecoverDesk préservent les paramètres et les emplacements historiques. [Architecture](docs/Architecture.md) · [Guide utilisateur](docs/Guide-utilisateur.md)

## Formats et limites

- **Fichiers** — Signatures et comparaison binaire pour DWG, BAK et SV$, certaines structures DXF ASCII, contenus DOCX, XLSX et XLSM, inspection limitée des anciens fichiers Office, PDF, images et textes. Aucun recalcul, lancement de macro, OCR ou reconstruction géométrique.
- **Systèmes de fichiers** — Dossiers accessibles sous Windows et inspection expérimentale de certaines images NTFS, FAT32 et exFAT. Les essais sur supports physiques dédiés et sur Windows 11 vierge restent à faire. [Matrice de prise en charge](SUPPORT.fr.md)
- **Préservation** — Ne lancez, n’installez et ne compilez rien sur un disque à examiner. Travaillez sur une image en lecture seule depuis un poste sain. Récupérez vers un autre disque physique. Les octets définitivement écrasés et les données éliminées par TRIM sont irrécupérables. Recherchez une copie encore présente.

## Mesures

Sur un poste Windows x64, les 40 tests du moteur ont réussi avec la configuration publique. Une analyse synthétique de 12 000 entrées a pris 1,58 s. La médiane atteignait 23,58 ms pour une chronologie de 5 000 éléments et 4,61 ms pour comparer 200 lignes. Les résultats varient selon le matériel, le cache et les documents.

File DNA a obtenu **100 % de précision, de rappel et de F1 sur 6 968 paires synthétiques étiquetées** réparties en trois lots de 2 048, 2 400 et 2 520 paires. Les 3 484 relations et 3 484 contrôles négatifs ont été correctement classés. Le rejeu inclut des cas connus. Ces scores ne garantissent aucune performance sur vos documents. [Méthode et limites](docs/Qualification-DNA.md)

## Confidentialité, contributions et droits

Aucun envoi de télémétrie ou d’index distant. Les métadonnées, copies et versions restent locales. Smart Shield chiffre les nouvelles versions et leurs manifestes avec AES-256-GCM. L’index, les originaux v1 et les restaurations restent lisibles. La perte des clés peut empêcher définitivement la récupération. [Migration, clés et sauvegarde](docs/Encryption.md) · [Confidentialité](PRIVACY.md). Limitez les accès et n’exécutez aucun fichier récupéré non fiable. [Signaler un problème de sécurité en privé](SECURITY.md)

La [feuille de route](docs/Roadmap.md) privilégie la validation indépendante, les formats et la préservation. [Contribuer avec des exemples fictifs](CONTRIBUTING.md) · [Historique](CHANGELOG.md) · [Notes de version](RELEASE-NOTES.fr.md)

Code et documentation d’origine © Ali Jamil sous [licence MIT](LICENSE). [Nom et visuels](BRAND.md) soumis à des conditions distinctes. La validation juridique du nom reste en attente. [Mentions de tiers](THIRD-PARTY-NOTICES.txt) · [Inventaire des licences](LICENSE-INVENTORY.md) · [SBOM source](https://github.com/Alijey-ai/Chronoaeris/releases/download/v3.0.0-rc.9/Chronoaeris-3.0.0-rc.9-source.cdx.json)

File DNA reste expérimental. Les 2 000 paires Office de la rc.8 sont désormais classées correctement, dont 100 archives tronquées. Sur 2 400 nouvelles paires synthétiques, DOCX et XLSX comptent chacun 540 vrais positifs, 600 vrais négatifs, aucun faux positif et 60 faux négatifs (précision 100 %, rappel 90 %, F1 94,74 %). Les 120 échecs concernent des contenus altérés. Les indices extraits ne garantissent pas que le document s’ouvre. [Protocole](docs/Qualification-DNA.md)
