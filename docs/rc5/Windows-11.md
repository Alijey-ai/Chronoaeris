# Clean Windows 11 acceptance · PENDING

Target the internal rc.5 ZIP only. Use a disposable, licensed Windows 11 x64 VM on healthy storage with a standard account, no shared personal folders, no developer SDK, no preinstalled modern .NET or Windows Desktop runtime and no SaveTrace profile. Keep the built-in Windows .NET Framework intact. Record the OS build, installed program list and checks for both system-wide and per-user runtimes. A missing dotnet command alone cannot prove absence. Snapshot the VM before testing.

| Stage | Required evidence |
|---|---|
| Installation | Check archive SHA-256, extract all items, verify the executable and manifest. Record any SmartScreen warning with its source context. Never disable protections. |
| First launch | Launch offline. Confirm no runtime installation request, no unresolved library, correct icon and version, a usable search input and normal exit. |
| Search | Index only a generated folder, run a Unicode query, check the expected paths, resize, restart and verify persistence. |
| Recovery | Use a disposable copy and a synthetic prior revision. Restore into an empty destination. Compare SHA-256 with the reference and ensure the source hash did not change. |
| Shutdown | Exercise window close and tray exit. Verify the process stops when explicitly exited and no updates are pending. |
| Upgrade and rollback | In the VM only, start from a hash-verified rc.4 and known synthetic profile. Test upgrade while open, graceful exit, single link, successful rc.5 start and preservation of vault and index. Test an invalid package and a verified rollback using the lab snapshot. Do not replace a workstation executable manually. |
| Closure | Retain checksums, states, elapsed times and sanitized evidence outside the VM, then restore the VM snapshot. Test physical-device export separately on two dedicated devices. |

## Recette Windows 11 vierge · En attente

Préparer une machine virtuelle jetable Windows 11 x64 sous licence sur un disque sain. Utiliser un compte standard, sans dossiers personnels partagés, sans SDK, profil SaveTrace ni runtime .NET moderne ou Windows Desktop préinstallé. Conserver le .NET Framework fourni par Windows. Relever la version du système et les runtimes installés pour le système et l’utilisateur, puis prendre un instantané.

1. Vérifier les empreintes du ZIP et de son contenu. Extraire l’intégralité du dossier. Consigner les avertissements réels sans désactiver les protections.
2. Lancer hors ligne, vérifier l’icône, la version, la disponibilité du champ de recherche et l’absence de dépendance manquante ou de demande d’installation.
3. Indexer uniquement des fichiers synthétiques, tester une recherche Unicode, redimensionner et vérifier la persistance après redémarrage.
4. Restaurer une version de référence dans un dossier vide. Comparer les empreintes de la source et de la copie. Vérifier la fermeture complète depuis la fenêtre et la zone de notification.
5. Uniquement dans le laboratoire, tester la mise à jour depuis une rc.4 vérifiée, le report pendant l’utilisation, la fermeture normale, l’unicité du raccourci, l’index et le coffre synthétique. Tester un paquet invalide puis le retour à l’état antérieur à partir de l’instantané.
6. Conserver un relevé anonymisé et restaurer la machine de test. La récupération physique exige deux supports de laboratoire distincts.

Une exécution locale sur une machine de développement, même avec un profil vide, ne valide pas cette recette.
