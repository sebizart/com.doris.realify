using Battlehub.RTCommon;
using Battlehub;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Doris.Realify.RTE
{
    public static class RealifyLocalization
    {
        public const string Table = "Realify.StringResources";

        static ILocalization s_localization;
        static bool s_hooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        public static void Attach()
        {
            RealifyText.Resolver = key => IOC.Resolve<ILocalization>()?.GetString(key);
            if (!s_hooked)
            {
                s_hooked = true;
                SceneManager.sceneLoaded += (scene, mode) => Attach();
            }
            var localization = IOC.Resolve<ILocalization>();
            if (localization == null)
                return;
            if (!ReferenceEquals(localization, s_localization))
            {
                if (s_localization != null)
                    s_localization.LocaleChanged -= OnLocaleChanged;
                s_localization = localization;
                localization.LocaleChanged += OnLocaleChanged;
            }
            Load(localization);
        }

        static void Load(ILocalization localization)
        {
            if (localization.GetString(RealifyText.Prefix + "WM_Header") == null)
                localization.LoadStringResources(Table);
        }

        static void OnLocaleChanged(object sender, string oldValue, string newValue)
        {
            if (s_localization != null)
                Load(s_localization);
            RealifyText.RaiseChanged();
        }
    }
}
