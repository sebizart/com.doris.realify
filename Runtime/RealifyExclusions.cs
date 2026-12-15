using System.Collections.Generic;
using UnityEngine;

namespace Doris.Realify
{
    [AddComponentMenu("Doris/Realify Exclusions")]
    public class RealifyExclusions : MonoBehaviour
    {
        public List<GameObject> objects = new List<GameObject>();

        static readonly HashSet<RealifyExclusions> Active = new HashSet<RealifyExclusions>();

        void OnEnable() => Active.Add(this);

        void OnDisable() => Active.Remove(this);

        internal static List<Renderer> Hide()
        {
            var hidden = new List<Renderer>();
            foreach (var list in Active)
            {
                foreach (var go in list.objects)
                {
                    if (go == null)
                        continue;
                    foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r.forceRenderingOff)
                            continue;
                        r.forceRenderingOff = true;
                        hidden.Add(r);
                    }
                }
            }
            return hidden;
        }

        internal static void Restore(List<Renderer> hidden)
        {
            foreach (var r in hidden)
                if (r != null)
                    r.forceRenderingOff = false;
        }
    }
}
