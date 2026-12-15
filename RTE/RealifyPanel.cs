using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Battlehub.RTCommon;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Doris.Realify.RealifyText;

namespace Doris.Realify.RTE
{
    public class RealifyPanel : MonoBehaviour
    {
        static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(10);

        RealifySettings _s;
        IRTE _rte;
        Button _installButton;
        Button _restart;
        float _restartArmedUntil;
        Button _release;
        RuntimeWindow _lastSceneWindow;
        RealifyInstaller _installer;
        RealifyServer _server;
        CancellationTokenSource _cts;
        bool _installed;
        RealifyModelsView _models;
        TMP_Text _dofNote;
        GameObject _focusGroup;
        bool _generating;
        string _lastOutput;
        Texture2D _beforeTex;
        Texture2D _afterTex;
        bool _rebuildPending;

        TMP_Text _envStatus;
        TMP_Text _envDevice;
        TMP_Text _envDetail;
        GameObject _installIdle;
        GameObject _installRun;
        TMP_Text _installStep;
        TMP_Text _installPercent;
        TMP_Text _installDetail;
        RectTransform _installFill;

        GameObject _main;
        TMP_Text _viewLabel;
        RawImage _before;
        AspectRatioFitter _beforeFit;
        TMP_Text _beforeEmpty;
        RawImage _after;
        AspectRatioFitter _afterFit;
        TMP_Text _afterEmpty;
        TMP_InputField _prompt;
        TMP_Text _outputLabel;
        Button _generateButton;
        GameObject _advancedGroup;
        TMP_InputField _seed;
        TMP_InputField _folder;
        GameObject _runIdle;
        GameObject _runBusy;
        TMP_Text _runStatus;
        TMP_Text _runPercent;
        RectTransform _runFill;
        TMP_Text _runElapsed;
        TMP_Text _runRemaining;
        TMP_Text _runHint;
        TMP_Text _batchNote;
        Button _stopAfterButton;
        Toggle _randomToggle;
        HorizontalLayoutGroup _thumbRow;
        readonly List<(Image frame, Texture2D tex, string path, int seed)> _thumbs = new List<(Image, Texture2D, string, int)>();
        int _batchIndex;
        int _batchCount = 1;
        bool _stopAfter;
        DateTime _batchStarted;
        float _batchWall;
        int _lastThumbClick = -1;
        float _lastThumbTime;
        int _thumbOpen;
        TMP_Text _thumbHint;
        readonly List<Image> _stepDots = new List<Image>();
        readonly List<TMP_Text> _stepLabels = new List<TMP_Text>();
        readonly List<RealifyPhase> _phaseBuffer = new List<RealifyPhase>();
        RealifyTimeline _timeline;
        float _nextRunRefresh;
        GameObject _resultGroup;
        TMP_Text _resultText;
        Button _openImage;

        void Awake()
        {
            _s = RealifySettings.Load();
            RealifyEnvironment.TryDelete(RealifyEnvironment.CaptureFolder);
            _rte = IOC.Resolve<IRTE>();
            _installer = RealifyEnvironment.Installer;
            _server = RealifyServer.Instance;
            RealifyLocalization.Attach();
            RealifyText.Changed += OnLocaleChanged;
            Build();
        }

        void OnLocaleChanged() => _rebuildPending = true;

        void Rebuild()
        {
            _rebuildPending = false;
            _models?.Dispose();
            _models = null;
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }
            _stepDots.Clear();
            _stepLabels.Clear();
            Build();
            Show(_before, _beforeFit, _beforeEmpty, _beforeTex);
            Show(_after, _afterFit, _afterEmpty, _afterTex);
        }

        void OnEnable()
        {
            if (_envStatus == null)
                return;
            RefreshEnvironment();
        }

        void OnDestroy()
        {
            RealifyText.Changed -= OnLocaleChanged;
            _models?.Dispose();
            _cts?.Cancel();
            _server.Stop();
            _s?.Save();
            if (_beforeTex != null)
                Destroy(_beforeTex);
            if (_afterTex != null)
                Destroy(_afterTex);
            ClearThumbs();
        }

        void Update()
        {
            var active = _rte?.ActiveWindow;
            if (active != null && active.WindowType == RuntimeWindowType.Scene)
                _lastSceneWindow = active;
            if (_rebuildPending && !_generating && !_installer.IsBusy)
                Rebuild();
            _models?.Tick();

            if (_installer.IsBusy)
            {
                float p = _installer.Progress;
                _installFill.anchorMax = new Vector2(p, 1f);
                Set(_installPercent, $"{Mathf.RoundToInt(p * 100f)} %");
                Set(_installStep, $"{_installer.StepIndex}/{RealifyInstaller.TotalSteps} · {_installer.Step} · {Elapsed(_installer.StepStarted)}");
                Set(_installDetail, _installer.Detail);
            }
            else if (_installRun.activeSelf)
            {
                RefreshEnvironment();
            }

            if (_generating && _timeline != null)
            {
                _phaseBuffer.Clear();
                _server.DrainPhases(_phaseBuffer);
                foreach (var ph in _phaseBuffer)
                    _timeline.Enter(ph.key, ph.at, ph.value, ph.text);
                if (_phaseBuffer.Count > 0 || Time.unscaledTime >= _nextRunRefresh)
                {
                    _nextRunRefresh = Time.unscaledTime + 0.25f;
                    RefreshRun();
                }
            }

            if (_restartArmedUntil > 0f && Time.unscaledTime > _restartArmedUntil)
                DisarmRestart();

            if (_main.activeSelf && Time.frameCount % 15 == 0)
            {
                var cam = SceneCamera();
                if (cam != null)
                {
                    var size = ViewCapture.Size(cam);
                    var target = _s.OutputSize(size);
                    var waterState = RealifyWater.Detect(cam);
                    if (waterState != _s.water)
                    {
                        _s.water = waterState;
                        OptionsChanged();
                    }
                    var waterText = waterState == RealifyWaterState.Underwater
                        ? " · <color=#7FB8E6>" + T("View_Underwater", "sous l'eau : couleurs et visibilité de la vue conservées, rien d'ajouté") + "</color>"
                        : waterState == RealifyWaterState.Surface ? " · <color=#7FB8E6>" + T("View_Surface", "à la surface : ligne de flottaison conservée") + "</color>" : "";
                    Set(_viewLabel, F("View_Active", "Vue Scene active · {0} × {1} · caméra propre, sans gizmos", size.x, size.y) + waterText);
                    Set(_outputLabel, F("View_Output", "Image finale : {0} × {1} px, même cadrage que la vue", target.x, target.y));
                }
                else
                {
                    Set(_viewLabel, T("View_None", "Aucune vue Scene ouverte"));
                }
                if (_installed)
                    Set(_envDevice, _server.IsReady ? _server.Device : "");
                if (!_generating)
                    _server.StopIfIdle(IdleLimit);
                if (_release.gameObject.activeSelf != (_server.IsRunning && !_generating))
                    _release.gameObject.SetActive(_server.IsRunning && !_generating);
            }
        }

