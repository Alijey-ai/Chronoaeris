<p align="center"><img src="docs/brand/Chronoaeris.png" width="350" alt="CHRONOAERIS — The File Time Machine"></p>

[![Local Windows x64 build](docs/brand/build.svg)](docs/Validation.md) [![Core regression tests](docs/brand/tests.svg)](docs/Validation.md)

# CHRONOAERIS 3.0.0-rc.6

**Find. Trace. Recover. Preserve.**

Préversion locale en attente de vérification de la marque et des droits de diffusion. Utilisez le SBOM livré avec cet exécutable. Le raccourci Chronoaeris.lnk conserve le profil RecoverDesk. La version est visible dans Paramètres → À propos.

## Dossier de qualification

[Notes de version](RELEASE-NOTES.fr.md) · [Fonctions, formats et systèmes de fichiers](SUPPORT.fr.md) · [Inventaire des licences](LICENSE-INVENTORY.md) · [SBOM archivé rc.5](docs/rc5/sbom.cdx.json) · [Sécurité](SECURITY.md) · [Contributions](CONTRIBUTING.md)

Contrôlez d’abord l’empreinte de l’archive sur un poste Windows x64 sain. Conservez toutes les notices. Le moteur .NET est intégré. La [validation sur un Windows 11 vierge](docs/rc5/Windows-11.md) reste à effectuer. La précision, le rappel et le score F1 de 100 % se rapportent uniquement au lot synthétique de 2 520 paires. Les [empreintes de reproduction](docs/rc5/reproduction.txt) permettent de contrôler le code du test et ses sorties. Les essais sur supports physiques dédiés restent à effectuer. La licence MIT couvre le code et la documentation d’origine. Les droits de publication de la marque et la redistribution du binaire Microsoft embarqué restent distincts. Voir les [mentions complètes](THIRD-PARTY-NOTICES.txt).

Préversion locale pour Windows x64. File DNA a classé correctement les 2 520 nouvelles paires synthétiques. La précision sur documents réels reste à mesurer. Vérifiez chaque relation avant restauration. Le binaire est autonome et non signé.

La recherche réutilise le dernier index vérifié. Appuyez sur **F5** pour prendre en compte immédiatement les changements effectués pendant la fermeture. La mise à jour automatique se lance après une minute si la recherche reste visible.

Retrouvez un fichier, suivez les traces de ses versions et comparez les copies disponibles. Les traitements restent sur votre poste Windows. Cette version est réservée à l’évaluation locale.

![Time Machine](docs/screenshots/dark-timeline.png)

[Validation locale](docs/Validation.md) · [Formats et limites](docs/Support.md) · [Design](docs/Design.md) · [Roadmap](docs/Roadmap.md) · [MIT pour le code original](LICENSE)

Pour tester l’exécutable autonome, extrayez le paquet complet sur un poste sain, comparez le résultat de `Get-FileHash .\Chronoaeris.exe` avec `SHA256.txt`, puis ouvrez Chronoaeris.exe.

## Langue et apparence

Les nouveaux profils démarrent en anglais et en thème clair. En bas du volet, **Français · FR** passe en français et **English · EN** rétablit l’anglais. Le bouton au soleil ou à la lune passe du thème clair au thème sombre. Les deux choix sont indépendants et mémorisés. Les préférences déjà enregistrées sont conservées. Certains diagnostics techniques peuvent rester en français.

## Avant de commencer

Utilisez le raccourci **CHRONOAERIS** du Bureau sur un disque sain. Sans index, choisissez les dossiers qui vous intéressent. Une nouvelle sélection remplace la liste précédente. L’analyse se déroule en arrière-plan. **Couverture** montre les racines, les exclusions et les surveillances actives. La commande **Effacer l’index** du menu **…** supprime les métadonnées de recherche. Les requêtes restent en mémoire pendant la session.

Ne démarrez jamais Windows ou CHRONOAERIS depuis le disque physique à préserver. Même le lancement du fichier unique peut écrire dans le cache Windows. Sur une autre machine saine, travaillez sur une copie. Déclarez `$env:SAVETRACE_INVESTIGATION='1'` avant toute commande pour bloquer l’installation, les écritures applicatives et la surveillance. L’argument `--forensic` restreint la session de l’application. Il ne remplace ni un bloqueur matériel d’écriture ni un poste sain. Aucun mécanisme ne détermine seul quels supports font l’objet d’une expertise.

## Enquête sur un fichier

- Essayez « Retrouve mes fichiers Excel de la semaine dernière ». Le bouton **Modifier les filtres** permet de corriger la traduction locale. Une recherche de suppression exploite les traces déjà disponibles et la corbeille accessible.
- Sélectionnez un fichier, ouvrez **Time Machine**, puis lancez **File DNA**. Filtrez par **Liens détectés**. Vérifiez les indices avant de confirmer ou de rejeter une proposition pour la session. Cliquez sur une autre version puis sur **Comparer**.
- Dans **Projets**, filtrez par nom approché, `path:dossier`, `after:2026-01-01` ou `before:2026-12-31`. Explorez le graphe puis choisissez les lignes à restaurer. Le bouton **Restaurer le projet…** prépare une nouvelle arborescence et un compte rendu local.
- Dans **Smart Shield**, vous pouvez ajouter des fichiers ou inclure les documents des dossiers surveillés. Le bouton de vérification contrôle le coffre sans le réparer.

