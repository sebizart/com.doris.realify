using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using static Doris.Realify.RealifyText;

namespace Doris.Realify
{
    public sealed class RealifyComponent
    {
        public string Repo;
        public string Revision;
        public string Folder;
        public string Include;
        public long Bytes;
        public string LegacyMarker;

        public string Dir => Path.Combine(RealifyEnvironment.Root, Folder);
        public string Stamp => Repo + "@" + Revision;
        string Marker => Path.Combine(Dir, ".realify-ok");

        public bool Installed
        {
            get
            {
                if (!Directory.Exists(Dir))
                    return false;
                if (Read(Marker) == Stamp)
                    return true;
                return LegacyMarker != null && Read(Path.Combine(RealifyEnvironment.Root, LegacyMarker)) == Stamp;
            }
        }

        public void MarkInstalled() => File.WriteAllText(Marker, Stamp);

        static string Read(string path)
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
    }

    public sealed class RealifyModel
    {
        public string Id;
        public string Label;
        public string Summary;
        public string License;
        public bool BuiltIn;
        public bool Distilled = true;
        public bool Tested;
        public RealifyComponent[] Components;

        public long Bytes => Components.Sum(c => c.Bytes);
        public bool Installed => Components.All(c => c.Installed);
        public bool Started => Components.Any(c => Directory.Exists(c.Dir));
        public string SizeLabel => RealifyEnvironment.FormatSize(Bytes);
        public RealifyComponent Main => Components[0];
        public int Steps => Distilled ? 4 : 28;
        public float Guidance => Distilled ? 1f : 4f;
        public string TimingId => BuiltIn ? "flux" : "hf_" + Id.Replace('.', '_').Replace('/', '_');
    }

    public static class RealifyModels
    {
        public const string FluxInclude = "model_index.json;scheduler/*;text_encoder/*;tokenizer/*;transformer/*;vae/*";

        public static readonly RealifyModel Flux = new RealifyModel
        {
            Id = "flux",
            Label = "FLUX.2 klein 4B · SDNQ 4 bits",
            Summary = "Disty0 · " + T("Model_Default", "par défaut") + " · " + T("Model_Tested", "testé") + " · ≈ 15 s / image",
            License = "apache-2.0",
            BuiltIn = true,
            Tested = true,
            Components = new[]
            {
                new RealifyComponent
                {
                    Repo = "Disty0/FLUX.2-klein-4B-SDNQ-4bit-dynamic",
                    Revision = "45e9cc76cb70f84473ce5c6c2e2282d0ef3c6ecd",
                    Folder = "model",
                    Include = FluxInclude,
                    Bytes = 5_476_000_000,
                    LegacyMarker = "model.ok",
                },
            },
        };

        public static readonly string[] LegacyFolders = { "models/sdxl", "models/sdxl-depth", "models/qwen-edit" };

        [Serializable]
        class Entry
        {
            public string repo;
            public string revision;
            public string license;
            public long bytes;
            public bool distilled = true;
            public bool tested;
        }

        [Serializable]
        class Store
        {
            public List<Entry> models = new List<Entry>();
        }

        static string RegistryPath => Path.Combine(RealifyEnvironment.ModelsDir, "realify-models.json");

        static Store _store;

        static Store Registry
        {
            get
            {
                if (_store != null)
                    return _store;
                try
                {
                    _store = File.Exists(RegistryPath) ? JsonUtility.FromJson<Store>(File.ReadAllText(RegistryPath)) : null;
                }
                catch (Exception)
                {
                    _store = null;
                }
                _store ??= new Store();
                _store.models ??= new List<Entry>();
                return _store;
            }
        }

        static void Save()
        {
            Directory.CreateDirectory(RealifyEnvironment.ModelsDir);
            File.WriteAllText(RegistryPath, JsonUtility.ToJson(Registry, true));
        }

        public static string FolderFor(string repo) => "models/hf/" + repo.Replace("/", "--");

        static RealifyModel Build(Entry e) => new RealifyModel
        {
            Id = e.repo,
            Label = e.repo,
            Summary = (e.tested ? T("Model_Tested", "testé") : T("Model_Untested", "non testé")) + " · " + (e.distilled ? T("Model_Distilled", "4 étapes") : T("Model_BaseSlow", "base, 28 étapes (lent)")),
            License = e.license,
            Distilled = e.distilled,
            Tested = e.tested,
            Components = new[]
            {
                new RealifyComponent
                {
                    Repo = e.repo,
                    Revision = e.revision,
                    Folder = FolderFor(e.repo),
                    Include = FluxInclude,
                    Bytes = e.bytes,
                },
            },
        };

        public static RealifyModel[] All => new[] { Flux }.Concat(Registry.models.Select(Build)).ToArray();

        public static RealifyModel Get(string id) => Array.Find(All, m => m.Id == id) ?? Flux;

        public static bool IsBuiltInRepo(string repo) => string.Equals(repo, Flux.Main.Repo, StringComparison.OrdinalIgnoreCase);

        public static RealifyModel Register(string repo, string revision, long bytes, bool distilled, string license)
        {
            if (IsBuiltInRepo(repo))
                return Flux;
            var e = Registry.models.Find(x => string.Equals(x.repo, repo, StringComparison.OrdinalIgnoreCase));
            if (e == null)
            {
                e = new Entry { repo = repo };
                Registry.models.Add(e);
            }
            if (e.revision != revision)
                e.tested = false;
            e.revision = revision;
            e.bytes = bytes;
            e.distilled = distilled;
            e.license = license;
            Save();
            return Get(repo);
        }

        public static void MarkTested(RealifyModel model)
        {
            if (model == null || model.BuiltIn)
                return;
            var e = Registry.models.Find(x => x.repo == model.Id);
            if (e == null || e.tested)
                return;
            e.tested = true;
            Save();
        }

        public static long Uninstall(RealifyModel model)
        {
            long freed = 0;
            foreach (var c in model.Components)
            {
                freed += RealifyEnvironment.TryDelete(c.Dir);
                if (c.LegacyMarker != null)
                    RealifyEnvironment.TryDelete(Path.Combine(RealifyEnvironment.Root, c.LegacyMarker));
            }
            if (!model.BuiltIn)
            {
                Registry.models.RemoveAll(x => x.repo == model.Id);
                Save();
            }
            return freed;
        }

        public static long LegacyBytes()
        {
            long total = 0;
            foreach (var f in LegacyFolders)
            {
                var dir = Path.Combine(RealifyEnvironment.Root, f);
                if (!Directory.Exists(dir))
                    continue;
                try
                {
                    total += new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(x => x.Length);
                }
                catch (IOException)
                {
                }
            }
            return total;
        }

        public static long DeleteLegacy() => LegacyFolders.Sum(f => RealifyEnvironment.TryDelete(Path.Combine(RealifyEnvironment.Root, f)));
    }
}