        void ReleaseMemory()
        {
            if (_generating)
                return;
            _server.Stop();
            _envDevice.text = "";
            ShowResult(T("Result_Released", "Modèle déchargé : mémoire libérée."), UiKit.Muted, _lastOutput != null);
        }

        static void Set(TMP_Text t, string value)
        {
            value ??= "";
            if (t.text != value)
                t.text = value;
        }

        void Build()
        {
            var root = (RectTransform)transform;
            UiKit.Stretch(root);
            var bgRt = UiKit.Create("Background", root);
            UiKit.Stretch(bgRt);
            bgRt.gameObject.AddComponent<Image>().color = UiKit.Background;

            var viewport = UiKit.Create("Viewport", root);
            UiKit.Stretch(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = UiKit.Column(viewport, "Content", 0, 0f);
            var contentRt = (RectTransform)content.transform;
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.offsetMin = Vector2.zero;
            contentRt.offsetMax = Vector2.zero;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            if (!TryGetComponent<ScrollRect>(out var scroll))
                scroll = gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = contentRt;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 25f;
            var c = content.transform;

            var env = Section(c);
            var envRow = UiKit.Row(env, "EnvStatus", 8f, 18f);
            _envStatus = UiKit.Label(envRow.transform, "", UiKit.SmallFont);
            _envStatus.textWrappingMode = TextWrappingModes.NoWrap;
            UiKit.Layout(_envStatus, -1f, 1f);
            _envDevice = UiKit.Label(envRow.transform, "", UiKit.SmallFont, UiKit.Muted, TextAlignmentOptions.MidlineRight);
            _envDevice.textWrappingMode = TextWrappingModes.NoWrap;
            UiKit.Layout(_envDevice, -1f, 0f, 150f);
            _release = UiKit.Button(envRow.transform, T("Btn_Release", "Libérer la mémoire"), ReleaseMemory, UiKit.Control, 18f);
            _release.GetComponentInChildren<TMP_Text>().fontSize = UiKit.SmallFont;
            UiKit.Layout(_release, -1f, 0f, 120f);
            _release.gameObject.SetActive(false);
            _envDetail = UiKit.Label(env, "", UiKit.SmallFont, UiKit.Muted);
            UiKit.Layout(_envDetail, 32f);

            _installIdle = UiKit.Column(env, "InstallIdle", 0, 0f).gameObject;
            _installButton = UiKit.Button(_installIdle.transform, T("Btn_Install", "Installer le modèle"), Install, UiKit.Accent, 30f);
            _restart = UiKit.Button(env, T("Btn_Restart", "Recommencer de zéro"), Restart, UiKit.Control, 24f);

            _installRun = UiKit.Column(env, "InstallRunning", 0, 6f).gameObject;
            var installRow = UiKit.Row(_installRun.transform, "Step", 8f, 18f);
            _installStep = UiKit.Label(installRow.transform, "", UiKit.SmallFont);
            _installStep.textWrappingMode = TextWrappingModes.NoWrap;
            UiKit.Layout(_installStep, -1f, 1f);
            _installPercent = UiKit.Label(installRow.transform, "0 %", UiKit.SmallFont, UiKit.TextColor, TextAlignmentOptions.MidlineRight);
            UiKit.Layout(_installPercent, -1f, 0f, 44f);
            UiKit.ProgressBar(_installRun.transform, out _installFill);
            _installDetail = UiKit.Label(_installRun.transform, "", UiKit.SmallFont, UiKit.Muted);
            _installDetail.textWrappingMode = TextWrappingModes.NoWrap;
            UiKit.Layout(_installDetail, 16f);
            UiKit.Button(_installRun.transform, T("Btn_Cancel", "Annuler"), () => _installer.Cancel(), UiKit.Control, 26f);

            _main = UiKit.Column(c, "Main", 0, 0f).gameObject;
            var m = _main.transform;

            var view = Section(m);
            _viewLabel = UiKit.Label(view, "", UiKit.SmallFont, UiKit.Muted);
            UiKit.Layout(_viewLabel, 30f);
            var previews = UiKit.Row(view, "Previews", 6f, 140f);
            previews.childForceExpandWidth = true;
            Preview(previews.transform, T("Preview_Before", "Avant"), out _before, out _beforeFit, out _beforeEmpty, null);
            Preview(previews.transform, T("Preview_After", "Après"), out _after, out _afterFit, out _afterEmpty, () => OpenPath(_lastOutput));

            var simple = Section(m);
            Choice(simple, T("Opt_Time", "Moment de la journée"), RealifySettings.TimeLabels, _s.timeOfDay, i => { _s.timeOfDay = i; OptionsChanged(); }, 3);
            Choice(simple, T("Opt_Weather", "Météo"), RealifySettings.WeatherLabels, _s.weather, i => { _s.weather = i; OptionsChanged(); }, 3);
            Choice(simple, T("Opt_Sea", "Mer"), RealifySettings.SeaLabels, _s.sea, i => { _s.sea = i; OptionsChanged(); }, 0);
            UiKit.Separator(simple);
            Choice(simple, T("Opt_Look", "Rendu"), RealifySettings.LookLabels, _s.look, i => { _s.look = i; OptionsChanged(); }, 0);
            Choice(simple, T("Opt_Lens", "Objectif (caractère optique, le cadrage reste celui de la vue)"), RealifySettings.LensLabels, _s.lens, i => { _s.lens = i; OptionsChanged(); }, 0);
            Choice(simple, T("Opt_Dof", "Profondeur de champ"), RealifySettings.DofLabels, _s.dof, i => { _s.dof = i; OptionsChanged(); }, 0);
            _dofNote = UiKit.Label(simple, T("Note_DofCapped", "Fidélité stricte : la profondeur de champ est limitée à « Légère » pour ne pas flouter d'objets."), UiKit.SmallFont, UiKit.Muted);
            UiKit.Layout(_dofNote, 16f);
            _focusGroup = UiKit.Column(simple, "Focus", 0, 6f).gameObject;
            Choice(_focusGroup.transform, T("Opt_Focus", "Mise au point"), RealifySettings.FocusLabels, _s.focus, i => { _s.focus = i; OptionsChanged(); }, 0);
            UiKit.Separator(simple);
            var fovLabel = UiKit.Label(simple, T("Opt_Fov", "Champ de vision (FOV)"), UiKit.SmallFont, UiKit.Muted);
            UiKit.Layout(fovLabel, 16f);
            var fovRow = UiKit.Row(simple, "Fov", 8f);
            var fovValue = UiKit.Label(fovRow.transform, "", UiKit.SmallFont, UiKit.TextColor, TextAlignmentOptions.MidlineRight);
            Slider fovSlider = null;
            var fovToggle = UiKit.Toggle(fovRow.transform, T("Fov_FromView", "Comme la vue"), _s.fovFromView, v =>
            {
                _s.fovFromView = v;
                fovSlider.interactable = !v;
                fovValue.text = v ? "" : $"{_s.fov}°";
                OptionsChanged();
            });
            UiKit.Layout(fovToggle, -1f, 0f, 110f);
            fovSlider = UiKit.Slider(fovRow.transform, RealifySettings.MinFov, RealifySettings.MaxFov, _s.fov, v =>
            {
                _s.fov = Mathf.RoundToInt(v);
                fovValue.text = _s.fovFromView ? "" : $"{_s.fov}°";
            });
            fovSlider.interactable = !_s.fovFromView;
            fovValue.transform.SetAsLastSibling();
            fovValue.text = _s.fovFromView ? "" : $"{_s.fov}°";
            UiKit.Layout(fovValue, -1f, 0f, 36f);
            var fovNote = UiKit.Label(simple, T("Fov_Note", "Appliqué à la caméra de capture seulement : la vue Scene ne bouge pas."), UiKit.SmallFont, UiKit.Muted);
            UiKit.Layout(fovNote, 16f);
            Choice(simple, T("Opt_Chroma", "Aberration chromatique"), RealifySettings.ChromaLabels, _s.chroma, i => { _s.chroma = i; OptionsChanged(); }, 0);
            Choice(simple, T("Opt_LensFx", "Effet d'objectif"), RealifySettings.LensFxLabels, _s.lensFx, i => { _s.lensFx = i; OptionsChanged(); }, 0);
            Choice(simple, T("Opt_Halo", "Halo sur les hautes lumières"), RealifySettings.HaloLabels, _s.halo, i => { _s.halo = i; OptionsChanged(); }, 0);
            OptionsChanged();
            Choice(simple, T("Opt_Output", "Taille de sortie"), RealifySettings.OutputLabels, _s.output, i => { _s.output = i; OptionsChanged(); }, 0);
            _outputLabel = UiKit.Label(simple, "", UiKit.SmallFont, UiKit.Muted);
            UiKit.Layout(_outputLabel, 16f);

            var hints = Section(m);
            var detailsHeader = UiKit.Row(hints, "DetailsHeader", 8f, 18f);
            var detailsLabel = UiKit.Label(detailsHeader.transform, T("Details_Label", "Indications (facultatif)"), UiKit.SmallFont, UiKit.Muted);
            UiKit.Layout(detailsLabel, -1f, 1f);
            GameObject helpBox = null;
            var help = UiKit.Button(detailsHeader.transform, "?", () => helpBox.SetActive(!helpBox.activeSelf), UiKit.Accent, 18f);
            help.GetComponentInChildren<TMP_Text>().fontSize = UiKit.SmallFont;
            UiKit.Layout(help, -1f, 0f, 22f);
            TMP_InputField details = null;
            details = MultiLine(hints, _s.details, v => _s.details = v.Trim(), T("Details_Placeholder", "ex. : la coque est bleu marine, la lumière à droite est un projecteur orange"));
            UiKit.Layout(details, 58f);
            var box = UiKit.Column(hints, "DetailsHelp", 8, 3f);
            box.gameObject.AddComponent<Image>().color = UiKit.Control;
            helpBox = box.gameObject;
            var boxTitle = UiKit.Label(box.transform, T("Help_Title", "Exemples d'indications (cliquez pour ajouter)"), UiKit.SmallFont, UiKit.TextColor);
            UiKit.Layout(boxTitle, 18f);
            foreach (var (label, example) in new[]
            {
                (T("Help_Text", "Changer un texte"), "Replace the text \"NORMAND INSTALLER\" on the hull with \"DORIS MARINE SEB\"."),
                (T("Help_Color", "Changer une couleur"), "Paint the hull dark navy blue."),
                (T("Help_Light", "Préciser une lumière"), "The light on the right is an orange sodium floodlight."),
                (T("Help_Material", "Préciser un matériau"), "The deck is weathered teak wood."),
                (T("Help_Add", "Ajouter un détail"), "A few seagulls in the sky."),
            })
            {
                var caption = UiKit.Label(box.transform, label, UiKit.SmallFont, UiKit.Muted);
                UiKit.Layout(caption, 15f);
                var text = example;
                var item = UiKit.Button(box.transform, text, () =>
                {
                    var current = details.text.Trim();
                    _s.details = current.Length == 0 ? text : current + "\n" + text;
                    details.SetTextWithoutNotify(_s.details);
                }, UiKit.ControlDark, 32f);
                var itemLabel = item.GetComponentInChildren<TMP_Text>();
                itemLabel.fontSize = UiKit.SmallFont;
                itemLabel.alignment = TextAlignmentOptions.MidlineLeft;
                itemLabel.textWrappingMode = TextWrappingModes.Normal;
                itemLabel.margin = new Vector4(6f, 0f, 6f, 0f);
            }
            var rules = UiKit.Label(box.transform, T("Help_Rules", "• Une phrase par changement, en anglais de préférence.\n• Texte exact entre guillemets.\n• Importance « Forte » pour un changement.\n• Déplacer ou supprimer un objet : non pris en charge, faites-le dans la scène."), UiKit.SmallFont, UiKit.Muted);
            rules.textWrappingMode = TextWrappingModes.Normal;
            rules.alignment = TextAlignmentOptions.TopLeft;
            UiKit.Layout(rules, 76f);
            helpBox.SetActive(false);
            Choice(hints, T("Details_Weight", "Importance"), RealifySettings.DetailsWeightLabels, _s.detailsWeight, i => _s.detailsWeight = i, 0);
            var detailsHint = UiKit.Label(hints, T("Details_Hint", "En anglais, FLUX suit mieux les indications. Mettez le texte exact entre guillemets."), UiKit.SmallFont, UiKit.Muted);
            detailsHint.textWrappingMode = TextWrappingModes.Normal;
            UiKit.Layout(detailsHint, 30f);

            var options = Section(m);
            var seedRow = UiKit.Row(options, "Seed", 8f);
            var seedLabel = UiKit.Label(seedRow.transform, T("Opt_Seed", "Seed"));
            UiKit.Layout(seedLabel, -1f, 0f, 78f);
            _seed = UiKit.Input(seedRow.transform, _s.seed.ToString(), "0", v =>
            {
                if (int.TryParse(v, out var n))
                    _s.seed = Mathf.Clamp(n, 0, 999999);
                _seed.SetTextWithoutNotify(_s.seed.ToString());
            });
            _seed.contentType = TMP_InputField.ContentType.IntegerNumber;
            _seed.characterLimit = 6;
            UiKit.Layout(_seed, -1f, 0f, 80f);
            var random = UiKit.Toggle(seedRow.transform, T("Opt_Random", "Aléatoire"), _s.randomSeed, v => _s.randomSeed = v);
            _randomToggle = random;
            UiKit.Layout(random, -1f, 1f);

            UiKit.Toggle(options, T("Opt_OpenWhenDone", "Ouvrir l'image à la fin"), _s.openWhenDone, v => _s.openWhenDone = v);
            UiKit.Toggle(options, T("Opt_Advanced", "Mode avancé"), _s.advanced, v =>
            {
                _s.advanced = v;
                _advancedGroup.SetActive(v);
                if (v)
                    _models?.EnsureCatalog();
                OptionsChanged();
                RefreshModels();
            });

            _advancedGroup = Section(m).gameObject;
            var adv = _advancedGroup.transform;
            _models = new RealifyModelsView(adv, _s,
                () => _generating || _installer.IsBusy || _server.IsBusy,
                model =>
                {
                    _server.Stop();
                    StartInstall(false, model);
                },
                model =>
                {
                    if (_server.IsLoaded(model))
                        _server.Stop();
                },
                () =>
                {
                    RefreshEnvironment();
                    OptionsChanged();
                    RefreshModels();
                });
            Choice(adv, T("Opt_Fidelity", "Fidélité à la vue"), RealifySettings.FidelityLabels, _s.fidelity, i => { _s.fidelity = i; OptionsChanged(); }, 0);
            Choice(adv, T("Opt_Upscale", "Agrandissement"), RealifySettings.UpscaleLabels, _s.upscale, i => _s.upscale = i, 0);
            var promptHeader = UiKit.Row(adv, "PromptHeader", 8f, 18f);
            var promptLabel = UiKit.Label(promptHeader.transform, T("Prompt_Label", "Prompt généré (modifiable)"), UiKit.SmallFont, UiKit.Muted);
            UiKit.Layout(promptLabel, -1f, 1f);
            var reset = UiKit.Button(promptHeader.transform, T("Btn_Reset", "Réinitialiser"), ResetPrompt, UiKit.Control, 18f);
            reset.GetComponentInChildren<TMP_Text>().fontSize = UiKit.SmallFont;
            UiKit.Layout(reset, -1f, 0f, 90f);
            _prompt = MultiLine(adv, _s.HasPromptOverride ? _s.promptOverride : _s.AutoPrompt, v =>
            {
                _s.promptOverride = string.IsNullOrWhiteSpace(v) || v.Trim() == _s.AutoPrompt ? "" : v.Trim();
                if (_s.promptOverride.Length == 0)
                    _prompt.SetTextWithoutNotify(_s.AutoPrompt);
            });
            UiKit.Layout(_prompt, 120f);
            _folder = UiKit.Input(FieldRow(adv, T("Opt_Folder", "Dossier")), _s.outputFolder, _s.ResolvedOutputFolder, v => _s.outputFolder = v.Trim());
            _advancedGroup.SetActive(_s.advanced);
            if (_s.advanced)
                _models.EnsureCatalog();

            var run = Section(m, false);
            _runIdle = UiKit.Column(run, "Idle", 0, 6f).gameObject;
            Choice(_runIdle.transform, T("Opt_Batch", "Nombre d'images"), Array.ConvertAll(RealifySettings.BatchCounts, c => c.ToString()), _s.batch, i =>
            {
                _s.batch = i;
                _batchNote.gameObject.SetActive(i > 0);
                RefreshModels();
            }, 0);
            _batchNote = UiKit.Label(_runIdle.transform, T("Batch_Note", "Une seule capture de la vue, un seed différent par image."), UiKit.SmallFont, UiKit.Muted);
            UiKit.Layout(_batchNote, 16f);
            _batchNote.gameObject.SetActive(_s.batch > 0);
            _generateButton = UiKit.Button(_runIdle.transform, T("Btn_Generate", "Générer"), Generate, UiKit.Accent, 30f);

            _runBusy = UiKit.Column(run, "Running", 0, 6f).gameObject;
            var runRow = UiKit.Row(_runBusy.transform, "ProgressRow", 8f, 18f);
            _runStatus = UiKit.Label(runRow.transform, "", UiKit.FontSize);
            _runStatus.fontStyle = FontStyles.Bold;
            _runStatus.textWrappingMode = TextWrappingModes.NoWrap;
            UiKit.Layout(_runStatus, -1f, 1f);
            _runPercent = UiKit.Label(runRow.transform, "0 %", UiKit.FontSize, UiKit.TextColor, TextAlignmentOptions.MidlineRight);
            UiKit.Layout(_runPercent, -1f, 0f, 44f);
            UiKit.ProgressBar(_runBusy.transform, out _runFill);
            var timeRow = UiKit.Row(_runBusy.transform, "TimeRow", 8f, 16f);
            _runElapsed = UiKit.Label(timeRow.transform, "", UiKit.SmallFont, UiKit.Muted);
            UiKit.Layout(_runElapsed, -1f, 1f);
            _runRemaining = UiKit.Label(timeRow.transform, "", UiKit.SmallFont, UiKit.Muted, TextAlignmentOptions.MidlineRight);
            UiKit.Layout(_runRemaining, -1f, 1f);
            UiKit.Separator(_runBusy.transform);
            var stepList = UiKit.Column(_runBusy.transform, "Steps", 0, 2f);
            for (int i = 0; i < 8; i++)
            {
                var stepRow = UiKit.Row(stepList.transform, "Step", 6f, 17f);
                var dotSlot = UiKit.Create("DotSlot", stepRow.transform);
                UiKit.Layout(dotSlot, -1f, 0f, 10f);
                var dot = UiKit.Create("Dot", dotSlot);
                dot.anchorMin = dot.anchorMax = new Vector2(0.5f, 0.5f);
                dot.sizeDelta = new Vector2(8f, 8f);
                var dotImg = dot.gameObject.AddComponent<Image>();
                dotImg.raycastTarget = false;
                _stepDots.Add(dotImg);
                var stepLabel = UiKit.Label(stepRow.transform, "", UiKit.SmallFont);
                stepLabel.textWrappingMode = TextWrappingModes.NoWrap;
                UiKit.Layout(stepLabel, -1f, 1f);
                _stepLabels.Add(stepLabel);
            }
            _runHint = UiKit.Label(_runBusy.transform, "", UiKit.SmallFont, UiKit.Muted);
            var cancelRow = UiKit.Row(_runBusy.transform, "CancelRow", 6f, 26f);
            cancelRow.childForceExpandWidth = true;
            _stopAfterButton = UiKit.Button(cancelRow.transform, T("Btn_StopAfter", "Arrêter après celle-ci"), () =>
            {
                _stopAfter = true;
                _stopAfterButton.interactable = false;
                UiKit.SetButtonText(_stopAfterButton, T("Btn_StopAfterSet", "Arrêt après cette image"));
            }, UiKit.Control, 26f);
            UiKit.Layout(_stopAfterButton, -1f, 1f);
            var cancel = UiKit.Button(cancelRow.transform, T("Btn_Cancel", "Annuler"), () => _cts?.Cancel(), UiKit.Control, 26f);
            UiKit.Layout(cancel, -1f, 1f);
            _runBusy.SetActive(false);

            _resultGroup = UiKit.Column(run, "Result", 0, 6f).gameObject;
            _thumbRow = UiKit.Row(_resultGroup.transform, "Thumbs", 5f, 60f);
            _thumbRow.childForceExpandWidth = true;
            _thumbRow.gameObject.SetActive(false);
            _thumbHint = UiKit.Label(_resultGroup.transform, T("Thumb_Hint", "Clic : afficher l'image, clic sur la vignette sélectionnée : l'ouvrir. Double-clic : reprendre son seed."), UiKit.SmallFont, UiKit.Muted);
            _thumbHint.textWrappingMode = TextWrappingModes.Normal;
            UiKit.Layout(_thumbHint, 30f);
            _thumbHint.gameObject.SetActive(false);
            _resultText = UiKit.Label(_resultGroup.transform, "", UiKit.SmallFont);
            UiKit.Layout(_resultText, 32f);
            var buttons = UiKit.Row(_resultGroup.transform, "ResultButtons", 6f, 24f);
            buttons.childForceExpandWidth = true;
            _openImage = UiKit.Button(buttons.transform, T("Btn_OpenImage", "Ouvrir l'image"), () => OpenPath(_lastOutput), UiKit.Control);
            UiKit.Layout(_openImage, -1f, 1f);
            var openFolder = UiKit.Button(buttons.transform, T("Btn_OpenFolder", "Ouvrir le dossier"), () => OpenPath(_lastOutput != null ? Path.GetDirectoryName(_lastOutput) : _s.ResolvedOutputFolder), UiKit.Control);
            UiKit.Layout(openFolder, -1f, 1f);
            _resultGroup.SetActive(false);

            RefreshEnvironment();
        }

        static Transform Section(Transform parent, bool separator = true)
        {
            var col = UiKit.Column(parent, "Section", 10, 6f);
            if (separator)
                UiKit.Separator(parent);
            return col.transform;
        }

        static Transform FieldRow(Transform parent, string label)
        {
            var row = UiKit.Row(parent, label, 8f);
            var l = UiKit.Label(row.transform, label);
            UiKit.Layout(l, -1f, 0f, 78f);
            var holder = UiKit.Create("Field", row.transform);
            var v = holder.gameObject.AddComponent<VerticalLayoutGroup>();
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = true;
            UiKit.Layout(v, -1f, 1f);
            return holder;
        }

        static void Preview(Transform parent, string label, out RawImage raw, out AspectRatioFitter fit, out TMP_Text empty, UnityEngine.Events.UnityAction onClick)
        {
            var holder = UiKit.Create(label, parent);
            var bg = holder.gameObject.AddComponent<Image>();
            bg.color = UiKit.ControlDark;
            UiKit.Layout(bg, -1f, 1f);
            if (onClick != null)
                holder.gameObject.AddComponent<Button>().onClick.AddListener(onClick);
            empty = UiKit.Label(holder, label, UiKit.SmallFont, UiKit.Muted, TextAlignmentOptions.Center);
            UiKit.Stretch(empty.rectTransform);
            var imageRt = UiKit.Create("Image", holder);
            raw = imageRt.gameObject.AddComponent<RawImage>();
            raw.raycastTarget = false;
            raw.enabled = false;
            fit = imageRt.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        }

        static TMP_InputField MultiLine(Transform parent, string value, UnityEngine.Events.UnityAction<string> onEndEdit, string placeholder = "")
        {
            var field = UiKit.Input(parent, value, placeholder, onEndEdit);
            field.lineType = TMP_InputField.LineType.MultiLineNewline;
            foreach (var t in field.GetComponentsInChildren<TMP_Text>(true))
            {
                t.textWrappingMode = TextWrappingModes.Normal;
                t.alignment = TextAlignmentOptions.TopLeft;
            }
            UiKit.Layout(field, 84f);
            return field;
        }

        static void Show(RawImage raw, AspectRatioFitter fit, TMP_Text empty, Texture2D tex)
        {
            raw.texture = tex;
            raw.enabled = tex != null;
            empty.enabled = tex == null;
            if (tex != null)
                fit.aspectRatio = (float)tex.width / tex.height;
        }

        void ResetPrompt()
        {
            _s.promptOverride = "";
            _prompt.SetTextWithoutNotify(_s.AutoPrompt);
            _s.Save();
        }

        void OptionsChanged()
        {
            var effectiveFidelity = _s.advanced ? _s.fidelity : 2;
            if (_focusGroup != null)
                _focusGroup.SetActive(_s.dof > 0);
            if (_dofNote != null)
                _dofNote.gameObject.SetActive(_s.dof >= 2 && effectiveFidelity >= 2);
            if (!_s.HasPromptOverride && _prompt != null)
                _prompt.SetTextWithoutNotify(_s.AutoPrompt);
        }

        void RefreshModels()
        {
            var m = _s.advanced ? RealifyModels.Get(_s.model) : RealifyModels.Flux;
            bool installed = m.BuiltIn ? _installed : m.Installed && RealifyEnvironment.HasPackages;
            if (_generateButton != null)
            {
                int count = RealifySettings.BatchCounts[_s.batch];
                UiKit.SetButtonText(_generateButton, !installed ? F("Btn_Download", "Télécharger {0} ({1})", m.Label, m.SizeLabel)
                    : count > 1 ? F("Btn_GenerateMany", "Générer {0} images", count) : T("Btn_Generate", "Générer"));
            }
        }

        static void Choice(Transform parent, string label, IList<string> options, int selected, Action<int> onChange, int perRow)
        {
            var l = UiKit.Label(parent, label, UiKit.SmallFont, UiKit.Muted);
            UiKit.Layout(l, 16f);
            new Segmented(parent, options, selected, onChange, perRow);
        }

        void RefreshEnvironment()
        {
            _installed = !_installer.IsBusy && RealifyEnvironment.IsInstalled;
            bool partial = !_installer.IsBusy && RealifyEnvironment.HasPartialInstall;
            _installRun.SetActive(_installer.IsBusy);
            _installIdle.SetActive(!_installer.IsBusy && !_installed);
            _main.SetActive(_installed);

            if (_installer.IsBusy)
            {
                _envStatus.text = T("Env_Installing", "Installation en cours");
                _envStatus.color = UiKit.TextColor;
            }
            else if (_installed)
            {
                _envStatus.text = F("Env_Installed", "{0} installé", RealifyEnvironment.ModelLabel);
                _envStatus.color = UiKit.Success;
            }
            else if (!string.IsNullOrEmpty(_installer.Error))
            {
                _envStatus.text = T("Env_Failed", "Échec de l'installation (détails dans la console)");
                _envStatus.color = UiKit.Error;
            }
            else
            {
                _envStatus.text = _installer.Cancelled ? T("Env_Cancelled", "Installation interrompue") : partial ? T("Env_Partial", "Installation incomplète") : T("Env_NotInstalled", "Modèle non installé");
                _envStatus.color = UiKit.Error;
            }
            UiKit.SetButtonText(_installButton, partial ? T("Btn_Resume", "Reprendre l'installation") : T("Btn_Install", "Installer le modèle"));
            _restart.gameObject.SetActive(!_installer.IsBusy && !_generating && (partial || _installed));
            DisarmRestart();

            _envDevice.text = _installed && _server.IsReady ? _server.Device : "";
            if (!string.IsNullOrEmpty(_installer.Error) && !_installed)
                _envDetail.text = _installer.Error;
            else if (_installed)
                _envDetail.text = string.IsNullOrEmpty(_installer.Warning)
                    ? F("Env_Folder", "Dossier : {0}", RealifyEnvironment.Root)
                    : _installer.Warning;
            else
                _envDetail.text = F("Env_Summary", "Python {0}, PyTorch CUDA, {1} · {2}", RealifyEnvironment.PythonVersion, RealifyEnvironment.ModelLabel, RealifyEnvironment.ApproxSize) + "\n" + F("Env_Folder", "Dossier : {0}", RealifyEnvironment.Root);
            RefreshModels();
        }

        void Install() => StartInstall(false);

        void Restart()
        {
            if (_installer.IsBusy || _generating)
                return;
            if (Time.unscaledTime > _restartArmedUntil)
            {
                _restartArmedUntil = Time.unscaledTime + 5f;
                UiKit.SetButtonText(_restart, T("Btn_RestartConfirm", "Confirmer : tout supprimer et retélécharger"));
                ((Image)_restart.targetGraphic).color = UiKit.Error * 0.75f;
                return;
            }
            DisarmRestart();
            _server.Stop();
            StartInstall(true);
        }

        void DisarmRestart()
        {
            _restartArmedUntil = 0f;
            UiKit.SetButtonText(_restart, T("Btn_Restart", "Recommencer de zéro"));
            ((Image)_restart.targetGraphic).color = UiKit.Control;
        }

        async void StartInstall(bool fromScratch, RealifyModel model = null)
        {
            if (_installer.IsBusy)
                return;
            var task = _installer.InstallAsync(fromScratch, model);
            RefreshEnvironment();
            await task;
            if (this == null)
                return;
            RefreshEnvironment();
            RefreshModels();
            _models?.Refresh();
        }

        Camera SceneCamera()
        {
            var window = _lastSceneWindow != null ? _lastSceneWindow : _rte?.GetWindow(RuntimeWindowType.Scene);
            if (window != null && window.Camera != null)
                return window.Camera;
            return null;
        }

        int ExcludedLayers()
        {
            int mask = 1 << 5;
            if (_rte == null)
                return mask;
            var l = _rte.CameraLayerSettings;
            for (int i = 0; i < Mathf.Max(1, l.MaxGraphicsLayers); i++)
                mask |= Bit(l.RuntimeGraphicsLayer + i);
            mask |= Bit(l.UIBackgroundLayer) | Bit(l.ExtraLayer) | Bit(l.ExtraLayer2) | Bit(l.ResourcePreviewLayer);
            return mask;
        }

        static int Bit(int layer) => layer > 0 && layer < 32 ? 1 << layer : 0;

        async void Generate()
        {
            if (_generating || _server.IsBusy || _installer.IsBusy)
                return;
            var model = _s.advanced ? RealifyModels.Get(_s.model) : RealifyModels.Flux;
            _s.water = RealifyWater.Detect(SceneCamera());
            if (!model.Installed)
            {
                _server.Stop();
                StartInstall(false, model);
                return;
            }
            var prompt = _s.RunPrompt;
            _s.outputFolder = _folder.text.Trim();
            if (int.TryParse(_seed.text, out var typed))
                _s.seed = Mathf.Clamp(typed, 0, 999999);
            if (_s.randomSeed)
            {
                _s.seed = UnityEngine.Random.Range(0, 1000000);
                _seed.SetTextWithoutNotify(_s.seed.ToString());
            }
            _s.Save();

            var cam = SceneCamera();
            if (cam == null)
            {
                ShowResult(T("Result_NoView", "Aucune vue Scene : ouvrez ou activez une vue Scene."), UiKit.Error, false);
                return;
            }

            var started = DateTime.Now;
            var stamp = started.ToString("yyyyMMdd_HHmmss");
            var folder = _s.ResolvedOutputFolder;
            var source = Path.Combine(RealifyEnvironment.CaptureFolder, $"capture_{stamp}.png");
            try
            {
                var tex = ViewCapture.Capture(cam, ExcludedLayers(), _s.CaptureFov);
                if (_beforeTex != null)
                    Destroy(_beforeTex);
                _beforeTex = tex;
                Show(_before, _beforeFit, _beforeEmpty, tex);
                ViewCapture.SavePng(tex, source);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                ShowResult(F("Result_CaptureFailed", "Capture de la vue impossible : {0}", e.Message), UiKit.Error, false);
                return;
            }

            int count = RealifySettings.BatchCounts[_s.batch];
            var seeds = new List<int> { _s.seed };
            while (seeds.Count < count)
            {
                int next = _s.randomSeed ? UnityEngine.Random.Range(0, 1000000) : (_s.seed + seeds.Count) % 1000000;
                if (!seeds.Contains(next))
                    seeds.Add(next);
            }

            _generating = true;
            _stopAfter = false;
            _cts = new CancellationTokenSource();
            _runIdle.SetActive(false);
            _resultGroup.SetActive(false);
            _runBusy.SetActive(true);
            _stopAfterButton.gameObject.SetActive(count > 1);
            _stopAfterButton.interactable = true;
            UiKit.SetButtonText(_stopAfterButton, T("Btn_StopAfter", "Arrêter après celle-ci"));
            _runFill.anchorMax = new Vector2(0f, 1f);
            _runPercent.text = "0 %";
            ClearThumbs();
            _batchCount = count;
            _batchIndex = 0;
            _batchStarted = started;
            _batchWall = 0f;
            var view = new Vector2Int(_beforeTex.width, _beforeTex.height);
            var generation = RealifySettings.GenerationSize(view);
            var target = _s.OutputSize(view);
            int fid = _s.advanced ? _s.fidelity : 2;
            RealifyResult result = null;
            int done = 0;
            float seconds = 0f;
            string lastInfo = "";
            bool shown = true;

            for (int i = 0; i < count; i++)
            {
                if (i > 0 && _stopAfter)
                    break;
                _batchIndex = i;
                int seed = seeds[i];
                var output = Path.Combine(folder, $"Realify_{stamp}_seed{seed}.png");
                bool loaded = _server.IsReadyFor(model);
                _timeline = new RealifyTimeline(model, loaded, target, target != generation, _s.AiUpscale && target.x > generation.x, DateTime.Now);
                if (loaded)
                    _timeline.Enter("prompt", DateTime.Now, 0f, T("Phase_SendView", "Envoi de la vue au modèle"));
                else if (_server.IsRunning && _server.IsLoaded(model))
                    _timeline.Enter("load", DateTime.Now, 0f, T("Phase_AlreadyLoading", "Déjà en cours"));
                RefreshRun();

                var meta = string.Join(" | ",
                    F("Meta_Model", "Modèle : {0}", model.Label),
                    F("Meta_Time", "Moment : {0}", RealifySettings.TimeLabels[_s.timeOfDay]),
                    F("Meta_Weather", "Météo : {0}", RealifySettings.WeatherLabels[_s.weather]),
                    F("Meta_Sea", "Mer : {0}", RealifySettings.SeaLabels[_s.sea]),
                    F("Meta_Water", "Eau : {0}", RealifyWater.Label(_s.water)),
                    _s.ShotLabel(fid),
                    _s.EffectsLabel,
                    F("Meta_Fidelity", "Fidélité : {0}", RealifySettings.FidelityLabels[fid]),
                    F("Meta_Seed", "Seed : {0}", seed),
                    F("Meta_View", "Vue : {0} × {1}", view.x, view.y),
                    F("Meta_Output", "Sortie : {0} × {1}", target.x, target.y));
                var keywords = new List<string> { model.Label, RealifySettings.TimeLabels[_s.timeOfDay], RealifySettings.WeatherLabels[_s.weather], RealifySettings.SeaLabels[_s.sea], RealifyWater.Label(_s.water) };
                keywords.AddRange(_s.ShotKeywords(fid));
                result = await _server.RenderAsync(model, meta, keywords.ToArray(), source, output, prompt, seed, fid, generation, target, _s.AiUpscale, _s.Effects, _cts.Token);
                if (this == null)
                    return;
                if (!result.success)
                    break;
                if (!File.Exists(result.outputPath))
                {
                    Debug.LogError($"[Realify] Rendu terminé mais image introuvable : {result.outputPath}");
                    result = new RealifyResult { error = F("Result_ImageMissing", "Image introuvable : {0}", result.outputPath) };
                    break;
                }
                _timeline?.Complete(DateTime.Now);
                if (!model.Tested)
                {
                    RealifyModels.MarkTested(model);
                    _models?.Refresh();
                }
                done++;
                seconds += result.seconds;
                lastInfo = result.info;
                _batchWall = (float)(DateTime.Now - _batchStarted).TotalSeconds;
                _lastOutput = result.outputPath;
                shown = LoadAfter(result.outputPath);
                if (count > 1)
                    AddThumb(result.outputPath, seed);
                Debug.Log($"[Realify] Image générée en {FormatSeconds(result.seconds)} : {result.outputPath}");
            }

            RealifyEnvironment.TryDelete(source);
            _generating = false;
            _timeline = null;
            _cts.Dispose();
            _cts = null;
            _batchCount = 1;
            _batchIndex = 0;
            _runBusy.SetActive(false);
            _runIdle.SetActive(true);
            _thumbRow.gameObject.SetActive(_thumbs.Count > 1);
            _thumbHint.gameObject.SetActive(_thumbs.Count > 1);
            SelectThumb(_thumbs.Count - 1);

            if (result != null && result.success && count == 1)
            {
                ShowResult(F("Result_Done", "Terminé en {0} : {1}", FormatSeconds(result.seconds), Path.GetFileName(result.outputPath)) + "\n" + result.info + (shown ? "" : " · " + T("Result_NoPreview", "aperçu impossible")), UiKit.Success, true);
                if (_s.openWhenDone)
                    OpenPath(result.outputPath);
            }
            else if (result != null && result.success)
            {
                var text = done < count
                    ? F("Result_DonePartial", "{0} images sur {1} terminées en {2} (file arrêtée)", done, count, FormatSeconds((float)(DateTime.Now - started).TotalSeconds))
                    : F("Result_DoneMany", "{0} images terminées en {1}", done, FormatSeconds((float)(DateTime.Now - started).TotalSeconds));
                ShowResult(text + "\n" + lastInfo, UiKit.Success, true);
                if (_s.openWhenDone)
                    OpenPath(Path.GetDirectoryName(_lastOutput));
            }
            else if (result != null && result.cancelled)
            {
                ShowResult(done > 0
                    ? F("Result_CancelledMany", "File annulée après {0} image(s) (le modèle sera rechargé au prochain rendu).", done)
                    : T("Result_Cancelled", "Génération annulée (le modèle sera rechargé au prochain rendu)."), UiKit.Muted, done > 0);
            }
            else
            {
                var error = (result?.error ?? T("Result_UnknownError", "Erreur inconnue")) + " " + T("Result_SeeConsole", "(détails dans la console)");
                ShowResult(done > 0 ? F("Result_ErrorAfter", "{0} image(s) terminée(s), puis : {1}", done, error) : error, UiKit.Error, done > 0);
                if (_server.EnvironmentBroken)
                {
                    _server.EnvironmentBroken = false;
                    RefreshEnvironment();
                }
            }
        }

        void ClearThumbs()
        {
            foreach (var thumb in _thumbs)
            {
                if (thumb.tex != null)
                    Destroy(thumb.tex);
                if (thumb.frame != null)
                    Destroy(thumb.frame.transform.parent.gameObject);
            }
            _thumbs.Clear();
            _lastThumbClick = -1;
            if (_thumbRow != null)
                _thumbRow.gameObject.SetActive(false);
            if (_thumbHint != null)
                _thumbHint.gameObject.SetActive(false);
        }

        void AddThumb(string path, int seed)
        {
            if (_afterTex == null || _thumbRow == null)
                return;
            int h = 64;
            int w = Mathf.Max(1, Mathf.RoundToInt(h * (float)_afterTex.width / Mathf.Max(1, _afterTex.height)));
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(_afterTex, rt);
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            var small = new Texture2D(w, h, TextureFormat.RGBA32, false);
            small.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            small.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);

            int index = _thumbs.Count;
            var cell = UiKit.Column(_thumbRow.transform, "Thumb", 0, 2f);
            UiKit.Layout(cell, -1f, 1f);
            var frameRt = UiKit.Create("Frame", cell.transform);
            var frame = frameRt.gameObject.AddComponent<Image>();
            frame.color = UiKit.ControlDark;
            UiKit.Layout(frame, 42f);
            frameRt.gameObject.AddComponent<Button>().onClick.AddListener(() => ThumbClicked(index));
            var imageRt = UiKit.Create("Image", frameRt);
            imageRt.anchorMin = Vector2.zero;
            imageRt.anchorMax = Vector2.one;
            imageRt.offsetMin = new Vector2(2f, 2f);
            imageRt.offsetMax = new Vector2(-2f, -2f);
            var raw = imageRt.gameObject.AddComponent<RawImage>();
            raw.texture = small;
            raw.raycastTarget = false;
            var fit = imageRt.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = (float)w / h;
            var label = UiKit.Label(cell.transform, seed.ToString(), UiKit.SmallFont - 1f, UiKit.Muted, TextAlignmentOptions.Center);
            UiKit.Layout(label, 14f);
            _thumbs.Add((frame, small, path, seed));
        }

