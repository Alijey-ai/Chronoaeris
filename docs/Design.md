# CHRONOAERIS · Guide visuel

<p align="center"><img src="brand/Chronoaeris.png" width="372" alt="CHRONOAERIS — The File Time Machine"></p>

Le croissant argenté, le cadran et l’orbite cyan évoquent la navigation dans le temps. La signature officielle est **The File Time Machine**. Le lettrage et le slogan font partie de l’image, y compris dans l’interface française.

| Support | Ressource |
|---|---|
| [Bannière GitHub](brand/banner.svg) | Image complète centrée sur fond marine, au format 2:1 |
| En-tête des deux README et des notes de version | [PNG original de 1 448 × 1 086 px](brand/Chronoaeris.png), sans modification |
| Démarrage normal | [Image complète](../src/RecoverDesk.App/Assets/Splash.png) fermée au premier rendu de la fenêtre |
| En-tête du volet déployé | [Logo et signature](../src/RecoverDesk.App/Assets/Header.png) sur fond marine, visible dans les deux thèmes |
| Volet réduit | [Emblème seul](../src/RecoverDesk.App/Assets/Emblem.png) |
| Exécutable, fenêtre et raccourci | [ICO](../src/RecoverDesk.App/Assets/Chronoaeris.ico) de 16, 24, 32, 48, 64, 128 et 256 px |

Ne jamais recomposer le lettrage, recolorer ou déformer la marque. Les ressources sont extraites par `scripts/New-Icon.ps1`. L’icône isole le cadran et son orbite en retirant le fond marine. Dans la recherche initiale, les reliefs transparents clair et sombre disparaissent dès la recherche, l’indexation ou une erreur. Les pixels visibles proviennent du fichier maître. Le script `scripts/Test-Brand.ps1` contrôle l’empreinte du maître et des ressources, puis la présence des sept images dans la section des ressources Windows.

## Lecture et couleur

- Le bleu nuit `#01051B` structure la navigation. Le fond clair `#F7FAFC` et le fond sombre `#06182B` séparent les surfaces sans forts dégradés.
- Le turquoise `#34DFCA` marque l’action et la sélection. Utiliser un vert plus sombre pour les textes sur fond clair. L’argent bleuté `#B2CBDE` distingue les métadonnées. Le bleu `#60A5FA` repère les événements en thème sombre. Une couleur seule ne prouve jamais un lien.
- Segoe UI Variable avec repli Segoe UI. Titres de 24 à 26, fichiers de 13 à 16, métadonnées de 12 en unités WPF. Heures en chasse fixe. Préserver le défilement interne et les infobulles.
- Les boutons de la chronologie suivent l’ordre visible. Les liens du graphe restent accompagnés de libellés. Dans Smart Compare, l’ordre gauche et droite suit les fichiers sélectionnés, sans inférer leur ancienneté.
- Survol 105 ms, apparition des panneaux et mise au point de la recherche 145 ms, navigation latérale 175 ms. Respecter la réduction des mouvements. La progression animée signale le travail en cours sans annoncer un pourcentage fictif.

[Chronologie](screenshots/dark-timeline.png) · [Aperçu](screenshots/preview.png) · [Graphe](screenshots/projects.png) · [Comparaison](screenshots/compare.png)

Le profil initial associe l’anglais au thème clair. Le bouton de langue et le bouton de thème indiquent le choix disponible. Les commandes restent accessibles par leurs icônes dans le volet réduit.
