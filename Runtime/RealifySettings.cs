using System;
using System.IO;
using System.Text;
using UnityEngine;
using static Doris.Realify.RealifyText;

namespace Doris.Realify
{
    [Serializable]
    public class RealifySettings
    {
        const string PrefsKey = "Doris.Realify.Settings.v2";

        public const int GenerationPixels = 1024 * 1024;

        public static string[] TimeLabels => new[] { T("Time_Morning", "Matin"), T("Time_Day", "Jour"), T("Time_Afternoon", "Après-midi"), T("Time_Sunset", "Coucher de soleil"), T("Time_Night", "Nuit") };
        public static string[] WeatherLabels => new[] { T("Weather_Clear", "Dégagé"), T("Weather_Few", "Peu nuageux"), T("Weather_Cloudy", "Nuageux"), T("Weather_Overcast", "Couvert"), T("Weather_Fog", "Brouillard"), T("Weather_Rain", "Pluie"), T("Weather_Thunder", "Orage"), T("Weather_Storm", "Tempête"), T("Weather_Snow", "Neige") };
        public static string[] DetailsWeightLabels => new[] { T("Weight_Normal", "Normale"), T("Weight_Strong", "Forte") };
        public static string[] SeaLabels => new[] { T("Sea_Calm", "Calme"), T("Sea_Rough", "Agitée"), T("Sea_Swell", "Forte houle"), T("Sea_None", "Sans objet") };
        public static readonly int[] BatchCounts = { 1, 2, 4, 8 };
        public static string[] OutputLabels => new[] { T("Output_View", "Comme la vue"), "×2", "1080p", "1440p", "4K" };
        public static string[] FidelityLabels => new[] { T("Fidelity_Free", "Libre"), T("Fidelity_Balanced", "Équilibrée"), T("Fidelity_Strict", "Stricte") };
        public static string[] UpscaleLabels => new[] { T("Upscale_Fast", "Rapide (Lanczos)"), T("Upscale_Ai", "IA (Real-ESRGAN)") };
        public static string[] LookLabels => new[] { T("Look_Natural", "Photo naturelle"), T("Look_Cinematic", "Cinématographique"), T("Look_Editorial", "Reportage") };
        public static string[] LensLabels => new[] { T("Lens_24", "Grand angle 24 mm"), "35 mm", "50 mm", T("Lens_85", "Télé 85 mm") };
        public static string[] DofLabels => new[] { T("Dof_None", "Tout net"), T("Dof_Light", "Légère"), T("Dof_Strong", "Marquée") };
        public static string[] ChromaLabels => new[] { T("Chroma_None", "Aucune"), T("Chroma_Light", "Légère"), T("Chroma_Strong", "Marquée") };
        public static string[] LensFxLabels => new[] { T("LensFx_None", "Aucun"), T("LensFx_Vignette", "Vignettage"), T("LensFx_Flare", "Reflets (flare)") };
        public static string[] HaloLabels => new[] { T("Halo_None", "Aucun"), T("Halo_Light", "Léger"), T("Halo_Strong", "Marqué") };
        public const int MinFov = 20;
        public const int MaxFov = 100;
        public static string[] FocusLabels => new[] { T("Focus_Center", "Sujet au centre"), T("Focus_Foreground", "Premier plan"), T("Focus_Background", "Arrière-plan") };

        static readonly string[] LookPrompts =
        {
            "Natural documentary photograph shot on Sony A7 IV",
            "Cinematic film still shot on ARRI Alexa 35, natural color science, soft highlight roll-off",
            "Editorial news photograph shot on Canon EOS R5, crisp neutral rendering",
        };

        static readonly string[] LensPrompts =
        {
            "24mm wide-angle look",
            "35mm lens",
            "50mm lens",
            "85mm look with smooth compressed rendering",
        };

        static readonly string[] DofPrompts =
        {
            "f/11, sharp from foreground to background",
            "f/4, gentle background falloff",
            "f/1.8, strong background blur with creamy bokeh",
        };

        static readonly string[] FocusPrompts =
        {
            ", focus on the central subject",
            ", focus on the nearest foreground elements",
            ", focus on the distant background",
        };