        void ThumbClicked(int index)
        {
            if (index < 0 || index >= _thumbs.Count || _generating)
                return;
            bool twice = index == _lastThumbClick && Time.unscaledTime - _lastThumbTime < 0.4f;
            bool selected = _lastOutput == _thumbs[index].path;
            _lastThumbClick = index;
            _lastThumbTime = Time.unscaledTime;
            _thumbOpen++;
            if (twice)
            {
                _s.seed = _thumbs[index].seed;
                _s.randomSeed = false;
                _seed.SetTextWithoutNotify(_s.seed.ToString());
                if (_randomToggle != null)
                    _randomToggle.SetIsOnWithoutNotify(false);
                _s.Save();
                return;
            }
            if (selected)
            {
                StartCoroutine(OpenThumbLater(_thumbOpen, _thumbs[index].path));
                return;
            }
            _lastOutput = _thumbs[index].path;
            LoadAfter(_lastOutput);
            SelectThumb(index);
        }

        System.Collections.IEnumerator OpenThumbLater(int ticket, string path)
        {
            yield return new WaitForSecondsRealtime(0.4f);
            if (ticket == _thumbOpen)
                OpenPath(path);
        }

        void SelectThumb(int index)
        {
            for (int i = 0; i < _thumbs.Count; i++)
                _thumbs[i].frame.color = i == index ? UiKit.Accent : UiKit.ControlDark;
        }

