using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Doris.Realify.RealifyText;

namespace Doris.Realify.RTE
{
    internal sealed class RealifyModelsView
    {
        static readonly Color Warning = new Color32(0xE6, 0xB4, 0x5A, 0xFF);

        static readonly (string Repo, string Key, string Fallback)[] Curated =
        {
            ("Disty0/FLUX.2-klein-9B-SDNQ-4bit-dynamic-svd-r32", "Models_Note_9BSdnq", "9B compressé 4 bits : plus réaliste, environ 2× plus lent"),
            ("black-forest-labs/FLUX.2-klein-4B", "Models_Note_4BFull", "4B officiel pleine précision : même qualité que le modèle par défaut, plus lourd"),
            ("unsloth/FLUX.2-klein-9B", "Models_Note_9BFull", "9B pleine précision : qualité maximale, très lourd"),
            ("black-forest-labs/FLUX.2-klein-base-4B", "Models_Note_Base4B", "4B base non distillé : 28 étapes, plus lent"),
        };

        readonly RealifySettings _s;
        readonly Func<bool> _busy;
        readonly Action<RealifyModel> _install;
        readonly Action<RealifyModel> _beforeUninstall;
        readonly Action _changed;
        readonly Transform _installedList;
        readonly TMP_Text _legacyLabel;
        readonly Button _legacyButton;
        readonly Transform _catalogList;
        readonly TMP_Text _catalogStatus;
        readonly TMP_InputField _custom;
        readonly TMP_Text _customStatus;
        readonly Button _customInstall;
        readonly long _vram;
        readonly long _ram;

        bool _community;
        CancellationTokenSource _cts;
        List<RealifyHubModel> _catalog;
        RealifyHubModel _checked;
        string _confirm;
        float _confirmUntil;

        public RealifyModelsView(Transform parent, RealifySettings settings, Func<bool> busy, Action<RealifyModel> install, Action<RealifyModel> beforeUninstall, Action changed)
        {
            _s = settings;
            _busy = busy;
            _install = install;
            _beforeUninstall = beforeUninstall;
            _changed = changed;
            _vram = Math.Max(1, SystemInfo.graphicsMemorySize) * 1024L * 1024L;
            _ram = Math.Max(1, SystemInfo.systemMemorySize) * 1024L * 1024L;

            Caption(parent, T("Models_Title", "Modèle"));
            _installedList = UiKit.Column(parent, "Installed", 0, 2f).transform;
            var legacy = UiKit.Row(parent, "Legacy", 8f, 20f);
            _legacyLabel = UiKit.Label(legacy.transform, "", UiKit.SmallFont, UiKit.Muted);
            UiKit.Layout(_legacyLabel, -1f, 1f);
            _legacyButton = SmallButton(legacy.transform, T("Btn_Delete", "Supprimer"), DeleteLegacy, 90f);

            Caption(parent, T("Models_Catalog", "Catalogue Hugging Face (compatibles FLUX.2 klein)"));
            var header = UiKit.Row(parent, "CatalogHeader", 8f);
            var community = UiKit.Toggle(header.transform, T("Models_ShowCommunity", "Inclure les modèles de la communauté"), _community, v =>
            {
                _community = v;
                LoadCatalog();
            });
            UiKit.Layout(community, -1f, 1f);
            var refresh = UiKit.Button(header.transform, T("Btn_Refresh", "Actualiser"), LoadCatalog, UiKit.Control);
            UiKit.Layout(refresh, -1f, 0f, 90f);
            _catalogStatus = UiKit.Label(parent, T("Models_CatalogHint", "Les versions FLUX.2 klein s'affichent à l'ouverture du mode avancé."), UiKit.SmallFont, UiKit.Muted);
            UiKit.Layout(_catalogStatus, 16f);
            _catalogList = UiKit.Column(parent, "Catalog", 0, 2f).transform;

            var customRow = UiKit.Row(parent, "Custom", 8f);
            var customLabel = UiKit.Label(customRow.transform, T("Models_Custom", "Autre modèle"));
            UiKit.Layout(customLabel, -1f, 0f, 90f);
            _custom = UiKit.Input(customRow.transform, "", T("Models_CustomPlaceholder", "utilisateur/modele ou lien huggingface.co"), _ => { });
            UiKit.Layout(_custom, -1f, 1f);
            var check = UiKit.Button(customRow.transform, T("Btn_Check", "Vérifier"), CheckCustom, UiKit.Control);
            UiKit.Layout(check, -1f, 0f, 80f);
            var customResult = UiKit.Row(parent, "CustomResult", 8f, 30f);
            _customStatus = UiKit.Label(customResult.transform, "", UiKit.SmallFont, UiKit.Muted);
            _customStatus.textWrappingMode = TextWrappingModes.Normal;
            UiKit.Layout(_customStatus, -1f, 1f);
            _customInstall = SmallButton(customResult.transform, T("Btn_InstallShort", "Installer"), () => InstallHub(_checked), 90f);
            _customInstall.gameObject.SetActive(false);

            Refresh();
        }

