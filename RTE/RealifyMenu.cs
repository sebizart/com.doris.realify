using Battlehub;
using Battlehub.RTCommon;
using Battlehub.RTEditor;
using Battlehub.UIControls.MenuControl;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Doris.Realify.RealifyText;

namespace Doris.Realify.RTE
{
    [MenuDefinition]
    public static class RealifyMenu
    {
        public const string WindowType = "Realify";
        public const string MenuKey = RealifyText.Prefix + "WM_Header";

        static IWindowManager s_registeredWith;
        static GameObject s_template;
        static RealifyRegistration s_registration;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void RegisterAssembly()
        {
            KnownAssemblies.Add(typeof(RealifyMenu).Assembly.GetName().Name);
            s_registeredWith = null;
            s_registration = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (s_registration != null)
                return;
            var go = new GameObject("__RealifyRegistration") { hideFlags = HideFlags.HideInHierarchy };
            Object.DontDestroyOnLoad(go);
            s_registration = go.AddComponent<RealifyRegistration>();
            SceneManager.sceneLoaded += (scene, mode) => TryRegister();
        }

        internal static void TryRegister()
        {
            var wm = IOC.Resolve<IWindowManager>();
            if (wm == null || (wm is Object unity && unity == null))
                return;
            if (ReferenceEquals(s_registeredWith, wm) && s_template != null)
                return;
            RealifyLocalization.Attach();
            EnsureRegistered(wm);
        }

        [MenuCommand("MenuWindow/" + MenuKey)]
        public static void Open()
        {
            RealifyLocalization.Attach();
            var wm = IOC.Resolve<IWindowManager>();
            if (wm == null)
            {
                Debug.LogWarning("[Realify] Gestionnaire de fenêtres Battlehub introuvable.");
                return;
            }
            EnsureRegistered(wm);
            wm.CreateWindow(WindowType);
        }

        public static void EnsureRegistered(IWindowManager wm)
        {
            if (ReferenceEquals(s_registeredWith, wm) && s_template != null)
                return;
            wm.RegisterWindow(WindowType, T("WM_Header", "Rendu IA"), null, Template(), false, 1);
            s_registeredWith = wm;
        }

        static GameObject Template()
        {
            if (s_template != null)
                return s_template;
            var holder = new GameObject("__RealifyTemplates");
            holder.SetActive(false);
            Object.DontDestroyOnLoad(holder);
            s_template = new GameObject("RealifyWindow", typeof(RectTransform), typeof(RealifyPanel));
            s_template.layer = 5;
            s_template.transform.SetParent(holder.transform, false);
            return s_template;
        }
    }

    internal sealed class RealifyRegistration : MonoBehaviour
    {
        IRTEState _state;

        void Awake() => RealifyMenu.TryRegister();

        void Update()
        {
            var state = IOC.Resolve<IRTEState>();
            if (!ReferenceEquals(state, _state))
            {
                if (_state != null)
                    _state.Created -= OnCreated;
                _state = state;
                if (_state != null)
                    _state.Created += OnCreated;
            }
            RealifyMenu.TryRegister();
        }

        void OnCreated(object editor) => RealifyMenu.TryRegister();

        void OnDestroy()
        {
            if (_state != null)
                _state.Created -= OnCreated;
        }
    }
}