[Guide et limites](docs/File-Intelligence.md) · [Chronologie](docs/screenshots/time-machine.png) · [Projets](docs/screenshots/projects.png) · [Comparaison](docs/screenshots/compare.png)

## Disposition

- **Ctrl+B** ou le bouton du volet permet de passer de 220 à 56 unités WPF. Survolez une icône pour lire son infobulle.
- **Alt+P** affiche ou masque l’aperçu. Faites glisser la poignée centrale pour régler sa largeur. Le texte et les métadonnées se sélectionnent et se copient. Quand la place manque, le chemin reste accessible dans l’aperçu.
- **Ctrl+F** place le curseur dans la recherche. **F5** actualise la recherche ou la chronologie et lance une analyse rapide dans Récupération. **Échap** annule une opération. **Ctrl+C** copie le chemin de la ligne sélectionnée dans la recherche.
- Cliquez sur un en-tête pour trier, déplacez-le pour réorganiser les colonnes ou faites glisser sa bordure pour le redimensionner. Le clic droit ouvre les actions de la sélection. Le menu **…** permet de masquer le chemin et de rétablir les colonnes de recherche et la largeur d’aperçu.
- Les commandes du bas contrôlent la langue, le thème, les animations et le raccourci global de session. **Animations · Auto** respecte Windows. Les clics successifs sélectionnent les animations actives, le mouvement réduit, puis le mode automatique.

## Recherche

Utilisez Ctrl+F, puis tapez un nom, un chemin ou plusieurs critères. Le raccourci global Ctrl+Alt+F est facultatif pour la session. Un espace combine les critères. Utilisez des guillemets pour les expressions. Les résultats sont limités aux 500 premiers. Affinez la requête en cas de limite.

| Requête | Fonction |
|---|---|
| `projet`, `~projet`, `*.dwg` | Fragment de nom, une faute tolérée, masque |
| `ext:pdf`, `ext:`, `type:image`, `type:folder` | Extension, sans extension, catégorie ou dossier |
| `hidden:true path:Documents` | Éléments masqués dans un chemin contenant Documents |
| `size:>100MB after:2026-01-01` | Plus de 100 Mio et modification depuis le 1er janvier inclus |
| `before:2026-12-01`, `date:2026-11-30` | Date locale de modification |
| `re:^plan[0-9]+` | Expression régulière sur le nom normalisé |
| `content:facture` | Activez **Contenu** pour autoriser la lecture de texte compatible |

Le contenu s’extrait à la demande dans un cache mémoire borné. Décochez **Contenu** pour le vider. Word et Excel modernes, TXT, CSV et certains PDF textuels sont pris en charge. Aucun OCR, déchiffrement, exécution de macro ou moteur Office embarqué. Les PDF avec polices encodées peuvent ne rien renvoyer. Les doublons se comparent par taille, préfixe puis SHA-256. Un lien physique déjà compté est exclu. Les octets répétés indiquent un volume logique. Aucun fichier n’est supprimé.

## Récupération et protection

1. **Récupération** conserve l’analyse rapide, complète ou ciblée des formats AutoCAD, Excel, Word et PDF. Sélectionnez les candidats pour voir les versions et copier vers un autre emplacement. [Guide des formats historiques](docs/Guide-utilisateur.md).
2. **Scan avancé** examine une image brute pour rechercher des fragments contigus PDF/JPEG, un export USN v2 ou une MFT exportée compatible. Une entrée de journal ne contient pas le document. Une signature peut être un faux positif. Vérifiez les copies dans un environnement isolé.
3. **Time Machine** regroupe la sélection courante, des résultats de l’index, la corbeille de l’utilisateur, le coffre, les résultats de récupération et les traces importées. Pour les sauvegardes automatiques, commencez par une analyse rapide. Sélectionnez un dossier File History ou un cliché déjà rendu accessible. Les correspondances de nom ne prouvent pas une filiation.
4. **Protection** configure les emplacements surveillés, le coffre, les exclusions, la durée et le quota. Elle cible les sauvegardes reconnues des applications prises en charge. Elle ne constitue pas une sauvegarde intégrale du disque.

Ne lancez aucun fichier douteux. Les données physiquement écrasées ou éliminées par TRIM ne sont pas restaurables par CHRONOAERIS. [Compilation](docs/Compilation.md) · [Roadmap](docs/Roadmap.md).

## Aperçu avec données de test

![Recherche dans un dossier synthétique. La colonne Chemin a été masquée pour la capture.](docs/screenshots/search-synthetic.png)
