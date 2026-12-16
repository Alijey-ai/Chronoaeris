# CHRONOAERIS 3.0.0-rc.9 — The File Time Machine

**Find. Trace. Recover. Preserve.**

Préversion publique en code source pour Windows x64. [Compiler et tester](README.fr.md) · [Fonctions et limites](SUPPORT.fr.md) · [Sécurité](SECURITY.md)

## À découvrir

Explorez les dossiers choisis, comparez les révisions avec File DNA et Smart Compare, puis suivez les événements dans Time Machine. Vérifiez les relations proposées avant toute récupération de projet. Smart Shield conserve les versions futures des fichiers surveillés. Les deux thèmes et les interfaces française et anglaise sont disponibles.

La rotation des clés vérifie désormais tous les blocs des versions chiffrées. Une altération bloque la rotation. L’analyse Office contrôle les CRC et lit en mémoire certaines parties XML intactes si le répertoire ZIP est tronqué. La recherche évite des décodages de noms et des rafraîchissements de filtres inutiles. Avant les imports, Smart Shield vérifie une copie chiffrée distincte avec son propre trousseau sur le même disque. Prévoyez deux copies supplémentaires et une sauvegarde hors ligne. La chronologie exige des dates distinctes pour suggérer un remplacement. La comparaison couvre davantage de structures Office, certains textes PDF, les décomptes DXF et les pixels BMP. Les paramètres permettent la vérification, la rotation des clés DPAPI et la migration sans écriture dans v1. Les trois imports synthétiques ont été restaurés après une interruption. Huit copies d’intégration ont conservé leurs empreintes. [Procédure et limites](docs/Encryption.md)

File DNA reste expérimental. Les 2 000 paires Office de la rc.8 sont désormais classées correctement, dont 100 archives tronquées. Sur 2 400 nouvelles paires synthétiques, DOCX et XLSX comptent chacun 540 vrais positifs, 600 vrais négatifs, aucun faux positif et 60 faux négatifs (précision 100 %, rappel 90 %, F1 94,74 %). Les 120 échecs concernent des contenus altérés. Les indices extraits ne garantissent pas que le document s’ouvre.

## Contrôle de l’archive

Téléchargez le ZIP source nommé et son fichier de contrôle. Dans le répertoire des téléchargements, vérifiez l’empreinte avant extraction.

```powershell
$zip = 'Chronoaeris-3.0.0-rc.9-source.zip'
if ((Get-FileHash $zip).Hash -ne (Get-Content "$zip.sha256").Split(' ')[0]) { throw 'Empreinte incorrecte' }
```

Cette empreinte vise uniquement le ZIP nommé. GitHub propose aussi ses propres archives. Le SBOM CycloneDX inventorie chaque fichier source suivi et son empreinte. Les mentions de tiers sont jointes. La livraison ne contient ni exécutable Windows, ni installateur, ni runtime .NET.

## Validation et limites

41 tests moteur sur 41 et contrôles WPF réussis en local. File DNA atteint 100 % de précision, de rappel et de F1 sur 6 968 paires synthétiques étiquetées, dont des régressions connues. Le résultat sur des documents professionnels demeure incertain.

Les essais sur matériel dédié et Windows 11 vierge restent à faire. La compilation publique décrite désactive l’export expérimental de plages d’image. Utilisez un poste sain et des données fictives. Ne rien écrire sur le disque examiné. Les données définitivement écrasées ou éliminées par TRIM sont irrécupérables. Les originaux v1, les restaurations et l’index restent lisibles. Sauvegardez le dossier v2 complet et le profil Windows. La perte des clés peut empêcher définitivement la restauration.

La licence MIT couvre les contributions originales au code et à la documentation. Les visuels et les éléments tiers ont des conditions distinctes. Les vérifications de marque et de redistribution binaire se poursuivent.