        public void Refresh()
        {
            Clear(_installedList);
            var selected = RealifyModels.Get(_s.model);
            foreach (var model in RealifyModels.All)
                InstalledRow(model, model == selected || model.Id == selected.Id);
            var legacy = RealifyModels.LegacyBytes();
            _legacyLabel.text = legacy > 0 ? F("Models_Legacy", "Anciens modèles SDXL et Qwen : {0} sur le disque", RealifyEnvironment.FormatSize(legacy)) : "";
            _legacyLabel.transform.parent.gameObject.SetActive(legacy > 0);
            if (_catalog != null)
                ShowCatalog();
        }

        public void EnsureCatalog()
        {
            if (_catalog == null && _cts == null)
                LoadCatalog();
        }

        public void Tick()
        {
            if (_confirm != null && Time.realtimeSinceStartup > _confirmUntil)
            {
                _confirm = null;
                Refresh();
            }
        }

        public void Dispose()
        {
            _cts?.Cancel();
            _cts = null;
        }

        void InstalledRow(RealifyModel model, bool selected)
        {
            var row = UiKit.Row(_installedList, "Model", 6f, 34f);
            var pick = UiKit.Button(row.transform, "", () =>
            {
                _s.model = model.Id;
                _s.Save();
                Refresh();
                _changed();
            }, selected ? UiKit.AccentDim : UiKit.Control, 34f);
            var text = pick.GetComponentInChildren<TMP_Text>();
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.margin = new Vector4(8f, 0f, 8f, 0f);
            text.textWrappingMode = TextWrappingModes.Normal;
            text.overflowMode = TextOverflowModes.Ellipsis;
            var state = model.Installed ? model.Summary : model.Started ? T("Models_Incomplete", "téléchargement incomplet") : T("Models_NotDownloaded", "pas encore téléchargé");
            text.text = $"{(selected ? "● " : "○ ")}{model.Label}\n<size=85%><color=#9A9A9A>{state}</color></size>";
            UiKit.Layout(pick, -1f, 1f);
            var size = UiKit.Label(row.transform, model.SizeLabel, UiKit.SmallFont, UiKit.Muted, TextAlignmentOptions.MidlineRight);
            UiKit.Layout(size, -1f, 0f, 64f);
            if (!model.Installed)
            {
                var install = SmallButton(row.transform, model.Started ? T("Btn_ResumeShort", "Reprendre") : T("Btn_InstallShort", "Installer"), () => _install(model), 90f);
                install.interactable = !_busy();
            }
            if (model.Installed || model.Started || !model.BuiltIn)
            {
                var key = "remove:" + model.Id;
                var label = _confirm == key ? T("Btn_Confirm", "Confirmer ?") : model.Installed || model.Started ? T("Btn_Uninstall", "Désinstaller") : T("Btn_Remove", "Retirer");
                var remove = SmallButton(row.transform, label, () => Uninstall(model, key), 90f);
                remove.interactable = !_busy();
                if (_confirm == key)
                    ((Image)remove.targetGraphic).color = new Color32(0x7A, 0x33, 0x33, 0xFF);
            }
        }

