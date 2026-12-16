# CHRONOAERIS · Matrice de prise en charge

Les vérifications de la rc.5 portent sur des cas de laboratoire. Une entrée de journal ou une signature peut subsister alors que les données du fichier ont disparu.

| Fonction | Ce que fait CHRONOAERIS | Limite de qualification |
|---|---|---|
| Recherche et index | Fichiers locaux accessibles, noms Unicode, filtres, contenu facultatif et doublons | L’index peut être décalé. F5 actualise la couverture. Les droits Windows et les exclusions s’appliquent. |
| Récupération | Recherche de copies existantes, sauvegardes, corbeille et versions déjà accessibles | Les fichiers verrouillés, déplacés ou absents peuvent être ignorés. Aucun téléchargement automatique. |
| Time Machine | Historique observé, événements connus ou inférés, imports de traces | L’historique dépend des sources disponibles. Une date de modification n’indique pas la date de suppression. |
| File DNA et comparaison | Empreinte SHA-256, repères de contenu et comparaison bornée | Les rapprochements probables nécessitent un contrôle humain. Les scores sont synthétiques. |
| Projets | Vérification et copie des éléments retenus vers une destination distincte | Aucun fichier d’origine écrasé. Examinez les éléments refusés ou absents. |
| Smart Shield | Conservation après lecture stable des fichiers surveillés | Une révision très brève peut échapper au contrôle. Coffre v2 chiffré. Ancien coffre et index en clair. Voir [la migration](docs/Encryption.md). |
| Scan avancé | Lecture hors ligne de structures sélectionnées | Expérimental. Le profil de diffusion bloque les exports de plages, y compris depuis les projets. |

## Sources et systèmes de fichiers

| Source | Cas pris en charge | Hors qualification |
|---|---|---|
| Dossiers Windows | Énumération par les API Windows, fichiers cachés et filtres | Accès SMB et périphériques USB en conditions réelles, contournement des droits |
| Historique et instantanés | Dossiers déjà accessibles | Création, suppression ou reconstruction de clichés VSS |
| Exports USN v2 et MFT | Noms, événements et, pour certains enregistrements, octets résidents | Collecte privilégiée continue et datation certaine d’une suppression |
| Image NTFS | Partition dès l’octet zéro, secteurs de 512 octets, enregistrements de 1 024 octets, MFT et bitmap contigus. Reconstruction de certaines plages libres fragmentées si le plan subsiste | Disposition arbitraire, flux chiffrés ou clairsemés, plages réallouées |
| Image FAT32 | Entrée courte supprimée à la racine et un cluster libre | Chaînes fragmentées et reconstruction générale des noms longs |
| Image exFAT | Entrée compatible à la racine, bitmap et données contiguës | Chaînes arbitraires et réparation de volume |
| Image brute | Signatures PDF et JPEG contiguës | Preuve de suppression, fragments disjoints ou intégrité garantie |

## Formats

| Famille | Analyse et limites |
|---|---|
| DWG, BAK, SV$ | Signature, version, empreinte et différences binaires. Aucune reconstruction géométrique. |
| DXF | Certains codes ASCII d’entités, de blocs et de calques. Aucun rendu CAO. |
| DOCX, XLSX, XLSM | Paragraphes, cellules, valeurs et formules stockées. Aucune exécution de macro ni recalcul. |
| DOC, XLS, ASD, WBK | Reconnaissance ou conteneur selon le format, recherche de copies et indices binaires. |
| PDF | Marqueurs et certaines chaînes visibles. Aucun OCR, déchiffrement ou rendu complet. |
| Images | En-têtes et dimensions selon le format. Comparaison pixel à pixel limitée aux BMP 24 bits non compressés compatibles. |
| TXT, CSV et code | Texte et différences dans les limites de lecture. |
| Archives et autres binaires | Empreinte et comparaison partielle. Aucune réparation générale. |

Ne travaillez jamais sur le disque physique étudié. Utilisez une image de travail et une destination sur un autre support physique sain. Si l’identité des disques est inconnue, l’export forensique est refusé. Aucune récupération d’octets physiquement écrasés ou perdus après TRIM.

Smart Compare expose des identifiants de styles, l’ordre des feuilles, certaines références directes de texte PDF, des décomptes DXF et des pixels BMP compatibles. Un numéro d’objet PDF ne donne pas la position visuelle de la page. Aucun calcul de formule, OCR ou contrôle de géométrie DWG. [Validation Office](docs/Qualification-DNA.md)

| Entrée rc.9 | Indices | Limite |
|---|---|---|
| DOCX / XLSX avec répertoire ZIP tronqué | Parties intactes contrôlées par CRC dans File DNA | Aucun fichier réparé. Ce mode exclut chiffrement, ZIP64 et descripteurs de données. |
| Enregistrements supprimés et signatures | Lecture bornée des images hors ligne | Expérimental. Les traces ne prouvent pas la présence des octets. L’export expérimental est bloqué dans les profils stable et public. |
| Secteurs écrasés ou éliminés par TRIM | Aucune récupération du contenu disparu | Préserver la source et choisir une destination indépendante. |
