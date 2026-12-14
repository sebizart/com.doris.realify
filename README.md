# Doris Realify

Rendu photo-réaliste par IA de la vue Scene RTE active : la vue est capturée, envoyée avec un prompt au modèle **FLUX.2 klein 4B** (image vers image, 4 étapes) qui tourne en local sur la carte graphique, puis l'image finale est ouverte.

```
Unity (RTE)                                  Python (processus séparé, reste chargé)
──────────────────────────────────          ──────────────────────────────────────────
caméra de la vue Scene active → PNG    →    Flux2KleinPipeline (diffusers + SDNQ 4 bits)
prompt, seed, taille (JSON sur stdin)  →    rendu → PNG
progression, résultat (stdout)         ←    @@REALIFY {"type": ...}
```

## Activation

Le plugin est géré par **Doris > Plugin Manager** (symbole `DORIS_REALIFY`). Plugin de test : compilé dans l'éditeur et les builds Development ; cocher « Inclure dans les builds release » pour l'inclure dans un build release (symbole `DORIS_REALIFY_RELEASE`).

La fenêtre s'ouvre dans le runtime editor par **Window > Rendu IA**.

## Installation du modèle

Au premier lancement, le bouton **Installer le modèle** installe tout dans `%LOCALAPPDATA%\Doris\Realify`, sans rien demander d'autre sur le poste :