        void Uninstall(RealifyModel model, string key)
        {
            if (_busy())
                return;
            if (_confirm != key)
            {
                _confirm = key;
                _confirmUntil = Time.realtimeSinceStartup + 5f;
                Refresh();
                return;
            }
            _confirm = null;
            _beforeUninstall(model);
            var freed = RealifyModels.Uninstall(model);
            if (_s.model == model.Id && !model.BuiltIn)
            {
                _s.model = RealifyModels.Flux.Id;
                _s.Save();
            }
            Debug.Log($"[Realify] {model.Label} désinstallé ({RealifyEnvironment.FormatSize(freed)} libérés).");
            Refresh();
            _changed();
        }

        void DeleteLegacy()
        {
            if (_busy())
                return;
            if (_confirm != "legacy")
            {
                _confirm = "legacy";
                _confirmUntil = Time.realtimeSinceStartup + 5f;
                UiKit.SetButtonText(_legacyButton, T("Btn_Confirm", "Confirmer ?"));
                return;
            }
            _confirm = null;
            UiKit.SetButtonText(_legacyButton, T("Btn_Delete", "Supprimer"));
            var freed = RealifyModels.DeleteLegacy();
            Debug.Log($"[Realify] Anciens modèles SDXL et Qwen supprimés ({RealifyEnvironment.FormatSize(freed)} libérés).");
            Refresh();
        }

        async void LoadCatalog()
        {
            _cts?.Cancel();
            var cts = _cts = new CancellationTokenSource();
            var community = _community;
            _catalog = null;
            Clear(_catalogList);
            Status(T("Models_Querying", "Interrogation de Hugging Face…"), UiKit.Muted);
            var progress = new int[2];
            var work = Task.Run(() => Fetch(community, progress, cts.Token));
            while (!work.IsCompleted)
            {
                await Task.Delay(200);
                if (cts != _cts || _catalogList == null)
                    return;
                var total = Volatile.Read(ref progress[1]);
                if (total > 0)
                    Status(F("Models_Checking", "Vérification des modèles : {0} / {1}…", Volatile.Read(ref progress[0]), total), UiKit.Muted);
            }
            if (cts != _cts || _catalogList == null || work.IsCanceled)
                return;
            if (work.IsFaulted)
            {
                var e = work.Exception?.GetBaseException();
                if (!(e is OperationCanceledException))
                    Status(F("Models_HubUnreachable", "Hugging Face injoignable : {0}", e?.Message), UiKit.Error);
                return;
            }
            _cts = null;
            _catalog = work.Result;
            ShowCatalog();
        }

        static async Task<List<RealifyHubModel>> Fetch(bool community, int[] progress, CancellationToken ct)
        {
            var repos = Curated.Select(c => c.Repo).ToList();
            if (community)
            {
                var found = await RealifyHub.SearchAsync(false, 40, ct).ConfigureAwait(false);
                repos.AddRange(found.Select(f => f.Repo).Where(r => !repos.Contains(r, StringComparer.OrdinalIgnoreCase)));
            }
            Volatile.Write(ref progress[1], repos.Count);
            using var gate = new SemaphoreSlim(6);
            var tasks = repos.Select(async repo =>
            {
                await gate.WaitAsync(ct).ConfigureAwait(false);
                try
                {
                    return await RealifyHub.InspectAsync(repo, ct).ConfigureAwait(false);
                }
                catch (Exception e) when (!(e is OperationCanceledException))
                {
                    return new RealifyHubModel { Repo = repo, Reason = F("Models_CheckFailedLower", "vérification impossible : {0}", e.Message) };
                }
                finally
                {
                    gate.Release();
                    Interlocked.Increment(ref progress[0]);
                }
            }).ToList();
            return (await Task.WhenAll(tasks).ConfigureAwait(false)).ToList();
        }

        static bool IsCurated(string repo) => Curated.Any(c => string.Equals(c.Repo, repo, StringComparison.OrdinalIgnoreCase));

