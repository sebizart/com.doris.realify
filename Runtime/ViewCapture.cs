using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Doris.Realify
{
    public static class ViewCapture
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        public static Vector2Int Size(Camera cam)
        {
            if (cam == null || cam.pixelWidth < 16 || cam.pixelHeight < 16)
                return new Vector2Int(1920, 1080);
            return new Vector2Int(cam.pixelWidth, cam.pixelHeight);
        }

        public static Texture2D Capture(Camera source, int excludedLayers, float fieldOfView = 0f)
        {
            var size = Size(source);
            int scale = Mathf.Max(size.x, size.y) * 2 <= SystemInfo.maxTextureSize ? 2 : 1;
            var go = new GameObject("RealifyCapture") { hideFlags = HideFlags.DontSave };
            go.SetActive(false);
            var rt = RenderTexture.GetTemporary(new RenderTextureDescriptor(size.x * scale, size.y * scale, GraphicsFormat.R8G8B8A8_SRGB, 24));
            rt.filterMode = FilterMode.Bilinear;
            RenderTexture small = null;
            var savedActive = RenderTexture.active;
            var disabled = new List<object>();
            var hidden = RealifyExclusions.Hide();
            try
            {
                go.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
                var cam = go.AddComponent<Camera>();
                cam.CopyFrom(source);
                cam.cullingMask = source.cullingMask & ~excludedLayers;
                cam.rect = new Rect(0f, 0f, 1f, 1f);
                cam.targetTexture = null;
                cam.depth = -100f;
                CopyPipelineData(source, go);
                go.SetActive(true);
                cam.aspect = (float)size.x / size.y;
                cam.allowMSAA = true;
                if (fieldOfView > 0f && !cam.orthographic)
                    cam.fieldOfView = fieldOfView;

                DisableEditorPasses(cam, disabled);
                var request = new RenderPipeline.StandardRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(cam, request))
                {
                    RenderPipeline.SubmitRenderRequest(cam, request);
                }
                else
                {
                    cam.targetTexture = rt;
                    cam.Render();
                    cam.targetTexture = null;
                }
                var read = rt;
                if (scale > 1)
                {
                    small = RenderTexture.GetTemporary(new RenderTextureDescriptor(size.x, size.y, GraphicsFormat.R8G8B8A8_SRGB, 0));
                    Graphics.Blit(rt, small);
                    read = small;
                }
                RenderTexture.active = read;
                var tex = new Texture2D(size.x, size.y, TextureFormat.RGBA32, false, false);
                tex.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0);
                tex.Apply();
                return tex;
            }
            finally
            {
                foreach (var feature in disabled)
                    SetActive(feature, true);
                RealifyExclusions.Restore(hidden);
                RenderTexture.active = savedActive;
                RenderTexture.ReleaseTemporary(rt);
                if (small != null)
                    RenderTexture.ReleaseTemporary(small);
                Object.DestroyImmediate(go);
            }
        }

        static readonly string[] CopiedComponents = { "UniversalAdditionalCameraData", "HDAdditionalCameraData", "WaterCamera" };
        static Type _waterCameraType;
        static bool _waterCameraSearched;

        static void CopyPipelineData(Camera source, GameObject target)
        {
            foreach (var component in source.GetComponents<MonoBehaviour>())
            {
                if (component == null)
                    continue;
                var type = component.GetType();
                if (Array.IndexOf(CopiedComponents, type.Name) < 0)
                    continue;
                var copy = target.GetComponent(type) ?? target.AddComponent(type);
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(component), copy);
            }
            var water = WaterCameraType();
            if (water != null && target.GetComponent(water) == null)
                target.AddComponent(water);
        }

        static Type WaterCameraType()
        {
            if (_waterCameraSearched)
                return _waterCameraType;
            _waterCameraSearched = true;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var type = assembly.GetType("WaveHarmonic.Crest.WaterCamera", false);
                if (type != null && typeof(MonoBehaviour).IsAssignableFrom(type))
                {
                    _waterCameraType = type;
                    break;
                }
            }
            return _waterCameraType;
        }

        static void DisableEditorPasses(Camera cam, List<object> disabled)
        {
            foreach (var component in cam.GetComponents<MonoBehaviour>())
            {
                var rendererProperty = component != null ? component.GetType().GetProperty("scriptableRenderer", Any) : null;
                if (rendererProperty == null)
                    continue;
                object renderer;
                try
                {
                    renderer = rendererProperty.GetValue(component);
                }
                catch (Exception)
                {
                    continue;
                }
                if (renderer == null)
                    continue;
                var featuresProperty = FindProperty(renderer.GetType(), "rendererFeatures");
                if (!(featuresProperty?.GetValue(renderer) is IEnumerable features))
                    continue;
                foreach (var feature in features)
                {
                    if (feature == null)
                        continue;
                    var ns = feature.GetType().Namespace ?? "";
                    if (!ns.StartsWith("Battlehub", StringComparison.Ordinal))
                        continue;
                    var active = FindProperty(feature.GetType(), "isActive");
                    if (active != null && (bool)active.GetValue(feature))
                    {
                        SetActive(feature, false);
                        disabled.Add(feature);
                    }
                }
            }
        }

        static PropertyInfo FindProperty(Type type, string name)
        {
            for (var t = type; t != null; t = t.BaseType)
            {
                var p = t.GetProperty(name, Any | BindingFlags.DeclaredOnly);
                if (p != null)
                    return p;
            }
            return null;
        }

        static void SetActive(object feature, bool value)
        {
            feature.GetType().GetMethod("SetActive", Any, null, new[] { typeof(bool) }, null)?.Invoke(feature, new object[] { value });
        }

        public static void SavePng(Texture2D tex, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var pixels = tex.GetPixels32();
            for (int i = 0; i < pixels.Length; i++)
                pixels[i].a = 255;
            var opaque = new Texture2D(tex.width, tex.height, TextureFormat.RGB24, false, false);
            opaque.SetPixels32(pixels);
            File.WriteAllBytes(path, opaque.EncodeToPNG());
            Object.DestroyImmediate(opaque);
        }
    }
}
