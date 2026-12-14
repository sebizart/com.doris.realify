using System;
using System.Collections.Generic;
using UnityEngine;
using static Doris.Realify.RealifyText;

namespace Doris.Realify
{
    public enum RealifyStepState
    {
        Pending,
        Active,
        Done,
        Skipped,
    }

    public sealed class RealifyStep
    {
        public string Key;
        public string Label;
        public string Detail = "";
        public RealifyStepState State;
        public bool Hidden;
        public float Fraction;
        public float Expected;
        public string TimingKey;
        public DateTime Start;
        public DateTime End;

        public float Seconds(DateTime now) => (float)((State == RealifyStepState.Active ? now : End) - Start).TotalSeconds;
    }

    public sealed class RealifyTimeline
    {
        public readonly List<RealifyStep> Steps = new List<RealifyStep>();
        public readonly DateTime Started;
        public readonly bool ModelWasLoaded;
        public readonly bool HasHistory;
        float _shown;

        public RealifyTimeline(RealifyModel model, bool modelLoaded, Vector2Int target, bool upscale, bool aiUpscale, DateTime started)
        {
            Started = started;
            ModelWasLoaded = modelLoaded;
            var m = model.TimingId + ".";
            Add("capture", T("Step_Capture", "Capture de la vue"), "capture");
            Add("start", T("Step_Start", "Démarrage de Python"), "start");
            Add("load", F("Step_Load", "Chargement de {0} en mémoire", model.Label), m + "load");
            Add("prompt", T("Step_Prompt", "Lecture de la vue et des consignes"), m + (modelLoaded ? "prompt" : "prompt_first"));
            Add("denoise", T("Step_Denoise", "Création de l'image"), m + "denoise");
            Add("decode", T("Step_Decode", "Décodage de l'image"), m + "decode");
            Add("upscale", F("Step_Upscale", "Agrandissement à {0} × {1}", target.x, target.y), aiUpscale ? "upscale_ai" : "upscale_fast");
            Add("finalize", T("Step_Finalize", "Enregistrement"), "finalize");
            if (!upscale)
            {
                Find("upscale").State = RealifyStepState.Skipped;
                Find("upscale").Hidden = true;
            }
            if (modelLoaded)
            {
                Find("start").State = RealifyStepState.Skipped;
                Find("start").Hidden = true;
                Find("load").State = RealifyStepState.Skipped;
                Find("load").Label = T("Step_Loaded", "Modèle déjà chargé");
            }
            HasHistory = RealifyTimings.Has(m + "denoise");
            var capture = Find("capture");
            capture.State = RealifyStepState.Active;
            capture.Start = started;
        }

        void Add(string key, string label, string timingKey)
        {
            Steps.Add(new RealifyStep { Key = key, Label = label, TimingKey = timingKey, Expected = RealifyTimings.Expected(timingKey) });
        }

        public RealifyStep Find(string key) => Steps.Find(s => s.Key == key);

        public RealifyStep Active => Steps.Find(s => s.State == RealifyStepState.Active);

        public void Enter(string key, DateTime at, float fraction, string detail)
        {
            int target = Steps.FindIndex(s => s.Key == key);
            if (target < 0)
                return;
            for (int i = 0; i < target; i++)
                Close(Steps[i], at);
            var step = Steps[target];
            if (step.State != RealifyStepState.Active)
            {
                step.State = RealifyStepState.Active;
                step.Start = at;
            }
            step.Fraction = Mathf.Clamp01(fraction);
            if (!string.IsNullOrEmpty(detail))
                step.Detail = detail;
        }

        void Close(RealifyStep step, DateTime at)
        {
            if (step.State == RealifyStepState.Active)
            {
                step.State = RealifyStepState.Done;
                step.End = at;
                step.Fraction = 1f;
            }
            else if (step.State == RealifyStepState.Pending)
            {
                step.State = RealifyStepState.Done;
                step.Start = at;
                step.End = at;
                step.Fraction = 1f;
            }
        }

        public void Complete(DateTime at)
        {
            foreach (var s in Steps)
                Close(s, at);
            foreach (var s in Steps)
                if (s.State == RealifyStepState.Done && s.Key != "capture")
                    RealifyTimings.Record(s.TimingKey, s.Seconds(at));
            RealifyTimings.Save();
        }

        public float Elapsed(DateTime now) => (float)(now - Started).TotalSeconds;

        public float Remaining(DateTime now)
        {
            float remaining = 0f;
            foreach (var s in Steps)
            {
                if (s.State == RealifyStepState.Pending)
                {
                    remaining += s.Expected;
                }
                else if (s.State == RealifyStepState.Active)
                {
                    float spent = s.Seconds(now);
                    float estimate = s.Expected;
                    if (s.Fraction > 0.01f)
                        estimate = Mathf.Lerp(s.Expected, spent / s.Fraction, s.Fraction);
                    remaining += Mathf.Max(0f, estimate - spent);
                }
            }
            return remaining;
        }

        public bool Overrun(DateTime now)
        {
            var a = Active;
            return a != null && a.Seconds(now) > a.Expected * 1.5f + 5f;
        }

        public float Overall(DateTime now)
        {
            float elapsed = Elapsed(now);
            float remaining = Remaining(now);
            float value = elapsed + remaining > 0f ? elapsed / (elapsed + remaining) : 0f;
            _shown = Mathf.Max(_shown, Mathf.Min(value, 0.99f));
            return _shown;
        }
    }

    public static class RealifyTimings
    {
        const string PrefsKey = "Doris.Realify.Timings";

        static readonly Dictionary<string, float> Defaults = new Dictionary<string, float>
        {
            ["start"] = 10f,
            ["flux.load"] = 5f,
            ["flux.prompt_first"] = 18f,
            ["flux.prompt"] = 1.5f,
            ["flux.denoise"] = 11f,
            ["flux.decode"] = 3f,
            ["upscale_ai"] = 8f,
            ["upscale_fast"] = 1f,
            ["finalize"] = 2f,
        };

        [Serializable]
        class Store
        {
            public List<string> keys = new List<string>();
            public List<float> values = new List<float>();
        }

        static Dictionary<string, float> _measured;

        static Dictionary<string, float> Measured
        {
            get
            {
                if (_measured != null)
                    return _measured;
                _measured = new Dictionary<string, float>();
                var store = JsonUtility.FromJson<Store>(PlayerPrefs.GetString(PrefsKey, "{}")) ?? new Store();
                for (int i = 0; i < Mathf.Min(store.keys.Count, store.values.Count); i++)
                    _measured[store.keys[i]] = store.values[i];
                return _measured;
            }
        }

        public static bool Has(string key) => Measured.ContainsKey(key);

        public static float Expected(string key)
        {
            if (Measured.TryGetValue(key, out var v))
                return v;
            if (Defaults.TryGetValue(key, out var d))
                return d;
            var dot = key.IndexOf('.');
            if (dot > 0 && Defaults.TryGetValue("flux" + key.Substring(dot), out d))
                return d;
            return 2f;
        }

        public static void Record(string key, float seconds)
        {
            if (seconds <= 0f || float.IsNaN(seconds))
                return;
            Measured[key] = Measured.TryGetValue(key, out var old) ? Mathf.Lerp(old, seconds, 0.5f) : seconds;
        }

        public static void Save()
        {
            var store = new Store();
            foreach (var kv in Measured)
            {
                store.keys.Add(kv.Key);
                store.values.Add(kv.Value);
            }
            PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(store));
            PlayerPrefs.Save();
        }
    }
}
