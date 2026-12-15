using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using static Doris.Realify.RealifyText;

namespace Doris.Realify
{
    public static class RealifyEnvironment
    {
        public const string ModelLabel = "FLUX.2 klein 4B (SDNQ 4 bits)";
        public const string PythonVersion = "3.12";
        public const string TorchBackend = "cu130";
        public const string UvUrl = "https://github.com/astral-sh/uv/releases/latest/download/uv-x86_64-pc-windows-msvc.zip";
        public const string ScriptResource = "DorisRealify/realify_server.py";
        public const string PackagesStamp = "torch-cu130;torchvision;diffusers;transformers;accelerate;pillow;safetensors;sdnq;spandrel;rapidocr;6";
        public static string ApproxSize => T("Env_ApproxSize", "≈ 9 Go à télécharger (PyTorch ≈ 3,5 Go, modèle 5,5 Go)");

        static readonly string[] Packages = { "torch", "torchvision", "diffusers", "transformers", "accelerate", "pillow", "safetensors", "sdnq", "spandrel", "rapidocr_onnxruntime" };

        public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Doris", "Realify");
        public static string UvExe => Path.Combine(Root, "uv", "uv.exe");
        public static string UvZip => Path.Combine(Root, "uv.zip");
        public static string UvCache => Path.Combine(Root, "cache");
        public static string VenvDir => Path.Combine(Root, "venv");
        public static string PythonExe => Path.Combine(VenvDir, "Scripts", "python.exe");
        public static string HfHome => Path.Combine(Root, "hf");
        public static string ModelsDir => Path.Combine(Root, "models");
        public static string ScriptPath => Path.Combine(Root, "realify_server.py");
        public static string CaptureFolder => Path.Combine(Application.temporaryCachePath, "Realify");
        static string PackagesMarker => Path.Combine(Root, "packages.ok");

        public static bool HasPython => File.Exists(PythonExe);
        public static bool HasPackages => HasPython && ReadMarker(PackagesMarker) == PackagesStamp;
        public static bool HasModel => RealifyModels.Flux.Installed;
        public static bool IsInstalled => HasPackages && HasModel;
        public static bool HasPartialInstall => !IsInstalled && (File.Exists(UvExe) || HasPython || Directory.Exists(RealifyModels.Flux.Main.Dir));

        public static RealifyInstaller Installer { get; } = new RealifyInstaller();

        static string ReadMarker(string path)
        {
            try
            {
                return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
            }
            catch (IOException)
            {
                return null;
            }
        }

        internal static void WritePackagesMarker() => File.WriteAllText(PackagesMarker, PackagesStamp);
        public static void InvalidatePackages() => TryDelete(PackagesMarker);

        public static string ScriptText()
        {
            var asset = Resources.Load<TextAsset>(ScriptResource);
            if (asset == null)
                throw new FileNotFoundException("Script Python introuvable dans les Resources : " + ScriptResource);
            return asset.text.Replace("\r\n", "\n");
        }

        public static string WriteScript()
        {
            var text = ScriptText();
            Directory.CreateDirectory(Root);
            File.WriteAllText(ScriptPath, text, new UTF8Encoding(false));
            return text;
        }

        public static Dictionary<string, string> Env() => new Dictionary<string, string>
        {
            ["UV_PYTHON_INSTALL_DIR"] = Path.Combine(Root, "python"),
            ["UV_CACHE_DIR"] = UvCache,
            ["UV_NO_PROGRESS"] = "1",
            ["UV_LINK_MODE"] = "copy",
            ["UV_CONCURRENT_DOWNLOADS"] = "16",
            ["UV_PYTHON_PREFERENCE"] = "only-managed",
            ["HF_HOME"] = HfHome,
            ["HF_HUB_DISABLE_TELEMETRY"] = "1",
            ["HF_HUB_DISABLE_PROGRESS_BARS"] = "1",
            ["HF_HUB_OFFLINE"] = "1",
            ["VIRTUAL_ENV"] = VenvDir,
            ["REALIFY_UPSCALER"] = Path.Combine(Root, "upscaler", "RealESRGAN_x4plus.pth"),
        };

