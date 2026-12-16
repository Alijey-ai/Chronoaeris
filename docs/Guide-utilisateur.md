# Guide utilisateur

## Retrouver un document

1. Ouvrez **Récupération** dans CHRONOAERIS. **Analyse rapide** examine les emplacements de récupération trouvés pour AutoCAD, Office et Acrobat, ainsi que des dossiers temporaires Windows.
2. Pour rechercher dans un projet, choisissez **Choisir un dossier**. Pour combiner plusieurs dossiers ou lecteurs locaux, choisissez **Analyse complète**, sélectionnez-les puis lancez l’analyse. L’analyse descend dans les sous-dossiers accessibles.
3. Utilisez les filtres AutoCAD, Excel, PDF ou Word, la recherche par nom, le type de fichier, la période et l’état de récupération. **Effacer** réinitialise les filtres.
4. Sélectionnez des lignes avec **Ctrl** ou **Maj**. **Tout sélectionner** sélectionne les lignes affichées. **Voir les versions** affiche les copies associées par ordre de modification et repère la plus récente. **Ouvrir l’emplacement** ouvre le dossier source dans l’Explorateur.
5. Cliquez sur **Récupérer**, puis confirmez la destination configurée ou choisissez un autre dossier. CHRONOAERIS génère un nom disponible. Par exemple, `Plan (1).dwg` est utilisé si `Plan.dwg` existe déjà.

**F5** lance l’analyse rapide. **Ctrl+F** place le curseur dans la recherche. **Échap** annule une analyse ou une copie en cours. Les résultats détectés et les copies déjà vérifiées restent disponibles.

## Interpréter les états

| État | Conséquence |
| --- | --- |
| Format reconnu | La structure consultée identifie un format et autorise une copie. Ouvrez-la ensuite manuellement dans un logiciel de confiance pour contrôler son contenu. |
| Vérification partielle | Seule une partie de la structure a pu être confirmée. Le détail de la ligne indique si la copie est possible ou si l’application d’origine est nécessaire. |
| Via l’application d’origine | **Récupérer** affiche la procédure native. L’export brut proposé conserve l’extension et les octets de la sauvegarde. |
| Fichier incomplet ou suspect | La copie est désactivée pour ce résultat. Si le fichier est verrouillé ou en cours d’écriture, réessayez après sa fermeture. |

Une sauvegarde AutoCAD valide peut être copiée en `.dwg`. Dans AutoCAD, utilisez le Gestionnaire de récupération de dessin ou la commande `RECOVER` si le dessin pose problème. Les sauvegardes BAK se trouvent généralement près de leur DWG. Pour un emplacement spécial, vérifiez **Options → Fichiers** et les réglages `SAVEFILEPATH` ou `MOVEBAK`. [Documentation Autodesk](https://help.autodesk.com/view/ACADWEB/ENU/?caas=caas%2Fsfdcarticles%2Fsfdcarticles%2FUnderstanding-AutoCAD-backup-and-autosave-files.html)

Pour Word ou Excel, relancez l’application et consultez le volet **Récupération de document**. Vous pouvez aussi utiliser **Fichier → Informations** et la commande de récupération des documents ou classeurs non enregistrés. Conservez les macros désactivées et enregistrez le résultat sous un nouveau nom. [Word](https://support.microsoft.com/en-au/office/recover-an-earlier-version-of-a-word-file), [Excel](https://support.microsoft.com/en-us/office/collab-files/recover-an-earlier-version-of-an-office-file)

Pour une sauvegarde propriétaire d’Acrobat, relancez Acrobat ou ouvrez le PDF d’origine. Acceptez l’invite de restauration lorsqu’elle est proposée, puis enregistrez une copie. Le fichier de sauvegarde peut dépendre du document original. [Documentation Adobe](https://helpx.adobe.com/my_en/acrobat/using/saving-pdfs.html)

## Préserver les prochaines sauvegardes

1. Dans **Paramètres**, ajoutez les dossiers de sauvegarde automatique que vous souhaitez surveiller.
2. Vérifiez la destination, le dossier parent du coffre, la durée de conservation et le quota. Les nouvelles versions sont chiffrées dans `RecoverDesk-Vault.v2`. Pour copier les anciennes, lancez **Chiffrer les anciennes copies**, puis **Vérifier · SHA-256**. Conservez le dossier complet et le profil Windows. [Migration et restauration](Encryption.md).
3. Activez **Activer la protection automatique** et enregistrez. Une fois la protection activée, réduire ou fermer la fenêtre place CHRONOAERIS dans la zone de notification. Vous pouvez rouvrir la fenêtre ou quitter CHRONOAERIS depuis cette icône.
4. Cochez séparément **Lancer CHRONOAERIS au démarrage de Windows** si vous souhaitez conserver cette protection après un redémarrage. Si vous déplacez l’exécutable, désactivez puis réactivez ce réglage depuis son nouvel emplacement.

La protection fonctionne tant que CHRONOAERIS est lancé. La rétention retire les versions authentifiées du coffre selon leur âge ou lorsque leur stockage dépasse le quota. Changer de dossier parent ouvre un autre coffre. Sélectionnez l’ancien dossier parent pour revoir ses versions.

L’analyse et la surveillance respectent les permissions Windows. Pour cette analyse de sauvegardes, les lecteurs réseau, les jonctions et les contenus hors connexion sont ignorés. CHRONOAERIS recherche les fichiers encore présents sur le système de fichiers.
