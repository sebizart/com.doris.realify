using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Debug = UnityEngine.Debug;
using static Doris.Realify.RealifyText;

namespace Doris.Realify
{
    public class RealifyResult
    {
        public bool success;
        public bool cancelled;
        public string outputPath;
        public string error;
        public string info;
        public float seconds;
    }

    public struct RealifyPhase
    {
        public string key;
        public DateTime at;
        public float value;
        public string text;
    }

    [Serializable]
    public class RealifyEffects
    {
        public int chroma;
        public int vignette;
        public int halo;
    }

    [Serializable]
    class RealifyJob
    {
        public int id;
        public string input;
        public string output;
        public string prompt;
        public int seed;
        public int gen_width;
        public int gen_height;
        public int out_width;
        public int out_height;
        public string upscale;
        public int fidelity;
        public string meta;
        public string[] keywords;
        public RealifyEffects effects;
        public int steps;
        public float guidance;
    }

    public sealed class RealifyServer
    {
        const string Tag = "[Realify] ";

        public static RealifyServer Instance { get; } = new RealifyServer();

        readonly object _lock = new object();
        readonly List<string> _stderr = new List<string>();
        readonly List<RealifyPhase> _phases = new List<RealifyPhase>();
        Process _process;
        TaskCompletionSource<bool> _ready;
        TaskCompletionSource<RealifyResult> _job;
        int _jobId;
        volatile string _status = "";
        volatile string _device = "";
        float _progress;

        public bool IsRunning => _process != null && !_process.HasExited;
        public bool IsReady => IsRunning && _ready != null && _ready.Task.IsCompleted && _ready.Task.Result;
        public RealifyModel LoadedModel { get; private set; }
        public bool IsReadyFor(RealifyModel model) => IsReady && IsLoaded(model);

        string _script;

        bool ScriptChanged() => _script != null && _script != RealifyEnvironment.ScriptText();

        public bool IsLoaded(RealifyModel model) => LoadedModel != null && model != null && LoadedModel.Id == model.Id && LoadedModel.Main.Revision == model.Main.Revision;
        public bool IsBusy => _job != null && !_job.Task.IsCompleted;
        public string Status => _status;
        public string Device => _device;
        public float Progress => Volatile.Read(ref _progress);
        const int BrokenEnvironmentExit = 10;

        public bool EnvironmentBroken { get; set; }
        public DateTime LastActivity { get; private set; } = DateTime.Now;
        public TimeSpan Idle => DateTime.Now - LastActivity;

        public bool StopIfIdle(TimeSpan limit)
        {
            if (!IsReady || IsBusy || Idle < limit)
                return false;
            Debug.Log(Tag + "Modèle déchargé après inactivité : mémoire libérée.");
            Stop();
            return true;
        }

        RealifyServer()
        {
            Application.quitting += Stop;
            AppDomain.CurrentDomain.DomainUnload += (_, __) => Stop();
        }

        public void Stop()
        {
            Process p;
            lock (_lock)
            {
                p = _process;
                _process = null;
            }
            if (p == null)
                return;
            try
            {
                if (!p.HasExited)
                    p.StandardInput.Close();
            }
            catch (InvalidOperationException)
            {
            }
            catch (System.IO.IOException)
            {
            }
            RealifyProcess.Kill(p);
            p.Dispose();
            Fail(T("Server_Stopped", "Serveur arrêté."), true);
            _ready?.TrySetResult(false);
            _device = "";
        }

        public async Task<RealifyResult> RenderAsync(RealifyModel model, string meta, string[] keywords, string input, string output, string prompt, int seed, int fidelity, Vector2Int generation, Vector2Int target, bool aiUpscale, RealifyEffects effects, CancellationToken ct = default)
        {
            if (IsBusy)
                return new RealifyResult { error = T("Server_Busy", "Un rendu est déjà en cours.") };
            _job = new TaskCompletionSource<RealifyResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            var job = _job;
            Volatile.Write(ref _progress, 0f);
            lock (_phases)
                _phases.Clear();
            using (ct.Register(() =>
            {
                job.TrySetResult(new RealifyResult { cancelled = true });
                Stop();
            }))
            {
                try
                {
                    if (IsRunning && (!IsLoaded(model) || ScriptChanged()))
                        Stop();
                    if (!IsRunning)
                        Start(model);
                    _status = T("Server_Loading", "Chargement du modèle (une fois par session)");
                    if (!await _ready.Task)
                        return job.Task.IsCompleted ? await job.Task : new RealifyResult { error = LastError(T("Server_DiedAtStart", "Le serveur Python s'est arrêté au démarrage.")) };
                    if (job.Task.IsCompleted)
                        return await job.Task;

                    var payload = new RealifyJob
                    {
                        id = ++_jobId,
                        input = input,
                        output = output,
                        prompt = prompt,
                        seed = seed,
                        gen_width = generation.x,
                        gen_height = generation.y,
                        out_width = target.x,
                        out_height = target.y,
                        upscale = aiUpscale ? "ai" : "lanczos",
                        fidelity = fidelity,
                        meta = meta ?? "",
                        keywords = keywords ?? Array.Empty<string>(),
                        effects = effects ?? new RealifyEffects(),
                        steps = model.Steps,
                        guidance = model.Guidance,
                    };
                    _status = T("Server_Sending", "Envoi de la vue");
                    await Task.Run(() =>
                    {
                        lock (_lock)
                        {
                            _process.StandardInput.WriteLine(Ascii(JsonUtility.ToJson(payload)));
                            _process.StandardInput.Flush();
                        }
                    });
                    return await job.Task;
                }
                catch (Exception e)
                {
                    if (job.Task.IsCompleted)
                        return await job.Task;
                    Debug.LogException(e);
                    return new RealifyResult { error = e.Message };
                }
            }
        }