        internal static IEnumerable<string> PackageList => Packages;

        public static long CleanTrash(bool keepResumeData)
        {
            long freed = 0;
            freed += TryDelete(UvZip);
            freed += TryDelete(Path.Combine(Root, "model-nf4"));
            freed += TryDelete(Path.Combine(Root, "model-nf4.tmp"));
            freed += TryDelete(Path.Combine(Root, "download.ok"));
            if (HasPackages)
                freed += TryDelete(UvCache);
            freed += TryDelete(HfHome);
            freed += TryDelete(Path.Combine(Root, "upscaler", "RealESRGAN_x4plus.pth.part"));
            return freed;
        }

        public static int KillOrphans()
        {
            var root = Path.GetFullPath(Root).TrimEnd('\\') + "\\";
            int killed = 0;
            foreach (var name in new[] { "python", "pythonw", "uv" })
            {
                foreach (var p in System.Diagnostics.Process.GetProcessesByName(name))
                {
                    try
                    {
                        var file = p.MainModule?.FileName;
                        if (file != null && file.StartsWith(root, StringComparison.OrdinalIgnoreCase) && !p.HasExited)
                        {
                            RealifyProcess.Kill(p);
                            p.WaitForExit(5000);
                            killed++;
                        }
                    }
                    catch (System.ComponentModel.Win32Exception)
                    {
                    }
                    catch (InvalidOperationException)
                    {
                    }
                    finally
                    {
                        p.Dispose();
                    }
                }
            }
            return killed;
        }