        static readonly string[] TimePrompts =
        {
            "early morning, low warm sun, long soft shadows, light haze",
            "midday, high neutral sunlight, crisp defined shadows",
            "afternoon, warm golden sunlight, long shadows",
            "sunset, low sun on the horizon, orange and pink sky",
            "night, moonlit dark sky, the scene's existing lights glowing, clean low-light exposure",
        };

        static readonly string[] WeatherPrompts =
        {
            "clear sky",
            "mostly clear blue sky with a few small scattered white cumulus clouds, bright direct sunlight",
            "partly cloudy sky, large broken cumulus clouds with wide patches of blue sky, sunlight breaking through between the clouds",
            "fully overcast grey sky, soft diffuse light",
            "dense fog, distant objects fading into haze",
            "falling rain, wet reflective surfaces, grey sky",
            "thunderstorm, dark dramatic clouds, distant lightning, heavy rain",
            "violent storm, strong wind, heavy rain and sea spray",
            "falling snowflakes in the air, pale winter sky",
        };

        static readonly string[] SeaPrompts =
        {
            "calm sea with small ripples",
            "rough sea with choppy waves and whitecaps",
            "heavy swell with large waves, foam and spray",
            "",
        };

        static readonly string[] FidelityPrompts =
        {
            "Turn this 3D render into a realistic photograph of the same scene, keeping every object's original colors and textures.",
            "Turn this 3D render into a real photograph of the same scene, keeping every object's original colors and textures.",
            "Turn this 3D render into a real photograph of exactly the same scene, keeping every object's exact original colors, textures and markings.",
        };

        static readonly string[] PreservePrompts =
        {
            "Same composition and main subject, with the same object colors and textures.",
            "Same framing, camera angle and objects in the same places, with the same colors and textures.",
            "Identical framing, perspective and camera angle; every object keeps its exact shape, position, count, colors and textures.",
        };

        const string TextPrompt =
            "All lettering, numbers, logos and signs are reproduced exactly as in the image, sharp and legible.";

        const string Realism =
            "Only the surface realism improves: true physical material response, natural micro-detail within the existing textures, true metal and glass reflections; high dynamic range, clean noise-free image, soft bounce light, contact shadows.";

        const string UnderwaterRealism =
            "Real materials and surfaces, high dynamic range, clean noise-free image.";

        const string UnderwaterBase =
            "Underwater photograph; water color, light and visibility exactly as in the image.";

        const string SurfaceBase =
            "Waterline split exactly where it is in the image.";

        public int timeOfDay = 1;
        public int weather;
        public int weatherScale;
        public int sea;
        public int look = 1;
        public int lens = 1;
        public int dof = 1;
        public int focus;
        public bool fovFromView = true;
        public int fov = 60;
        public int chroma;
        public int lensFx;
        public int halo;
        public int output;
        public int fidelity = 2;
        public int upscale = 1;
        public bool advanced;
        public string model = "flux";
        public string promptOverride = "";
        public string details = "";
        public int detailsWeight = 1;
        public int batch;
        public int seed;
        public bool randomSeed = true;
        public bool openWhenDone = true;
        public string outputFolder = "";

        public string ResolvedOutputFolder =>
            string.IsNullOrWhiteSpace(outputFolder)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Realify")
                : outputFolder;

        [NonSerialized] public RealifyWaterState water;

        public string AutoPrompt => LongPrompt;

        int DofFor(int fid) => fid >= 2 && dof >= 2 ? 1 : Mathf.Clamp(dof, 0, DofPrompts.Length - 1);

        int EffectiveDof => DofFor(fidelity);

        public float CaptureFov => fovFromView ? 0f : Mathf.Clamp(fov, MinFov, MaxFov);

        public RealifyEffects Effects => new RealifyEffects
        {
            chroma = Mathf.Clamp(chroma, 0, ChromaLabels.Length - 1),
            vignette = lensFx == 1 ? 1 : 0,
            halo = Mathf.Clamp(halo, 0, HaloLabels.Length - 1),
        };

        public string EffectsLabel =>
            (fovFromView ? "" : F("Meta_Fov", "FOV : {0}°", CaptureFov) + " | ") +
            F("Meta_Chroma", "Aberration chromatique : {0}", ChromaLabels[Mathf.Clamp(chroma, 0, ChromaLabels.Length - 1)]) + " | " +
            F("Meta_LensFx", "Effet d'objectif : {0}", LensFxLabels[Mathf.Clamp(lensFx, 0, LensFxLabels.Length - 1)]) + " | " +
            F("Meta_Halo", "Halo : {0}", HaloLabels[Mathf.Clamp(halo, 0, HaloLabels.Length - 1)]);