        void ShowCatalog()
        {
            Clear(_catalogList);
            var installed = new HashSet<string>(RealifyModels.All.Select(m => m.Main.Repo), StringComparer.OrdinalIgnoreCase);
            int count = 0, heavy = 0;
            foreach (var c in Curated)
            {
                var m = _catalog.FirstOrDefault(x => string.Equals(x.Repo, c.Repo, StringComparison.OrdinalIgnoreCase));
                if (m == null)
                    continue;
                if (!Runs(m))
                {
                    if (m.Compatible)
                        heavy++;
                    continue;
                }
                CatalogRow(m, installed.Contains(m.Repo), T(c.Key, c.Fallback));
                count++;
            }
            if (_community)
            {
                var others = _catalog.Where(m => !IsCurated(m.Repo)).ToList();
                var usable = others.Where(Runs).OrderByDescending(m => m.Downloads).ToList();
                heavy += others.Count(m => m.Compatible && !Runs(m));
                var header = UiKit.Label(_catalogList, F("Models_CommunityHeader", "Communauté · plus téléchargés · {0} autre(s) non installable(s) masqué(s)", others.Count(m => !m.Compatible)), UiKit.SmallFont, UiKit.Muted);
                UiKit.Layout(header, 22f);
                foreach (var m in usable)
                    CatalogRow(m, installed.Contains(m.Repo), null);
                count += usable.Count;
            }
            Status(F("Models_CatalogCount", "{0} version(s) utilisable(s) sur cette machine ({1} Go de RAM, {2} Go de VRAM) · {3} trop lourde(s) masquée(s) · le modèle par défaut est dans la liste du haut", count, Gb(_ram), Gb(_vram), heavy), UiKit.Muted);
        }

        void CatalogRow(RealifyHubModel m, bool installed, string note)
        {
            var row = UiKit.Row(_catalogList, "Hub", 6f, 34f);
            var info = UiKit.Label(row.transform, "", UiKit.SmallFont, m.Compatible ? UiKit.TextColor : UiKit.Muted);
            info.textWrappingMode = TextWrappingModes.Normal;
            info.overflowMode = TextOverflowModes.Ellipsis;
            var details = !m.Compatible ? m.Reason
                : note != null ? $"{note} · {m.LicenseLabel}"
                : $"{m.DateLabel} · {m.LicenseLabel} · {m.DownloadsLabel}{(m.Distilled ? "" : " · " + T("Models_Base", "base, 28 étapes"))}";
            info.text = $"{m.Repo}\n<size=90%><color=#9A9A9A>{details}</color></size>";
            UiKit.Layout(info, -1f, 1f);
            var color = UiKit.Muted;
            var fitText = m.Compatible ? FitLabel(m, out color) : "—";
            var fit = UiKit.Label(row.transform, fitText, UiKit.SmallFont, color, TextAlignmentOptions.MidlineRight);
            UiKit.Layout(fit, -1f, 0f, 110f);
            var size = UiKit.Label(row.transform, m.Bytes > 0 ? RealifyEnvironment.FormatSize(m.Bytes) : "—", UiKit.SmallFont, UiKit.Muted, TextAlignmentOptions.MidlineRight);
            UiKit.Layout(size, -1f, 0f, 64f);
            if (!m.Compatible)
            {
                var none = UiKit.Label(row.transform, T("Models_NotInstallable", "non installable"), UiKit.SmallFont, UiKit.Muted, TextAlignmentOptions.Center);
                UiKit.Layout(none, -1f, 0f, 90f);
            }
            else if (installed)
            {
                var done = UiKit.Label(row.transform, T("Models_InList", "dans la liste"), UiKit.SmallFont, UiKit.Success, TextAlignmentOptions.Center);
                UiKit.Layout(done, -1f, 0f, 90f);
            }
            else
            {
                var b = SmallButton(row.transform, T("Btn_InstallShort", "Installer"), () => InstallHub(m), 90f);
                b.interactable = !_busy();
            }
        }

        const long GiB = 1024L * 1024L * 1024L;

