using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using static Doris.Realify.RealifyText;

namespace Doris.Realify
{
    public sealed class RealifyHubModel
    {
        public string Repo;
        public string Sha;
        public string License;
        public long Downloads;
        public DateTime Created;
        public DateTime Modified;
        public long Bytes;
        public long LargestPart;
        public bool Distilled = true;
        public bool Compatible;
        public string Reason;
        public string Quantization;

        public string DateLabel => (Modified > Created ? Modified : Created).ToString("MMM yyyy", Culture);

        public string LicenseLabel => string.IsNullOrEmpty(License) ? T("License_Unknown", "licence non précisée")
            : License == "apache-2.0" ? "Apache 2.0"
            : License == "mit" ? "MIT"
            : License.Contains("non-commercial") || License.EndsWith("-nc") ? T("License_NonCommercial", "licence non commerciale")
            : License == "other" ? T("License_Other", "licence spécifique (voir la page)")
            : F("License_Named", "licence {0}", License);

        public string DownloadsLabel => Downloads >= 1_000_000 ? F("Downloads_M", "{0} M téléch.", (Downloads / 1_000_000f).ToString("0.#", Culture))
            : Downloads >= 1000 ? F("Downloads_K", "{0} k téléch.", Downloads / 1000)
            : F("Downloads_N", "{0} téléch.", Downloads);
    }

    public static class RealifyHub
    {
        public const string Endpoint = "https://huggingface.co";
        public const string PipelineClass = "Flux2KleinPipeline";

        static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };

        static RealifyHub()
        {
            Http.DefaultRequestHeaders.UserAgent.ParseAdd("DorisRealify/1.0");
        }

        public static string NormalizeRepo(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return null;
            var text = input.Trim();
            var m = Regex.Match(text, @"huggingface\.co/(?:models/)?([A-Za-z0-9][\w.\-]*/[\w.\-]+)");
            if (m.Success)
                text = m.Groups[1].Value;
            text = text.Trim('/');
            return Regex.IsMatch(text, @"^[A-Za-z0-9][\w.\-]*/[\w.\-]+$") ? text : null;
        }

        public static async Task<List<RealifyHubModel>> SearchAsync(bool recent, int limit, CancellationToken ct)
        {
            var sort = recent ? "lastModified" : "downloads";
            var url = $"{Endpoint}/api/models?filter=diffusers:{PipelineClass}&sort={sort}&direction=-1&limit={limit}";
            var list = await GetJson(url, ct) as List<object> ?? new List<object>();
            var result = new List<RealifyHubModel>();
            foreach (var o in list.OfType<Dictionary<string, object>>())
            {
                var repo = Str(o, "id");
                if (repo == null || RealifyModels.IsBuiltInRepo(repo))
                    continue;
                result.Add(new RealifyHubModel
                {
                    Repo = repo,
                    Downloads = Long(o, "downloads"),
                    Created = Date(o, "createdAt"),
                    Modified = Date(o, "lastModified"),
                });
            }
            return result;
        }

        public static async Task<RealifyHubModel> InspectAsync(string repo, CancellationToken ct)
        {
            var model = new RealifyHubModel { Repo = repo };
            Dictionary<string, object> info;
            try
            {
                info = await GetJson($"{Endpoint}/api/models/{repo}?blobs=true", ct) as Dictionary<string, object>;
            }
            catch (HttpRequestException e) when (e.Message.Contains("404") || e.Message.Contains("401"))
            {
                return Fail(model, T("Hub_NotFound", "modèle introuvable sur Hugging Face"));
            }
            if (info == null)
                return Fail(model, T("Hub_BadResponse", "réponse Hugging Face illisible"));
            model.Sha = Str(info, "sha");
            model.Downloads = Long(info, "downloads");
            model.Created = Date(info, "createdAt");
            model.Modified = Date(info, "lastModified");
            model.License = Str(info.TryGetValue("cardData", out var card) ? card as Dictionary<string, object> : null, "license")
                ?? (info.TryGetValue("tags", out var tags) && tags is List<object> tl
                    ? tl.OfType<string>().FirstOrDefault(t => t.StartsWith("license:"))?.Substring(8)
                    : null);
            var gated = info.TryGetValue("gated", out var g) ? g : null;
            if (gated is string || (gated is bool gb && gb))
                return Fail(model, T("Hub_Gated", "accès restreint (compte Hugging Face requis)"));
            if (info.TryGetValue("private", out var pr) && pr is bool pb && pb)
                return Fail(model, T("Hub_Private", "modèle privé"));
            if (string.IsNullOrEmpty(model.Sha))
                return Fail(model, T("Hub_NoRevision", "révision introuvable"));

            var files = (info.TryGetValue("siblings", out var sib) ? sib as List<object> : null)?.OfType<Dictionary<string, object>>()
                .Select(f => (name: Str(f, "rfilename"), size: Long(f, "size")))
                .Where(f => f.name != null).ToList() ?? new List<(string name, long size)>();
            var patterns = RealifyModels.FluxInclude.Split(';');
            var wanted = files.Where(f => patterns.Any(p => Glob(f.name, p))).ToList();
            model.Bytes = wanted.Sum(f => f.size);
            model.LargestPart = wanted.Where(f => f.name.EndsWith(".safetensors"))
                .GroupBy(f => f.name.Contains("/") ? f.name.Substring(0, f.name.IndexOf('/')) : f.name)
                .Select(g => g.Sum(f => f.size)).DefaultIfEmpty(0).Max();
            if (model.Bytes < 1_000_000_000)
                return Fail(model, T("Hub_TooSmall", "modèle de test ou incomplet (moins de 1 Go)"));
            if (!files.Any(f => f.name == "model_index.json"))
                return Fail(model, T("Hub_NotDiffusers", "pas au format diffusers"));
            foreach (var part in new[] { "transformer/", "text_encoder/", "vae/" })
                if (!wanted.Any(f => f.name.StartsWith(part) && f.name.EndsWith(".safetensors")))
                    return Fail(model, F("Hub_NoWeights", "dossier {0} sans poids .safetensors", part.TrimEnd('/')));

            var index = await GetJson($"{Endpoint}/{repo}/resolve/{model.Sha}/model_index.json", ct) as Dictionary<string, object>;
            var cls = Str(index, "_class_name");
            if (cls != PipelineClass)
                return Fail(model, F("Hub_WrongClass", "type {0}, pas FLUX.2 klein", cls ?? T("Hub_Unknown", "inconnu")));
            model.Distilled = index.TryGetValue("is_distilled", out var d) && d is bool db && db;

            var config = await GetJson($"{Endpoint}/{repo}/resolve/{model.Sha}/transformer/config.json", ct) as Dictionary<string, object>;
            var quant = config != null && config.TryGetValue("quantization_config", out var q) ? q as Dictionary<string, object> : null;
            model.Quantization = Str(quant, "quant_method");
            if (model.Quantization != null && model.Quantization != "sdnq")
                return Fail(model, F("Hub_Quantization", "format {0} non pris en charge", model.Quantization));
            model.Compatible = true;
            return model;
        }