        public string[] ShotKeywords(int fid) => new[]
        {
            LookLabels[Mathf.Clamp(look, 0, LookLabels.Length - 1)],
            LensLabels[Mathf.Clamp(lens, 0, LensLabels.Length - 1)],
            DofLabels[DofFor(fid)],
        };

        public string ShotLabel(int fid)
        {
            var k = ShotKeywords(fid);
            var text = F("Meta_Look", "Rendu : {0}", k[0]) + " | " + F("Meta_Lens", "Objectif : {0}", k[1]) + " | " + F("Meta_Dof", "Profondeur de champ : {0}", k[2]);
            if (DofFor(fid) > 0)
                text += " | " + F("Meta_Focus", "Mise au point : {0}", FocusLabels[Mathf.Clamp(focus, 0, FocusLabels.Length - 1)]);
            return text;
        }

        string Optics() =>
            DofPrompts[EffectiveDof] + (EffectiveDof > 0 ? FocusPrompts[Mathf.Clamp(focus, 0, FocusPrompts.Length - 1)] : "");

        string LongPrompt
        {
            get
            {
                int f = Mathf.Clamp(fidelity, 0, FidelityPrompts.Length - 1);
                var optics = Optics();
                if (HasTextEdit)
                    return EditPrompt(optics);
                var sb = new StringBuilder();
                sb.Append(Keep(FidelityPrompts[f])).Append(' ');
                if (water == RealifyWaterState.Underwater)
                {
                    sb.Append(UnderwaterBase).Append(' ');
                    sb.Append("Shot at ").Append(optics).Append(". ");
                    sb.Append(UnderwaterRealism).Append(' ');
                    sb.Append(Keep(PreservePrompts[f])).Append(' ').Append(Keep(TextPrompt));
                    return sb.ToString();
                }
                sb.Append(LookPrompts[Mathf.Clamp(look, 0, LookPrompts.Length - 1)]).Append(", ");
                sb.Append(LensPrompts[Mathf.Clamp(lens, 0, LensPrompts.Length - 1)]).Append(", ");
                sb.Append(optics);
                if (lensFx == 2)
                    sb.Append(", subtle natural lens flare from the brightest light source");
                sb.Append(". ");
                sb.Append("Lighting: ").Append(TimePrompts[Mathf.Clamp(timeOfDay, 0, TimePrompts.Length - 1)]);
                sb.Append("; weather: ").Append(WeatherPrompts[Mathf.Clamp(weather, 0, WeatherPrompts.Length - 1)]);
                var seaText = SeaPrompts[Mathf.Clamp(sea, 0, SeaPrompts.Length - 1)];
                if (seaText.Length > 0)
                    sb.Append("; ").Append(seaText);
                sb.Append(". Weather and light change only the sky and the sea; ").Append(Keep("object colors stay exactly as in the image.")).Append(' ');
                if (water == RealifyWaterState.Surface)
                    sb.Append(SurfaceBase).Append(' ');
                sb.Append(Realism).Append(' ');
                sb.Append(Keep(PreservePrompts[f])).Append(' ').Append(Keep(TextPrompt));
                return sb.ToString();
            }
        }

        public bool HasPromptOverride => advanced && !string.IsNullOrWhiteSpace(promptOverride);

        public string SimplePrompt
        {
            get
            {
                var saved = fidelity;
                fidelity = 2;
                var text = LongPrompt;
                fidelity = saved;
                return text;
            }
        }

        public string FinalPrompt
        {
            get
            {
                return WithDetails(HasPromptOverride ? promptOverride.Trim() : AutoPrompt);
            }
        }

        public string RunPrompt => advanced ? FinalPrompt : WithDetails(SimplePrompt);

        bool HasDetails => !string.IsNullOrWhiteSpace(details);

        const string TextEditPattern = @"(?i)\b(?:replace|remplace\w*|change\w*|modifi\w*)\b[^""«“]{0,80}[""«“][^""»”]+[""»”][^""«“]{0,80}?\b(?:with|by|par|to|into|en|pour)\b\s*[""«“]";

