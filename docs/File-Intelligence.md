# File Intelligence · Guide de validation de CHRONOAERIS 3

## Démonstration reproductible

Utiliser un poste Windows x64 sain avec PowerShell 7 et le SDK .NET 10. Vérifier au préalable que ni le disque de travail ni les répertoires temporaires ne font l’objet d’une investigation. Les tests créent leurs propres fichiers de travail dans un dossier temporaire et n’ouvrent aucune application métier.

```powershell
dotnet build -c Release
dotnet run --project tests/RecoverDesk.Tests -c Release --no-build
dotnet run --project tests/RecoverDesk.Tests -c Release --no-build -- --million
dotnet run --project tests/RecoverDesk.UiChecks -c Release --no-build -- artifacts/Demo
```

Le parcours WPF indexe un projet fictif. Il retrouve deux classeurs, corrige une interprétation de recherche et compare un document de façade avec une révision où la surface passe de 86 à 92 m². La copie A4276.tmp est identique à la référence. Le rejet du lien vers la révision la retire des liens retenus. La confirmation la réintègre. La vue Projets regroupe les chemins et les empreintes. Les mesures incluent un graphe logique de 5 000 candidats. L’affichage est paginé par 48 nœuds de fichiers. Les mesures du moteur excluent la peinture WPF.

## Choisir les éléments à examiner

- **Recherche** prend en charge des expressions déterministes commençant notamment par « Retrouve », « Affiche », « Find » ou « Show ». Le bouton d’interprétation recopie les filtres dans la barre de saisie. La semaine précédente va du lundi au dimanche. Un mois sans année désigne sa dernière occurrence commencée. Utiliser `scope:deleted ext:pdf after:2026-11-01 before:2026-11-30` pour les suppressions datées. Une MFT sans date de suppression ne valide pas ce filtre. `scope:versions` cible les sauvegardes et historiques disponibles. Ce langage est limité à des règles explicites.
- **Time Machine** réunit des sources hétérogènes. La liste générale affiche aussi des entrées sans lien prouvé. Choisir une référence, lancer **File DNA** et filtrer. La date du système de fichiers est modifiable. Les événements de remplacement et de sauvegarde estimés sont des hypothèses. Les enregistrements USN v2 avec noms ancien et nouveau sont rapprochés au sein du même export, pour un même identifiant non nul et un intervalle maximal de 60 secondes. Les identifiants de parent distinguent déplacement et renommage. La MFT ne donne pas à elle seule la date de suppression.
- **Projets** accepte les requêtes approximatives sur le nom et les critères de chemin et de date. Le graphe relie le dossier déclaré à un fichier puis à un autre contenu identique, une référence ou un état indéterminé. Les boutons de zoom, de page et les nœuds de fichiers sont interactifs. Utiliser Ctrl pour une sélection multiple. Les résultats affichés peuvent comprendre des éléments incertains. Examiner l’étendue avant de confirmer. Les rejets sont exclus. Le dossier créé porte un identifiant unique et reprend le lecteur et les répertoires connus. Les traces sans chemin fiable restent séparées. Le rapport local CHRONOAERIS.txt consigne les copies, empreintes, exclusions, indisponibilités et erreurs. Une interruption conserve les copies déjà effectuées. Protéger les rapports comme les documents.
- **Protection** reste facultative. La sélection de fichiers d’un projet préremplit les paramètres à confirmer. Limite de 64 chemins par liste. La surveillance existante des sauvegardes continue. L’option documents ajoute des formats de travail courants. Le coffre vérifie le transfert et déduplique par chemin et SHA-256. Utiliser la vérification du coffre pour relire les contenus enregistrés. Les notifications de changement concernent les versions sauvegardées ou les disparitions possibles détectées pendant la session. La réconciliation périodique ne garantit pas la capture d’un fichier transitoire ou remplacé avant lecture stable.

## Lecture et interprétation

Deux contenus de même taille et de même SHA-256 sont étiquetés identiques. Un gabarit partagé ou des phrases communes peuvent rapprocher des documents distincts. Une forte réécriture peut masquer une vraie parenté. File DNA compare des séries numérotées, des identifiants, des séquences de quatre mots et des blocs distincts de 1 Kio. La règle binaire exige au moins trois blocs et 60 % de recouvrement, avec concordance des deux extrémités échantillonnées. Les séquences sont bornées à 1 024, les blocs à 256, les valeurs uniformes sont ignorées pour les blocs. Les métadonnées et la structure contribuent aux explications. Les indices de nom, de taille et de temps ne suffisent jamais à confirmer un lien.

Les vues d’enquête limitent les résultats courants à 2 000, complétés sous conditions par des correspondances de nom et de taille de la référence. L’ensemble de travail est limité à 5 000 candidats plus la référence. File DNA analyse au maximum 128 fichiers dans une enveloppe de 1 Gio et 512 Mio par fichier. Les lecteurs détaillés et la comparaison octet par octet nécessitent des instantanés de 8 Mio au maximum. Les documents plus volumineux peuvent ne disposer que de leur empreinte. Les décisions sont locales à la session et à la référence. La fermeture efface l’enquête en mémoire.

| Format | Comparaison et limites |
|---|---|
| Excel | Feuilles, cellules, formules et valeurs stockées dans les parties OOXML accessibles. Aucun recalcul ni exécution de macro. |
| Word | Paragraphes, texte et compteurs structurels. Pas de restitution des mises en page. |
| PDF | Objets /Page visibles et chaînes littérales Tj de certains flux simples ou Flate. Ces indices ne donnent pas un décompte certifié ni une liste fiable des pages modifiées. |
| Texte | Alignement de lignes par sous-séquence commune. Au-delà de deux millions de paires, comparaison positionnelle signalée. |
| Images | Dimensions PNG, GIF, JPEG et BMP selon en-tête. Pixels uniquement pour certains BMP 24 bits non compressés de même taille. |
| CAO | Signature et version DWG. Codes d’entités, de couches et de blocs dans les DXF textuels compatibles. Aucune comparaison géométrique DWG. |
| Autres | Taille, SHA-256, date, nombre de positions différentes et premier décalage lorsque la taille le permet. |

Les lecteurs limitent le XML, les entrées ZIP et les sorties et refusent les DTD. Un fichier hostile peut rester dangereux. Les attributs de contenu et les empreintes ne constituent pas une analyse antivirus.

## Préservation

Les clichés VSS doivent être rendus accessibles sur un emplacement local compatible sans redirection. Les exports USN, MFT et images brutes sont apportés par l’utilisateur. Aucune interception privilégiée du journal ou création de cliché. L’extraction d’un segment d’image ou d’une MFT exige deux disques physiques distincts selon les [étendues du volume Windows](https://learn.microsoft.com/en-us/windows/win32/api/winioctl/ni-winioctl-ioctl_volume_get_volume_disk_extents). Le contrôle refuse les réponses ambiguës et les volumes multiples. Il ne qualifie pas le stockage virtuel sous-jacent.

Le mode investigation bloque les écritures applicatives et le déploiement. Utiliser un poste sain, déclarer le mode avant le lancement et travailler sur des copies. Aucun logiciel ne peut neutraliser ici les écritures de Windows sur son disque système. Les fichiers écrasés physiquement ou indisponibles après TRIM ne sont pas reconstruits.

Les captures de démonstration à publier doivent être sélectionnées et contrôlées individuellement. Ne jamais envoyer le répertoire artifacts, les profils, les chemins privés ou les rapports d’enquête. Publication suspendue jusqu’à l’approbation du CTO.