        bool LoadAfter(string path)
        {
            try
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(File.ReadAllBytes(path)))
                {
                    Destroy(tex);
                    Debug.LogWarning("[Realify] Aperçu impossible, image illisible : " + path);
                    return false;
                }
                if (_afterTex != null)
                    Destroy(_afterTex);
                _afterTex = tex;
                Show(_after, _afterFit, _afterEmpty, tex);
                return true;
            }
            catch (IOException e)
            {
                Debug.LogWarning("[Realify] Aperçu impossible : " + e.Message);
                return false;
            }
        }

        void ShowResult(string text, Color color, bool canOpen)
        {
            _resultGroup.SetActive(true);
            _resultText.text = text;
            _resultText.color = color;
            _openImage.interactable = canOpen && _lastOutput != null;
        }

        static void OpenPath(string path)
        {
            if (string.IsNullOrEmpty(path) || (!File.Exists(path) && !Directory.Exists(path)))
            {
                Debug.LogWarning("[Realify] Introuvable : " + path);
                return;
            }
            try
            {
                using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }))
                {
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Realify] Ouverture par Windows impossible ({e.Message}), essai par URL.");
                Application.OpenURL(new Uri(path).AbsoluteUri);
            }
        }

        static string Elapsed(DateTime start)
        {
            var s = (float)(DateTime.Now - start).TotalSeconds;
            return FormatSeconds(s);
        }

        void RefreshRun()
        {
            var now = DateTime.Now;
            var t = _timeline;
            var active = t.Active;
            float overall = (_batchIndex + t.Overall(now)) / Mathf.Max(1, _batchCount);
            _runFill.anchorMax = new Vector2(overall, 1f);
            Set(_runPercent, $"{Mathf.RoundToInt(overall * 100f)} %");
            var prefix = _batchCount > 1 ? F("Run_Image", "Image {0} / {1}", _batchIndex + 1, _batchCount) + " · " : "";
            if (active == null)
                Set(_runStatus, prefix + T("Run_Finalizing", "Finalisation"));
            else if (active.Key == "denoise" && active.Detail.Length > 0)
                Set(_runStatus, prefix + active.Label + " · " + active.Detail.ToLower(Culture));
            else
                Set(_runStatus, prefix + active.Label);

            Set(_runElapsed, F("Run_Elapsed", "Écoulé {0}", FormatSeconds(_batchCount > 1 ? (float)(now - _batchStarted).TotalSeconds : t.Elapsed(now))));
            float remaining = t.Remaining(now);
            int left = _batchCount - _batchIndex - 1;
            if (left > 0)
                remaining += left * (_batchIndex > 0 ? _batchWall / _batchIndex : t.Elapsed(now) + t.Remaining(now));
            if (t.Overrun(now))
                Set(_runRemaining, T("Run_Overrun", "Plus long que prévu, patientez…"));
            else if (remaining < 1f)
                Set(_runRemaining, T("Run_AlmostDone", "Presque terminé"));
            else
                Set(_runRemaining, F("Run_Remaining", "≈ {0} restantes", FormatSeconds(remaining)));

            for (int i = 0; i < _stepLabels.Count; i++)
            {
                bool visible = i < t.Steps.Count && !t.Steps[i].Hidden;
                _stepLabels[i].transform.parent.gameObject.SetActive(visible);
                if (!visible)
                    continue;
                var step = t.Steps[i];
                switch (step.State)
                {
                    case RealifyStepState.Done:
                        _stepDots[i].color = UiKit.Success;
                        _stepLabels[i].color = UiKit.TextColor;
                        Set(_stepLabels[i], $"{step.Label} <color=#9A9A9A>· {FormatSeconds(step.Seconds(now))}</color>");
                        break;
                    case RealifyStepState.Active:
                        _stepDots[i].color = Time.unscaledTime % 1f < 0.5f ? UiKit.Accent : UiKit.AccentDim;
                        _stepLabels[i].color = UiKit.TextColor;
                        var detail = step.Detail;
                        if (step.Key == "load" && step.Fraction > 0f)
                            detail += $" · {Mathf.RoundToInt(step.Fraction * 100f)} %";
                        float spent = step.Seconds(now);
                        if (spent >= 3f)
                            detail += (detail.Length > 0 ? " · " : "") + FormatSeconds(spent);
                        Set(_stepLabels[i], detail.Length > 0 ? $"<b>{step.Label}</b> <color=#9A9A9A>· {detail}</color>" : $"<b>{step.Label}</b>");
                        break;
                    case RealifyStepState.Skipped:
                        _stepDots[i].color = UiKit.SeparatorColor;
                        _stepLabels[i].color = UiKit.Muted;
                        Set(_stepLabels[i], step.Label);
                        break;
                    default:
                        _stepDots[i].color = UiKit.ControlDark;
                        _stepLabels[i].color = UiKit.Muted;
                        Set(_stepLabels[i], step.Label);
                        break;
                }
            }

            if (!t.ModelWasLoaded)
                Set(_runHint, T("Run_HintFirst", "Le modèle se charge une seule fois par session : les rendus suivants seront plus rapides."));
            else if (t.HasHistory)
                Set(_runHint, T("Run_HintHistory", "Temps estimés d'après vos rendus précédents."));
            else
                Set(_runHint, T("Run_HintDefault", "Temps estimés par défaut : ils s'affineront avec vos prochains rendus."));
        }

        static string FormatSeconds(float s) =>
            s < 90f ? $"{Mathf.RoundToInt(s)} s" : $"{Mathf.FloorToInt(s / 60f)} min {Mathf.RoundToInt(s % 60f):00} s";
    }
}