1. `uv` (téléchargé depuis GitHub, astral-sh/uv)
2. Python 3.12 géré par uv, environnement virtuel `venv`
3. PyTorch CUDA 13 (`--torch-backend cu130` de uv, une seule résolution pour que torch ne soit jamais remplacé par la version CPU), diffusers, transformers, accelerate, sdnq ; puis contrôle (`check`) : torch avec CUDA, GPU détecté, import du pipeline. En cas d'échec, PyTorch CUDA est réinstallé automatiquement. Si le serveur détecte plus tard un environnement cassé, l'étape est invalidée et « Reprendre l'installation » réapparaît.
4. Le modèle **déjà quantifié en 4 bits** `Disty0/FLUX.2-klein-4B-SDNQ-4bit-dynamic` (5,1 Go en safetensors au lieu de 16 Go pour l'original), révision figée `45e9cc7`, dans `model/`. Téléchargeur intégré : chaque gros fichier est découpé en blocs de 32 Mo téléchargés en parallèle (12 connexions), puis vérifié (sha256).

Total ≈ 9 Go à télécharger.

**Reprise** : chaque étape terminée est mémorisée (`packages.ok`, `model.ok`). Pour le modèle, la liste des blocs terminés est enregistrée à côté de chaque fichier (`.part.json`) : après une annulation, un plantage ou une coupure réseau, **Reprendre l'installation** ne retélécharge que les blocs manquants.

**Contrôles pendant le téléchargement** :

* accès à Hugging Face vérifié au départ (message clair si réseau, proxy ou pare-feu bloquent) ;
* espace disque vérifié avant de commencer ;
* affichage en continu : Go reçus / total, débit, temps restant, et « aucune donnée depuis N s » dès 15 s sans réception ;
* chaque bloc en échec est retenté 5 fois ; sans aucune donnée pendant 90 s (ou si le processus ne répond plus pendant 120 s), le téléchargement est relancé automatiquement jusqu'à 4 fois en reprenant les blocs déjà reçus ;
* intégrité : sha256 de chaque fichier comparé à celui publié sur Hugging Face ; un fichier corrompu est supprimé et retéléchargé.

**Recommencer de zéro** (installation incomplète ou terminée) : supprime tout le dossier `%LOCALAPPDATA%\Doris\Realify` (uv, Python, paquets, modèle) puis relance l'installation complète. Le bouton demande une confirmation par un second clic dans les 5 secondes.

**Nettoyage** : sont supprimés automatiquement l'archive `uv.zip`, le cache de paquets uv une fois installés, les caches Hugging Face des versions précédentes du plugin (`hf/`) et les captures temporaires de la vue (`Application.temporaryCachePath/Realify`). Supprimer `%LOCALAPPDATA%\Doris\Realify` pour tout désinstaller.

Prérequis : GPU NVIDIA avec un pilote récent (CUDA 13).

Licences : le modèle FLUX.2 klein 4B est sous Apache 2.0 ; la page de la version SDNQ indique à la fois Apache 2.0 et un lien « non-commercial », à vérifier avant un usage commercial. `sdnq` est sous GPL-3.0 : il est installé et exécuté dans un processus Python séparé, jamais lié au projet Unity.

## Mémoire

* Modèle 4 bits : chargé entièrement sur la carte graphique à partir de 10 Go de VRAM, sinon déchargement par composant (l'encodeur de texte quitte la carte après le prompt).
* Multiplication matricielle INT8 activée automatiquement si Triton est disponible.
* La mémoire GPU est vidée après chaque rendu.
* Le modèle est déchargé automatiquement après 10 min sans rendu, à la fermeture de la fenêtre, ou avec le bouton **Libérer la mémoire**.

## Utilisation

* **Capture** : une caméra propre et temporaire est placée exactement comme la caméra de la vue Scene active (même objectif, mêmes réglages URP). Les passes de rendu Battlehub (gizmos, sélection, grille) sont coupées le temps de la capture, et les calques UI/RTE sont exclus : l'image ne contient que la scène.
* **Sous l'eau** : la position de la caméra est comparée au niveau de la mer Crest (hauteur des vagues comprise quand Crest la fournit). Sous l'eau, le prompt indique seulement que la vue est immergée et demande de garder la couleur de l'eau, la lumière et la visibilité telles qu'elles sont, sans rien ajouter (particules, rayons, faune, concrétions) ; le moment et la météo ne s'appliquent pas. À la surface, la ligne de flottaison est conservée. L'état détecté s'affiche sous la vue.
* **Mode simple** : moment de la journée (matin, jour, après-midi, coucher de soleil, nuit), météo (calme, nuageux, brouillard, pluie, orage, tempête, neige), mer (calme, agitée, forte houle, sans objet), taille de sortie. Le prompt est construit automatiquement.
* **Prise de vue** (sous Moment, Météo, Mer) : **Rendu** (photo naturelle, cinématographique façon ARRI Alexa, reportage), **Objectif** (24, 35, 50, 85 mm : caractère optique seulement, distorsion, vignettage, douceur ; le cadrage, le champ et la perspective restent ceux de la vue), **Profondeur de champ** (tout net f/11, légère f/4, marquée f/1.8 avec bokeh) et **Mise au point** (centre, premier plan, arrière-plan). En fidélité stricte (et en mode simple), la profondeur de champ est limitée à « Légère » pour ne pas flouter d'objets. Sous l'eau, seule la profondeur de champ s'applique.
* **Effets d'objectif** (sous la mise au point) : **Champ de vision** (« Comme la vue » ou 20 à 100°, appliqué à la caméra de capture seulement, la vue Scene ne bouge pas), **Aberration chromatique** (aucune, légère, marquée), **Effet d'objectif** (aucun, vignettage, reflets du soleil) et **Halo** sur les hautes lumières (aucun, léger, marqué). L'aberration, le vignettage et le halo sont appliqués après le rendu, dans le serveur Python, sur l'image finale : ils sont exacts, reproductibles et ne changent pas les couleurs des objets. Seuls les reflets passent par le prompt.
* **Prompt au format FLUX** (guide FLUX.2 de Black Forest Labs) : rien n'est formulé négativement (FLUX ne gère pas les « no X »), les éléments les plus importants viennent en premier (consigne de transformation, puis appareil, objectif et ouverture nommés, puis lumière et météo, puis matières, puis ce qui doit rester identique), environ 60 à 120 mots. **Couleurs et textures des objets conservées** : c'est la première consigne du prompt et elle est rappelée à la fin ; la lumière et la météo ne modifient que le ciel et la mer (pas de neige déposée sur les objets, pas de contre-jour coloré, pas d'étalonnage couleur). Le réalisme porte seulement sur le rendu des matières existantes (réponse physique, micro-détail dans les textures d'origine, reflets), la dynamique, une image propre sans grain ni bruit, les rebonds de lumière et les ombres de contact. Sous l'eau, le prompt reste sobre : couleur, lumière et visibilité de l'eau conservées, profondeur de champ seulement.
* **Taille de sortie** : même format et même résolution que la vue par défaut, ou ×2, 1080p, 1440p, 4K (toujours au cadrage de la vue). Le modèle génère autour d'1 mégapixel puis l'image est agrandie par IA (Real-ESRGAN ×4, 67 Mo, licence BSD-3, téléchargé au premier usage dans `upscaler/`) ou par Lanczos.
* **Fidélité** : le prompt demande de garder exactement le cadrage, les objets, formes, positions, nombre et couleurs, sans rien ajouter ni inventer ; seuls matériaux, lumière, ambiance et météo deviennent photoréalistes.
* **Mode avancé** : fidélité (libre, équilibrée, stricte), méthode d'agrandissement, prompt généré modifiable (« Réinitialiser » revient au prompt automatique), détails supplémentaires, dossier de sortie.
* **Modèles** (mode avancé) : liste des modèles FLUX.2 klein installés ; un clic choisit celui utilisé pour les rendus, **Désinstaller** supprime ses fichiers (confirmation par second clic ; si c'était le modèle actif, retour au modèle par défaut). Les images déjà générées ne sont jamais touchées. Le mode simple utilise toujours le modèle par défaut (FLUX.2 klein 4B SDNQ 4 bits, testé).
  * **Catalogue Hugging Face** : chargé automatiquement à l'ouverture du mode avancé (puis **Actualiser**, tri **Plus téléchargés** / **Plus récents**) ; il interroge l'API publique de Hugging Face (`diffusers:Flux2KleinPipeline`, tri par téléchargements ou par date) puis vérifie chaque modèle : format diffusers, `model_index.json` de type `Flux2KleinPipeline`, poids `.safetensors` pour le transformer, l'encodeur de texte et le VAE, quantification absente ou SDNQ. Sont refusés, avec la raison : accès restreint (compte Hugging Face requis), bitsandbytes, GGUF, Nunchaku seul, fichiers ComfyUI ou MLX, modèles de test. Chaque ligne indique la date, la licence, la taille réelle et une estimation pour la carte graphique et la RAM du poste.
  * **Autre modèle** : coller un identifiant `utilisateur/modele` ou un lien huggingface.co, **Vérifier**, puis **Installer**.
  * Installation avec le même téléchargeur (reprise, sha256), révision figée au moment de l'installation, dans `models/hf/<utilisateur>--<modele>` ; liste dans `models/realify-models.json`.
  * Modèles distillés (`is_distilled`) : 4 étapes ; modèles « base » : 28 étapes et guidance 4 (beaucoup plus lents). Un modèle ajouté est marqué « non testé » jusqu'à son premier rendu réussi.
  * Les anciens dossiers SDXL et Qwen (versions précédentes) peuvent être supprimés depuis la même section.
* Le modèle est chargé au premier rendu puis reste en mémoire (voir « Mémoire »). **Annuler** arrête Python (le modèle sera rechargé au rendu suivant).
* Pendant la génération, la fenêtre liste les étapes (capture, démarrage de Python, chargement du modèle, lecture de la vue, création de l'image en 4 étapes, décodage, agrandissement, enregistrement) avec leur durée, une barre globale, le temps écoulé et le temps restant estimé d'après vos rendus précédents (PlayerPrefs `Doris.Realify.Timings`).
* **Images conservées** (comme le dossier de sortie de ComfyUI) : chaque rendu est un nouveau fichier `Realify_<date>_<heure>_seed<n>.png`, jamais écrasé ni supprimé (« Recommencer de zéro » ne touche pas au dossier de sortie). Le prompt et les réglages sont enregistrés dans le PNG : visibles dans l'Explorateur Windows (Propriétés > Détails : **Titre**, **Commentaires** = prompt + réglages, **Mots clés** = modèle, moment, météo, mer, eau), et dans les champs `parameters` / `Description` lus par ComfyUI, A1111 ou exiftool.
* Seule l'image finale est gardée, dans le dossier choisi (par défaut `Images\Realify`) : `Realify_<date>_seed<n>.png`. La capture de la vue est temporaire et supprimée après le rendu.

## Traduction

L'interface suit la langue choisie dans les paramètres du RTE (`ILocalization`), comme les fenêtres Battlehub :

* tables au format RTE dans le package : `Runtime/Resources/Realify.StringResources.fr-FR.xml` et `.en-US.xml`, clés `ID_Realify_…` (menu Fenêtre et en-tête : `ID_Realify_WM_Header`) ;
* chargées par `RealifyLocalization` au chargement de la scène et rechargées à chaque changement de langue ; le panneau se reconstruit alors (après le rendu ou l'installation en cours) ;
* les messages du serveur Python (progression, étapes, erreurs) portent un identifiant (`ID_Realify_Py_…`) traduit côté Unity ; sans table, le texte français d'origine reste affiché ;
* les métadonnées du PNG (description, mots clés) sont écrites dans la langue active ; le prompt envoyé au modèle reste en anglais ;
* pour ajouter une langue : copier une table, la renommer avec le code de la langue (`de-DE`…) et la traduire, en gardant les `{0}`, `{1}`.

## Fichiers

| Assembly | Rôle |
|---|---|
| `Doris.Realify` | Réglages, installation, serveur Python, capture de la vue |
| `Doris.Realify.RTE` | Fenêtre Battlehub construite par code |
| `Doris.Realify.Editor` | Symbole `DORIS_BATTLEHUB` selon la présence de Battlehub |

Le script Python est embarqué comme TextAsset (`Resources/DorisRealify/realify_server.py.txt`) et réécrit dans le dossier d'installation à chaque démarrage.
