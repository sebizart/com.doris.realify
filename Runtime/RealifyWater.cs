using System;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;
using static Doris.Realify.RealifyText;

namespace Doris.Realify
{
    public enum RealifyWaterState
    {
        NoWater,
        Above,
        Surface,
        Underwater,
    }

    public static class RealifyWater
    {
        const float SurfaceBand = 0.6f;
        static Type _rendererType;
        static bool _searched;

        public static string Label(RealifyWaterState state)
        {
            switch (state)
            {
                case RealifyWaterState.Underwater: return T("Water_Under", "sous l'eau");
                case RealifyWaterState.Surface: return T("Water_Surface", "à la surface de l'eau");
                case RealifyWaterState.Above: return T("Water_Above", "au-dessus de l'eau");
                default: return "";
            }
        }

        public static RealifyWaterState Detect(Camera cam)
        {
            if (cam == null)
                return RealifyWaterState.NoWater;
            var water = FindWater();
            if (water == null)
                return RealifyWaterState.NoWater;
            float seaLevel = water.transform.position.y;
            var seaProperty = water.GetType().GetProperty("SeaLevel", BindingFlags.Instance | BindingFlags.Public);
            if (seaProperty != null && seaProperty.PropertyType == typeof(float))
                seaLevel = (float)seaProperty.GetValue(water);
            float height = cam.transform.position.y - seaLevel;
            var viewerProperty = water.GetType().GetProperty("ViewerHeightAboveWater", BindingFlags.Instance | BindingFlags.Public);
            if (viewerProperty != null && viewerProperty.PropertyType == typeof(float))
            {
                float viewer = (float)viewerProperty.GetValue(water);
                if (Mathf.Abs(viewer - height) < 5f)
                    height = viewer;
            }
            if (height < -SurfaceBand)
                return RealifyWaterState.Underwater;
            if (height < SurfaceBand)
                return RealifyWaterState.Surface;
            return RealifyWaterState.Above;
        }

        static Behaviour FindWater()
        {
            if (!_searched)
            {
                _searched = true;
                foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    _rendererType = assembly.GetType("WaveHarmonic.Crest.WaterRenderer", false);
                    if (_rendererType != null)
                        break;
                }
            }
            if (_rendererType == null)
                return null;
            foreach (var o in Object.FindObjectsByType(_rendererType, FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (o is Behaviour b && b.isActiveAndEnabled)
                    return b;
            }
            return null;
        }
    }
}