        static RealifyHubModel Fail(RealifyHubModel model, string reason)
        {
            model.Compatible = false;
            model.Reason = reason;
            return model;
        }

        public static bool Glob(string name, string pattern)
        {
            var rx = "^" + Regex.Escape(pattern).Replace(@"\*", ".*").Replace(@"\?", ".") + "$";
            return Regex.IsMatch(name, rx);
        }

        static async Task<object> GetJson(string url, CancellationToken ct)
        {
            using var response = await Http.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException($"{(int)response.StatusCode} {response.ReasonPhrase}");
            var text = await response.Content.ReadAsStringAsync();
            return Json.Parse(text);
        }

        static string Str(Dictionary<string, object> o, string key) =>
            o != null && o.TryGetValue(key, out var v) ? v as string : null;

        static long Long(Dictionary<string, object> o, string key) =>
            o != null && o.TryGetValue(key, out var v) && v is double n ? (long)n : 0;

        static DateTime Date(Dictionary<string, object> o, string key) =>
            DateTime.TryParse(Str(o, key), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var t) ? t : DateTime.MinValue;

        static class Json
        {
            public static object Parse(string text)
            {
                int i = 0;
                var value = Value(text, ref i);
                return value;
            }

            static void Skip(string s, ref int i)
            {
                while (i < s.Length && char.IsWhiteSpace(s[i]))
                    i++;
            }

            static object Value(string s, ref int i)
            {
                Skip(s, ref i);
                if (i >= s.Length)
                    return null;
                switch (s[i])
                {
                    case '{':
                        return Obj(s, ref i);
                    case '[':
                        return Arr(s, ref i);
                    case '"':
                        return Text(s, ref i);
                    case 't':
                        i += 4;
                        return true;
                    case 'f':
                        i += 5;
                        return false;
                    case 'n':
                        i += 4;
                        return null;
                    default:
                        return Num(s, ref i);
                }
            }

            static Dictionary<string, object> Obj(string s, ref int i)
            {
                var d = new Dictionary<string, object>();
                i++;
                while (true)
                {
                    Skip(s, ref i);
                    if (i >= s.Length)
                        return d;
                    if (s[i] == '}')
                    {
                        i++;
                        return d;
                    }
                    if (s[i] == ',')
                    {
                        i++;
                        continue;
                    }
                    var key = Text(s, ref i);
                    Skip(s, ref i);
                    if (i < s.Length && s[i] == ':')
                        i++;
                    d[key] = Value(s, ref i);
                }
            }

            static List<object> Arr(string s, ref int i)
            {
                var l = new List<object>();
                i++;
                while (true)
                {
                    Skip(s, ref i);
                    if (i >= s.Length)
                        return l;
                    if (s[i] == ']')
                    {
                        i++;
                        return l;
                    }
                    if (s[i] == ',')
                    {
                        i++;
                        continue;
                    }
                    l.Add(Value(s, ref i));
                }
            }

            static string Text(string s, ref int i)
            {
                var sb = new StringBuilder();
                i++;
                while (i < s.Length && s[i] != '"')
                {
                    if (s[i] == '\\' && i + 1 < s.Length)
                    {
                        i++;
                        switch (s[i])
                        {
                            case 'n': sb.Append('\n'); break;
                            case 't': sb.Append('\t'); break;
                            case 'r': sb.Append('\r'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'u':
                                if (i + 4 < s.Length)
                                {
                                    sb.Append((char)Convert.ToInt32(s.Substring(i + 1, 4), 16));
                                    i += 4;
                                }
                                break;
                            default: sb.Append(s[i]); break;
                        }
                    }
                    else
                        sb.Append(s[i]);
                    i++;
                }
                i++;
                return sb.ToString();
            }

            static object Num(string s, ref int i)
            {
                int start = i;
                while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0)
                    i++;
                if (i == start)
                {
                    i++;
                    return null;
                }
                return double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : 0d;
            }
        }
    }
}