        public static string FirstLockedFile(string folder)
        {
            if (!Directory.Exists(folder))
                return null;
            foreach (var f in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                try
                {
                    using (File.Open(f, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    {
                    }
                }
                catch (IOException)
                {
                    return f;
                }
                catch (UnauthorizedAccessException)
                {
                    return f;
                }
            }
            return null;
        }

        public static long TryDelete(string path) => TryDelete(path, true);

        public static long TryDelete(string path, bool warn)
        {
            try
            {
                if (File.Exists(path))
                {
                    long size = new FileInfo(path).Length;
                    File.Delete(path);
                    return size;
                }
                if (Directory.Exists(path))
                {
                    long size = 0;
                    foreach (var f in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                    {
                        try
                        {
                            size += new FileInfo(f).Length;
                            File.SetAttributes(f, FileAttributes.Normal);
                        }
                        catch (IOException)
                        {
                        }
                    }
                    Directory.Delete(path, true);
                    return size;
                }
            }
            catch (IOException e)
            {
                if (warn)
                    Debug.LogWarning("[Realify] Suppression impossible : " + path + " (" + e.Message + ")");
            }
            catch (UnauthorizedAccessException e)
            {
                if (warn)
                    Debug.LogWarning("[Realify] Suppression impossible : " + path + " (" + e.Message + ")");
            }
            return 0;
        }

        public static string FormatSize(long bytes) =>
            bytes >= 1L << 30 ? F("Size_GB", "{0} Go", (bytes / (double)(1L << 30)).ToString("0.0", Culture)) : F("Size_MB", "{0} Mo", (bytes / (double)(1L << 20)).ToString("0", Culture));
    }

    public sealed class RealifyInstaller
    {
        const string Tag = "[Realify] ";
        public const int TotalSteps = 4;
        const int ExitNetwork = 2;
        const int ExitStalled = 3;
        const int ExitCorrupted = 4;
        const int MaxDownloadAttempts = 4;
        const int RetryDelaySeconds = 5;
        static readonly TimeSpan SilenceLimit = TimeSpan.FromSeconds(120);

        DateTime _lastLine = DateTime.Now;
        float _componentBase;
        float _componentShare = 1f;

        readonly List<string> _log = new List<string>();
        CancellationTokenSource _cts;
        volatile string _detail = "";
        float _subProgress;

        public bool IsBusy { get; private set; }
        public int StepIndex { get; private set; }
        public string Step { get; private set; } = "";
        public string Detail => _detail;
        public DateTime StepStarted { get; private set; }
        public string Error { get; private set; }
        public string Warning { get; private set; }
        public bool Cancelled { get; private set; }
        public float Progress => Mathf.Clamp01((StepIndex - 1 + Mathf.Clamp01(Volatile.Read(ref _subProgress))) / TotalSteps);

        public RealifyInstaller()
        {
            Application.quitting += Cancel;
            AppDomain.CurrentDomain.DomainUnload += (_, __) => Cancel();
        }

        public void Cancel()
        {
            try
            {
                _cts?.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        public RealifyModel Target { get; private set; }

        public async Task<bool> InstallAsync(bool fromScratch = false, RealifyModel model = null)
        {
            model ??= RealifyModels.Flux;
            if (IsBusy)
                return false;
            IsBusy = true;
            Target = model;
            Error = null;
            Warning = null;
            Cancelled = false;
            lock (_log)
                _log.Clear();
            _cts = new CancellationTokenSource();
            var ct = _cts.Token;
            bool success = false;
            try
            {
                int killed = await Task.Run(() => RealifyEnvironment.KillOrphans());
                if (killed > 0)
                    Debug.Log($"{Tag}{killed} processus Realify restés actifs arrêtés.");
                if (fromScratch)
                {
                    Begin(1, T("Install_Cleaning", "Suppression de l'installation précédente"));
                    long removed = 0;
                    for (int attempt = 0; attempt < 5 && Directory.Exists(RealifyEnvironment.Root); attempt++)
                    {
                        if (attempt > 0)
                            await Task.Delay(1000, ct);
                        removed += await Task.Run(() => RealifyEnvironment.TryDelete(RealifyEnvironment.Root, false));
                    }
                    if (Directory.Exists(RealifyEnvironment.Root))
                    {
                        var locked = RealifyEnvironment.FirstLockedFile(RealifyEnvironment.Root);
                        throw new IOException(F("Install_Locked", "Fichier verrouillé par un autre programme : {0}", locked ?? RealifyEnvironment.Root));
                    }
                    Debug.Log($"{Tag}Installation précédente supprimée : {RealifyEnvironment.FormatSize(removed)}");
                }
                Directory.CreateDirectory(RealifyEnvironment.Root);
                await Task.Run(() => RealifyEnvironment.CleanTrash(true));
                RealifyEnvironment.WriteScript();

                Begin(1, T("Install_Uv", "Téléchargement de uv"));
                if (!File.Exists(RealifyEnvironment.UvExe))
                    await InstallUv(ct);

                Begin(2, F("Install_Python", "Installation de Python {0}", RealifyEnvironment.PythonVersion));
                if (!RealifyEnvironment.HasPython)
                    await Run(RealifyEnvironment.UvExe,
                        $"venv {RealifyProcess.Quote(RealifyEnvironment.VenvDir)} --python {RealifyEnvironment.PythonVersion}", null, ct);

                var pid = System.Diagnostics.Process.GetCurrentProcess().Id;
                var script = RealifyProcess.Quote(RealifyEnvironment.ScriptPath);

                Begin(3, T("Install_Torch", "Installation de PyTorch CUDA et diffusers (≈ 2,5 Go)"));
                if (!RealifyEnvironment.HasPackages)
                {
                    var install = $"pip install --python {RealifyProcess.Quote(RealifyEnvironment.PythonExe)} --torch-backend {RealifyEnvironment.TorchBackend} {string.Join(" ", RealifyEnvironment.PackageList)}";
                    await Run(RealifyEnvironment.UvExe, install, null, ct);
                    Volatile.Write(ref _subProgress, 0.8f);
                    _detail = T("Install_CheckTorch", "Vérification de PyTorch CUDA");
                    if (await RunCode(RealifyEnvironment.PythonExe, $"-u {script} check {pid}", null, ct) != 0)
                    {
                        Debug.LogWarning($"{Tag}Vérification échouée ({ExitMessage(1)}) : réinstallation de PyTorch CUDA.");
                        _detail = T("Install_ReinstallTorch", "PyTorch incorrect : réinstallation de la version CUDA");
                        await Run(RealifyEnvironment.UvExe, install + " --reinstall-package torch --reinstall-package torchvision", null, ct);
                        _detail = T("Install_CheckTorch", "Vérification de PyTorch CUDA");
                        await Run(RealifyEnvironment.PythonExe, $"-u {script} check {pid}", null, ct);
                    }
                    RealifyEnvironment.WritePackagesMarker();
                    RealifyEnvironment.TryDelete(RealifyEnvironment.UvCache);
                }

                Begin(4, F("Install_Model", "Téléchargement du modèle {0}, {1} (reprise possible)", model.Label, model.SizeLabel));
                long total = Math.Max(1L, model.Bytes);
                long before = 0;
                foreach (var component in model.Components)
                {
                    if (!component.Installed)
                    {
                        _componentBase = (float)before / total;
                        _componentShare = (float)component.Bytes / total;
                        Directory.CreateDirectory(component.Dir);
                        var env = new Dictionary<string, string>
                        {
                            ["REALIFY_MODEL"] = component.Repo,
                            ["REALIFY_REVISION"] = component.Revision,
                            ["REALIFY_MODEL_DIR"] = component.Dir,
                            ["REALIFY_INCLUDE"] = component.Include,
                        };
                        await DownloadModel($"-u {script} download {pid}", env, ct);
                        component.MarkInstalled();
                    }
                    before += component.Bytes;
                }
                _componentBase = 0f;
                _componentShare = 1f;

                Volatile.Write(ref _subProgress, 1f);
                success = true;
                Debug.Log(Tag + "Environnement installé dans " + RealifyEnvironment.Root);
                return true;
            }
            catch (OperationCanceledException)
            {
                Cancelled = true;
                return false;
            }
            catch (Exception e)
            {
                string tail;
                lock (_log)
                    tail = string.Join("\n", _log.Skip(Math.Max(0, _log.Count - 40)));
                Error = $"{Step} : {e.Message}";
                Debug.LogError($"{Tag}{Error}\n{tail}");
                return false;
            }
            finally
            {
                long freed = await Task.Run(() => RealifyEnvironment.CleanTrash(!success));
                if (freed > 0)
                    Debug.Log($"{Tag}Fichiers temporaires supprimés : {RealifyEnvironment.FormatSize(freed)}");
                IsBusy = false;
                _cts.Dispose();
                _cts = null;
            }
        }

        void Begin(int index, string step)
        {
            StepIndex = index;
            Step = step;
            _detail = "";
            StepStarted = DateTime.Now;
            Volatile.Write(ref _subProgress, 0f);
        }

        void OnLine(string line)
        {
            _lastLine = DateTime.Now;
            if (RealifyMessage.TryParse(line, out var m))
            {
                if (m.type == "progress")
                    Volatile.Write(ref _subProgress, StepIndex == 4 ? _componentBase + m.value * _componentShare : m.value);
                if (!string.IsNullOrEmpty(m.text))
                    _detail = m.Text;
                if (m.type == "error" || m.type == "fatal")
                    Log(m.Text);
                return;
            }
            if (string.IsNullOrWhiteSpace(line))
                return;
            _detail = line.Trim();
            Log(line);
        }

        void Log(string line)
        {
            lock (_log)
            {
                _log.Add(line);
                if (_log.Count > 400)
                    _log.RemoveRange(0, 100);
            }
        }

        async Task Run(string exe, string args, Dictionary<string, string> extraEnv, CancellationToken ct)
        {
            int code = await RunCode(exe, args, extraEnv, ct);
            if (code != 0)
                throw new Exception(ExitMessage(code));
        }

        async Task<int> RunCode(string exe, string args, Dictionary<string, string> extraEnv, CancellationToken ct)
        {
            Log($"> {Path.GetFileName(exe)} {args}");
            var env = RealifyEnvironment.Env();
            if (extraEnv != null)
                foreach (var kv in extraEnv)
                    env[kv.Key] = kv.Value;
            return await RealifyProcess.RunAsync(exe, args, env, OnLine, OnLine, ct);
        }

        string ExitMessage(int code)
        {
            string last;
            lock (_log)
                last = _log.LastOrDefault(l => !l.StartsWith(">")) ?? "";
            return (F("Install_ExitCode", "code de sortie {0}.", code) + " " + last).Trim();
        }

        async Task DownloadModel(string args, Dictionary<string, string> env, CancellationToken ct)
        {
            for (int attempt = 1; ; attempt++)
            {
                int code;
                using (var watchdog = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    _lastLine = DateTime.Now;
                    var run = RunCode(RealifyEnvironment.PythonExe, args, env, watchdog.Token);
                    while (!run.IsCompleted)
                    {
                        await Task.WhenAny(run, Task.Delay(2000));
                        if (!run.IsCompleted && DateTime.Now - _lastLine > SilenceLimit)
                        {
                            Log($"Aucun signe de vie du téléchargement depuis {SilenceLimit.TotalSeconds:0} s : processus relancé.");
                            watchdog.Cancel();
                        }
                    }
                    try
                    {
                        code = await run;
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        code = ExitStalled;
                    }
                }
                if (code == 0)
                    return;
                bool retryable = code == ExitNetwork || code == ExitStalled || code == ExitCorrupted;
                var message = ExitMessage(code);
                if (!retryable || attempt >= MaxDownloadAttempts)
                    throw new Exception(attempt > 1 ? F("Install_AfterAttempts", "{0} (après {1} tentatives)", message, attempt) : message);
                Debug.LogWarning($"{Tag}Téléchargement interrompu ({message}) : nouvelle tentative {attempt + 1}/{MaxDownloadAttempts}, reprise là où il s'était arrêté.");
                for (int s = RetryDelaySeconds; s > 0; s--)
                {
                    _detail = F("Install_Retry", "Tentative {0}/{1} interrompue : reprise dans {2} s", attempt, MaxDownloadAttempts, s);
                    await Task.Delay(1000, ct);
                }
            }
        }

        async Task InstallUv(CancellationToken ct)
        {
            var dir = Path.GetDirectoryName(RealifyEnvironment.UvExe);
            Directory.CreateDirectory(dir);
            var zip = RealifyEnvironment.UvZip;
            using (var req = UnityWebRequest.Get(RealifyEnvironment.UvUrl))
            {
                req.downloadHandler = new DownloadHandlerFile(zip) { removeFileOnAbort = true };
                var op = req.SendWebRequest();
                while (!op.isDone)
                {
                    if (ct.IsCancellationRequested)
                    {
                        req.Abort();
                        ct.ThrowIfCancellationRequested();
                    }
                    Volatile.Write(ref _subProgress, req.downloadProgress * 0.9f);
                    await Task.Delay(100);
                }
                if (req.result != UnityWebRequest.Result.Success)
                    throw new Exception(req.error);
            }
            await Run("tar", $"-xf {RealifyProcess.Quote(zip)} -C {RealifyProcess.Quote(dir)}", null, ct);
            RealifyEnvironment.TryDelete(zip);
            if (!File.Exists(RealifyEnvironment.UvExe))
                throw new FileNotFoundException(T("Install_UvMissing", "uv.exe absent de l'archive téléchargée."));
        }
    }
}