        bool HasTextEdit => HasDetails && System.Text.RegularExpressions.Regex.IsMatch(details, TextEditPattern);

        string EditPrompt(string optics)
        {
            var sb = new StringBuilder();
            sb.Append("Edit this image: change only the text as requested; the new lettering uses the same font style, size, color, alignment and position on the same surface as the old text, sharp and legible. ");
            sb.Append("Everything else stays the same scene, framing, objects and colors, turned into a real photograph");
            if (water == RealifyWaterState.Underwater)
                return sb.Append(" taken underwater, shot at ").Append(optics).Append('.').ToString();
            sb.Append(", shot at ").Append(optics).Append(". ");
            sb.Append("Lighting: ").Append(TimePrompts[Mathf.Clamp(timeOfDay, 0, TimePrompts.Length - 1)]);
            sb.Append("; weather: ").Append(WeatherPrompts[Mathf.Clamp(weather, 0, WeatherPrompts.Length - 1)]);
            var seaText = SeaPrompts[Mathf.Clamp(sea, 0, SeaPrompts.Length - 1)];
            if (seaText.Length > 0)
                sb.Append("; ").Append(seaText);
            return sb.Append('.').ToString();
        }

        string Keep(string rule) => HasDetails ? rule.TrimEnd('.', ' ') + ", apart from the requested changes." : rule;

        string WithDetails(string prompt)
        {
            if (!HasDetails)
                return prompt;
            var d = System.Text.RegularExpressions.Regex.Replace(details.Trim(), @"\s*\n\s*", " ");
            if (!".!?;".Contains(d[d.Length - 1]))
                d += ".";
            var text = "Requested changes: " + d + " " + prompt;
            if (detailsWeight >= 1)
                text += " Make sure that: " + d;
            return text;
        }

        public bool AiUpscale => !advanced || upscale == 1;

        public Vector2Int OutputSize(Vector2Int view)
        {
            float aspect = (float)view.x / Mathf.Max(1, view.y);
            int h;
            switch (output)
            {
                case 1: h = view.y * 2; break;
                case 2: h = 1080; break;
                case 3: h = 1440; break;
                case 4: h = 2160; break;
                default: h = view.y; break;
            }
            int w = Mathf.RoundToInt(h * aspect);
            return new Vector2Int(Mathf.Max(16, w), Mathf.Max(16, h));
        }

        public static Vector2Int GenerationSize(Vector2Int view)
        {
            float aspect = (float)view.x / Mathf.Max(1, view.y);
            float h = Mathf.Sqrt(GenerationPixels / aspect);
            int gh = Mathf.Max(16, Mathf.RoundToInt(h / 16f) * 16);
            int gw = Mathf.Max(16, Mathf.RoundToInt(h * aspect / 16f) * 16);
            return new Vector2Int(gw, gh);
        }

        public static RealifySettings Load()
        {
            var s = new RealifySettings();
            var json = PlayerPrefs.GetString(PrefsKey, "");
            if (!string.IsNullOrEmpty(json))
            {
                try { JsonUtility.FromJsonOverwrite(json, s); }
                catch (Exception e) { Debug.LogWarning("[Realify] " + e.Message); }
            }
            s.timeOfDay = Mathf.Clamp(s.timeOfDay, 0, TimeLabels.Length - 1);
            if (s.weatherScale < 1 && !string.IsNullOrEmpty(json) && s.weather >= 1)
                s.weather += 2;
            s.weatherScale = 1;
            s.weather = Mathf.Clamp(s.weather, 0, WeatherLabels.Length - 1);
            s.sea = Mathf.Clamp(s.sea, 0, SeaLabels.Length - 1);
            s.detailsWeight = Mathf.Clamp(s.detailsWeight, 0, DetailsWeightLabels.Length - 1);
            s.output = Mathf.Clamp(s.output, 0, OutputLabels.Length - 1);
            s.fidelity = Mathf.Clamp(s.fidelity, 0, FidelityLabels.Length - 1);
            s.upscale = Mathf.Clamp(s.upscale, 0, UpscaleLabels.Length - 1);
            s.batch = Mathf.Clamp(s.batch, 0, BatchCounts.Length - 1);
            return s;
        }

        public void Save()
        {
            PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(this));
            PlayerPrefs.Save();
        }
    }
}
