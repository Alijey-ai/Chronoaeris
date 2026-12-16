# CHRONOAERIS 3.0.0-rc.6 — The File Time Machine

**Find. Trace. Recover. Preserve.**

Première préversion publique en code source pour Windows x64. [Compiler et tester](README.fr.md) · [Fonctions et limites](SUPPORT.fr.md) · [Sécurité](SECURITY.md)

## À découvrir

Explorez les dossiers choisis, comparez les révisions avec File DNA et Smart Compare, puis suivez les événements dans Time Machine. Vérifiez les relations proposées avant toute récupération de projet. Smart Shield conserve les versions futures des fichiers surveillés. Les deux thèmes et les interfaces française et anglaise sont disponibles.

## Contrôle de l’archive

Téléchargez le ZIP source nommé et son fichier de contrôle. Dans le répertoire des téléchargements, vérifiez l’empreinte avant extraction.

```powershell
$zip = 'Chronoaeris-3.0.0-rc.6-source.zip'
if ((Get-FileHash $zip).Hash -ne (Get-Content "$zip.sha256").Split(' ')[0]) { throw 'Empreinte incorrecte' }
```

Cette empreinte vise uniquement le ZIP nommé. GitHub propose aussi ses propres archives. Le SBOM CycloneDX inventorie chaque fichier source suivi et son empreinte. Les mentions de tiers sont jointes. La livraison ne contient ni exécutable Windows, ni installateur, ni runtime .NET.

## Validation et limites

36 tests moteur sur 36 et contrôles WPF réussis en local. File DNA atteint 100 % de précision, de rappel et de F1 sur 6 968 paires synthétiques étiquetées, dont des régressions connues. Le résultat sur des documents professionnels demeure incertain.

Les essais sur matériel dédié et Windows 11 vierge restent à faire. La compilation publique décrite désactive l’export expérimental de plages d’image. Utilisez un poste sain et des données fictives. Ne rien écrire sur le disque examiné. Les données définitivement écrasées ou éliminées par TRIM sont irrécupérables. Le coffre local conserve ses contenus en clair.

La licence MIT couvre les contributions originales au code et à la documentation. Les visuels et les éléments tiers ont des conditions distinctes. Les vérifications de marque et de redistribution binaire se poursuivent.
