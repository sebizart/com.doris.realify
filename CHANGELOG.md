# Changelog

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