        static long Gb(long bytes) => (bytes + GiB / 2) / GiB;

        bool OnGpu(RealifyHubModel m) => _vram >= 10 * GiB && m.Bytes <= _vram - GiB * 3 / 2;

        bool Runs(RealifyHubModel m) =>
            m.Compatible && m.Bytes <= _ram * 3 / 4 && (OnGpu(m) || (m.LargestPart > 0 && m.LargestPart <= _vram - GiB));

        string FitLabel(RealifyHubModel m, out Color color)
        {
            if (OnGpu(m))
            {
                color = UiKit.Success;
                return F("Models_Fits", "tient en {0} Go", Gb(_vram));
            }
            color = Warning;
            return T("Models_Offload", "par étapes, plus lent");
        }

        async void CheckCustom()
        {
            _customInstall.gameObject.SetActive(false);
            _checked = null;
            var repo = RealifyHub.NormalizeRepo(_custom.text);
            if (repo == null)
            {
                CustomStatus(T("Models_CustomInvalid", "Indiquez un identifiant « utilisateur/modele » ou un lien huggingface.co/…"), UiKit.Error);
                return;
            }
            if (RealifyModels.IsBuiltInRepo(repo))
            {
                CustomStatus(T("Models_CustomDefault", "C'est le modèle par défaut, déjà dans la liste."), UiKit.Success);
                return;
            }
            CustomStatus(F("Models_CustomChecking", "Vérification de {0}…", repo), UiKit.Muted);
            try
            {
                var m = await RealifyHub.InspectAsync(repo, default);
                if (_customStatus == null)
                    return;
                if (!m.Compatible)
                {
                    CustomStatus(F("Models_CustomRejected", "{0} : non installable ({1}).", repo, m.Reason), UiKit.Error);
                    return;
                }
                if (!Runs(m))
                {
                    CustomStatus(F("Models_CustomTooHeavy", "{0} : trop lourd pour cette machine ({1})", repo, RealifyEnvironment.FormatSize(m.Bytes)), UiKit.Error);
                    return;
                }
                _checked = m;
                CustomStatus(F("Models_CustomOk", "{0} : compatible", repo) + $" · {RealifyEnvironment.FormatSize(m.Bytes)} · {m.LicenseLabel} · {FitLabel(m, out _)}{(m.Distilled ? "" : " · " + T("Models_Base", "base, 28 étapes"))}", UiKit.Success);
                _customInstall.gameObject.SetActive(true);
            }
            catch (Exception e)
            {
                CustomStatus(F("Models_CheckFailed", "Vérification impossible : {0}", e.Message), UiKit.Error);
            }
        }

        void InstallHub(RealifyHubModel m)
        {
            if (m == null || !m.Compatible || _busy())
                return;
            var model = RealifyModels.Register(m.Repo, m.Sha, m.Bytes, m.Distilled, m.License);
            _s.model = model.Id;
            _s.Save();
            _customInstall.gameObject.SetActive(false);
            Refresh();
            _changed();
            _install(model);
        }

        void Status(string text, Color color)
        {
            if (_catalogStatus == null)
                return;
            _catalogStatus.text = text;
            _catalogStatus.color = color;
        }

        void CustomStatus(string text, Color color)
        {
            _customStatus.text = text;
            _customStatus.color = color;
        }

        static void Caption(Transform parent, string text)
        {
            var l = UiKit.Label(parent, text, UiKit.SmallFont, UiKit.Muted);
            UiKit.Layout(l, 16f);
        }

        static Button SmallButton(Transform parent, string text, UnityEngine.Events.UnityAction onClick, float width)
        {
            var b = UiKit.Button(parent, text, onClick, UiKit.Control, 22f);
            b.GetComponentInChildren<TMP_Text>().fontSize = UiKit.SmallFont;
            UiKit.Layout(b, 22f, 0f, width);
            return b;
        }

        static void Clear(Transform t)
        {
            if (t == null)
                return;
            for (int i = t.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(t.GetChild(i).gameObject);
        }
    }
}
