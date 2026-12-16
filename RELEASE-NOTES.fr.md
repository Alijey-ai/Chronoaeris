<p align="center"><img src="docs/brand/Chronoaeris.png" width="350" alt="CHRONOAERIS — The File Time Machine"></p>

# CHRONOAERIS 3.0.0-rc.6 · Notes de version

**Find. Trace. Recover. Preserve.**

Cette préversion autonome pour Windows x64 est réservée à l’évaluation interne. Le moteur .NET 10 et WPF sont intégrés. L’exécutable est non signé. Windows peut afficher un avertissement de réputation ou d’éditeur inconnu. Les essais sur un Windows 11 sans runtime préinstallé et la réputation SmartScreen restent à vérifier.

## Installation et mise à jour

1. Sur un poste sain, comparez le SHA-256 de l’archive au fichier de contrôle qui l’accompagne. Décompressez tout le dossier dans un nouvel emplacement de test.
2. Dans ce dossier, comparez le résultat de `Get-FileHash .\Chronoaeris.exe -Algorithm SHA256` au fichier `SHA256.txt`. Ouvrez uniquement un exemplaire de confiance. La somme de contrôle ne certifie pas l’identité de l’éditeur.
3. Pour une première évaluation, choisissez un dossier de fichiers synthétiques puis vérifiez la recherche, l’aperçu et la copie dans une autre destination vide. Comparez les empreintes source et destination.
4. Le nouveau raccourci Chronoaeris.lnk est testé avant le retrait de l’ancien. L’outil de déploiement du projet vérifie les tests et l’empreinte, attend la fermeture du programme si nécessaire et conserve le binaire précédent. N’écrasez pas manuellement le binaire installé.

## Changements et résultats

- File DNA compare des repères répartis dans les documents et les données binaires. Le classement « identique » impose la même longueur et la même empreinte SHA-256 complète.
- Le rejeu de 2 400 paires corrige les 216 omissions et les trois faux liens connus. Le nouveau lot synthétique de 1 260 relations et 1 260 contrôles négatifs a donné 100 % de précision, de rappel et de F1. Ces scores ne prédisent pas la qualité sur des documents professionnels. Confirmez chaque relation proposée.
- Les 36 tests du moteur ont réussi. Lors de l’intégration initiale de la rc.5, les huit copies de référence ont conservé leurs empreintes. Word, Excel et AutoCAD ont rouvert sept fichiers. Le PDF a été vérifié par empreinte uniquement.
- Le cadran et son orbite identifient désormais CHRONOAERIS dans Windows, le volet latéral, la recherche et la fenêtre À propos. Le profil RecoverDesk et l’ancien exécutable restent à leur emplacement.

## Limites et distribution

La lecture d’images NTFS, FAT32 et exFAT couvre des structures synthétiques précises. Aucune validation sur deux supports physiques dédiés. Le profil de diffusion désactive l’export des plages forensiques. Le binaire interne autorise uniquement une destination physique identifiée et distincte pour ces exports expérimentaux. Les données écrasées ou rendues indisponibles par TRIM ne peuvent être recréées. Recherchez une autre copie accessible.

Consultez la [matrice de prise en charge](SUPPORT.fr.md), les [règles de sécurité](SECURITY.md), l’[inventaire](LICENSE-INVENTORY.md) et le [SBOM](docs/rc5/sbom.cdx.json). La redistribution externe reste suspendue.