        void Start(RealifyModel model)
        {
            LoadedModel = model;
            _script = RealifyEnvironment.WriteScript();
            if (!RealifyEnvironment.Installer.IsBusy)
                RealifyEnvironment.KillOrphans();
            lock (_stderr)
                _stderr.Clear();
            _ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            AddPhase("start", 0f, T("Server_Starting", "Démarrage de Python et de PyTorch"));
            var env = RealifyEnvironment.Env();
            env["HF_HUB_OFFLINE"] = "1";
            env["PYTORCH_CUDA_ALLOC_CONF"] = "expandable_segments:True";
            env["REALIFY_MODEL_DIR"] = model.Main.Dir;
            var args = $"-u {RealifyProcess.Quote(RealifyEnvironment.ScriptPath)} serve {Process.GetCurrentProcess().Id}";
            LastActivity = DateTime.Now;
            var p = RealifyProcess.Start(RealifyEnvironment.PythonExe, args, env, OnOutput, OnError, true);
            p.Exited += (_, __) => OnExited(p);
            lock (_lock)
                _process = p;
        }

        void OnExited(Process p)
        {
            lock (_lock)
            {
                if (!ReferenceEquals(_process, p))
                    return;
                _process = null;
            }
            int code = -1;
            try
            {
                p.WaitForExit();
                code = p.ExitCode;
            }
            catch (InvalidOperationException)
            {
            }
            var error = LastError(T("Server_Died", "Le serveur Python s'est arrêté."));
            if (code == BrokenEnvironmentExit)
            {
                RealifyEnvironment.InvalidatePackages();
                error = T("Server_EnvBroken", "Environnement Python incomplet : cliquez sur « Reprendre l'installation » pour le réparer.");
                EnvironmentBroken = true;
            }
            Debug.LogError(Tag + error + "\n" + StderrTail(40));
            _ready?.TrySetResult(false);
            Fail(error, false);
            _device = "";
        }

        void OnOutput(string line)
        {
            if (!RealifyMessage.TryParse(line, out var m))
                return;
            switch (m.type)
            {
                case "status":
                    _status = m.Text;
                    break;
                case "phase":
                    AddPhase(m.phase, m.value, m.Text);
                    if (!string.IsNullOrEmpty(m.text))
                        _status = m.Text;
                    break;
                case "progress":
                    Volatile.Write(ref _progress, m.value);
                    if (!string.IsNullOrEmpty(m.text))
                        _status = m.Text;
                    break;
                case "ready":
                    _device = m.Text;
                    _status = T("Server_Loaded", "Modèle chargé");
                    _ready?.TrySetResult(true);
                    break;
                case "done":
                    Volatile.Write(ref _progress, 1f);
                    LastActivity = DateTime.Now;
                    _job?.TrySetResult(new RealifyResult { success = true, outputPath = m.output, seconds = m.seconds, info = m.Text });
                    break;
                case "error":
                    Fail(m.Text, false);
                    break;
                case "fatal":
                    lock (_stderr)
                        _stderr.Add(m.text);
                    break;
            }
        }

        void AddPhase(string key, float value, string text)
        {
            if (string.IsNullOrEmpty(key))
                return;
            lock (_phases)
                _phases.Add(new RealifyPhase { key = key, at = DateTime.Now, value = value, text = text });
        }

        public void DrainPhases(List<RealifyPhase> into)
        {
            lock (_phases)
            {
                into.AddRange(_phases);
                _phases.Clear();
            }
        }

        void OnError(string line)
        {
            if (string.IsNullOrWhiteSpace(line))
                return;
            lock (_stderr)
            {
                _stderr.Add(line);
                if (_stderr.Count > 300)
                    _stderr.RemoveRange(0, 100);
            }
        }

        void Fail(string error, bool cancelled)
        {
            LastActivity = DateTime.Now;
            _job?.TrySetResult(new RealifyResult { error = error, cancelled = cancelled });
        }

        string LastError(string fallback)
        {
            lock (_stderr)
            {
                var line = _stderr.LastOrDefault(l => !l.StartsWith(" ") && !l.StartsWith("Traceback"));
                return string.IsNullOrEmpty(line) ? fallback : line.Trim();
            }
        }

        string StderrTail(int count)
        {
            lock (_stderr)
                return string.Join("\n", _stderr.Skip(Math.Max(0, _stderr.Count - count)));
        }

        static string Ascii(string json)
        {
            var sb = new StringBuilder(json.Length);
            foreach (var c in json)
            {
                if (c < 128)
                    sb.Append(c);
                else
                    sb.Append("\\u").Append(((int)c).ToString("x4"));
            }
            return sb.ToString();
        }
    }
}
