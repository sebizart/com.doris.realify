# Changelog

## 0.14.1
- Préservation des textes supprimée : les zones de texte de la capture Unity ne sont plus recollées sur l'image IA (effet de collage, de flou et de superposition). Les textes sont entièrement redessinés par FLUX, guidé par le prompt.
- Le lecteur de texte (rapidocr_onnxruntime) n'est plus installé ; une installation existante n'a rien à refaire.
- Capture anticrénelée : la vue est rendue au double de sa résolution puis réduite (suréchantillonnage 4×). Plus de bords en escalier transmis à FLUX ni recopiés par la préservation des textes.

## 0.14.0
- Composant « Realify Exclusions » (Add Component › Doris › Realify Exclusions) : les GameObjects de sa liste, enfants compris, sont masqués pendant la capture du rendu IA et réaffichés juste après.
- File de rendus : « Nombre d'images » 1, 2, 4 ou 8. Une seule capture de la vue, un seed par image (tirés au hasard, ou qui se suivent avec un seed fixe). Le modèle reste chargé entre les images.
- Pendant la file : « Image n / N », temps restant pour toute la file, « Arrêter après celle-ci » et « Annuler ».
- Après la file : vignettes ; un clic affiche l'image, un clic sur la vignette sélectionnée l'ouvre (comme l'aperçu « Après »), un double-clic reprend son seed.

## 0.13.1
- Remplacement de texte : quand les Indications demandent de remplacer un texte, le prompt passe en mode édition (le remplacement devient l'instruction principale, les consignes « lettres et marquages exacts » sont retirées).
- Textes préservés : plus de lettres dédoublées, la zone recopiée ne garde de l'image IA que sa teinte et sa luminosité.

## 0.13.0
- Bouton « ? » à côté des Indications : exemples à ajouter d'un clic (changer un texte, une couleur, préciser une lumière, un matériau, ajouter un détail) et règles d'écriture.
- Indications : les changements demandés (remplacer un texte, changer une couleur…) ne sont plus contredits par les consignes fixes du prompt, qui gardent tout le reste « à l'exception des changements demandés ».
- Remplacement de texte : avec « Replace the text "A" with "B" » ou « remplace le texte « A » par « B » », la zone où « A » est détecté n'est plus recopiée depuis la capture ; les autres textes restent préservés.

## 0.12.0
- Champ « Indications » toujours visible (remplace « Détails supplémentaires » du mode avancé) : ce qui y est écrit ouvre le prompt, là où FLUX y prête le plus d'attention.
- Importance « Forte » (par défaut) : les indications sont aussi rappelées à la fin du prompt.

## 0.11.0
- Textes préservés automatiquement : les zones de texte de la capture Unity (noms, numéros, panneaux, logos) sont détectées (RapidOCR) et leur dessin est recopié net dans l'image IA, en gardant l'éclairage et la couleur du rendu.
- Météo : deux niveaux de nuages intermédiaires, « Peu nuageux » et « Nuageux » (nuages fragmentés avec du ciel bleu), entre « Dégagé » et « Couvert ». Les réglages enregistrés gardent leur météo.
- Prompt : consigne de lisibilité des lettres, chiffres, logos et panneaux.
- Installation : lecteur de texte rapidocr_onnxruntime ajouté (environ 80 Mo, une seule fois).

## 0.10.2
- Corrigé : « name 'Image' is not defined » au rendu avec un effet d'objectif actif.
- Le serveur Python redémarre de lui-même quand son script a changé (une mise à jour du plugin s'applique sans relancer Unity).

## 0.10.1
- Catalogue des modèles : liste de référence des versions FLUX.2 klein (9B compressé, 4B et 9B pleine précision, 4B base), modèles de la communauté en option, seuls les modèles installables et utilisables sur la machine affichés (RAM totale, plus gros composant dans la VRAM).
- Serveur : modèle chargé entièrement sur la carte seulement s'il tient dans la VRAM, sinon par étapes.
- Corrigé : la restauration d'un layout RTE contenant la fenêtre Rendu IA échouait (fenêtre enregistrée seulement à l'ouverture du menu).
- Corrigé : changer le tri pendant le chargement du catalogue gelait Unity.

## 0.10.0
- Prompt au format FLUX.2 : couleurs et textures des objets conservées, image propre sans grain.
- Prise de vue : rendu, objectif, profondeur de champ, mise au point.
- Effets d'objectif : FOV, aberration chromatique, vignettage, halo, reflets.
- Interface traduite en français et en anglais (tables RTE).
- Catalogue Hugging Face chargé automatiquement en mode avancé.

## 0.9.0
- FLUX.2 klein uniquement, gestionnaire de modèles avec catalogue Hugging Face.

## 0.8.0
- Première version : rendu IA de la vue RTE, galerie, métadonnées PNG.
