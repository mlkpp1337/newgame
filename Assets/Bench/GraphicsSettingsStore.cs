using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Bench
{
    public enum GraphicsPreset {Low, Medium, High, Ultra}

    // Graphics presets kept in PlayerPrefs (like GameAudio.AudioSettingsStore), applied at runtime only.
    // Target: 60 FPS on a GTX 1060 3 GB + i3-9100F with Medium/High. High matches the project's current URP asset.
    // The settings menu calls: Preset = x; Apply(x); Save().   VSync / FrameCap likewise, then ApplyFrameLimits().
    public static class GraphicsSettingsStore
    {
        public const string PresetKey = "graphics.preset", VSyncKey = "graphics.vsync", FrameCapKey = "graphics.framecap";
        public const GraphicsPreset DefaultPreset = GraphicsPreset.High;

        public static event Action Changed;

        public static GraphicsPreset Preset
        {
            get => (GraphicsPreset)Mathf.Clamp(PlayerPrefs.GetInt(PresetKey, (int)DefaultPreset), 0, 3);
            set {PlayerPrefs.SetInt(PresetKey, (int)value); Changed?.Invoke();}
        }

        public static bool VSync
        {
            get => PlayerPrefs.GetInt(VSyncKey, 1) == 1;
            set {PlayerPrefs.SetInt(VSyncKey, value ? 1 : 0); Changed?.Invoke();}
        }

        // Frames per second when VSync is off; 0 = no cap.
        public static int FrameCap
        {
            get => Mathf.Max(0, PlayerPrefs.GetInt(FrameCapKey, 0));
            set {PlayerPrefs.SetInt(FrameCapKey, Mathf.Max(0, value)); Changed?.Invoke();}
        }

        public static void Save() => PlayerPrefs.Save();

        public static bool TryParse(string text, out GraphicsPreset preset) =>
            Enum.TryParse(text, true, out preset) && Enum.IsDefined(typeof(GraphicsPreset), preset);

        public struct Values
        {
            public float RenderScale, ShadowDistance, LodBias;
            public int Msaa, Cascades;
            public bool SoftShadows, Ssao;
            public float DetailDistance, DetailDensity, TreeDistance, PixelError, BasemapDistance;
        }

        public static Values For(GraphicsPreset p) => p switch
        {
            GraphicsPreset.Low => new Values
            {
                RenderScale = .75f, Msaa = 1, ShadowDistance = 30, Cascades = 1, SoftShadows = false, Ssao = false, LodBias = .8f,
                DetailDistance = 60, DetailDensity = .5f, TreeDistance = 400, PixelError = 10, BasemapDistance = 300,
            },
            GraphicsPreset.Medium => new Values
            {
                RenderScale = .9f, Msaa = 1, ShadowDistance = 40, Cascades = 2, SoftShadows = false, Ssao = false, LodBias = 1.2f,
                DetailDistance = 80, DetailDensity = .75f, TreeDistance = 700, PixelError = 6, BasemapDistance = 600,
            },
            GraphicsPreset.High => new Values
            {
                RenderScale = 1, Msaa = 1, ShadowDistance = 50, Cascades = 4, SoftShadows = true, Ssao = true, LodBias = 2,
                DetailDistance = 100, DetailDensity = 1, TreeDistance = 1000, PixelError = 4, BasemapDistance = 1000,
            },
            _ => new Values
            {
                RenderScale = 1, Msaa = 4, ShadowDistance = 80, Cascades = 4, SoftShadows = true, Ssao = true, LodBias = 3,
                DetailDistance = 120, DetailDensity = 1, TreeDistance = 1500, PixelError = 2, BasemapDistance = 1500,
            },
        };

        // Applies the saved preset again after every scene load (lights and terrains belong to the scene),
        // but only once the player has chosen one: until then the project's own settings stay as they are.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            if (PlayerPrefs.HasKey(PresetKey)) ApplySaved();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (PlayerPrefs.HasKey(PresetKey)) ApplySaved();
        }

        public static string ApplySaved()
        {
            string report = Apply(Preset);
            ApplyFrameLimits();
            return report;
        }

        public static void ApplyFrameLimits()
        {
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            Application.targetFrameRate = !VSync && FrameCap > 0 ? FrameCap : -1;
        }

        // Applies a preset to the running game and returns a one-line report of what was set and what was missing.
        public static string Apply(GraphicsPreset preset)
        {
            var v = For(preset);
            var report = new StringBuilder($"GRAPHICS {preset}:");
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (asset)
            {
                Remember(asset);
                asset.renderScale = v.RenderScale;
                asset.msaaSampleCount = v.Msaa;
                asset.shadowDistance = v.ShadowDistance;
                asset.shadowCascadeCount = v.Cascades;
                report.Append(Inv($" scale {v.RenderScale} msaa {v.Msaa}x shadows {v.ShadowDistance} m/{v.Cascades} cascades"));
                report.Append(SetSsao(asset, v.Ssao) ? $" ssao {(v.Ssao ? "on" : "off")}" : " ssao (no feature)");
            }
            else report.Append(" (no URP asset)");

            // The URP asset's soft-shadow switch has no public setter, so softness is set per light.
            int lights = 0;
            foreach (var light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (light.shadows == LightShadows.None) continue;
                light.shadows = v.SoftShadows ? LightShadows.Soft : LightShadows.Hard;
                lights++;
            }
            report.Append($" {(v.SoftShadows ? "soft" : "hard")} shadows on {lights} light(s)");

            int terrains = 0;
            foreach (var t in Terrain.activeTerrains)
            {
                if (!t) continue;
                t.detailObjectDistance = v.DetailDistance;
                t.detailObjectDensity = v.DetailDensity;
                t.treeDistance = v.TreeDistance;
                t.heightmapPixelError = v.PixelError;
                t.basemapDistance = v.BasemapDistance;
                terrains++;
            }
            report.Append($", {terrains} terrain(s)");

            QualitySettings.lodBias = v.LodBias;
            report.Append(Inv($", lod bias {v.LodBias}"));
            return report.ToString();
        }

        static string Inv(FormattableString s) => FormattableString.Invariant(s);

        // SSAO is a feature of the renderer(s) of the current URP asset; switched on or off at runtime.
        static bool SetSsao(UniversalRenderPipelineAsset asset, bool on)
        {
            bool found = false;
            foreach (var data in asset.rendererDataList)
            {
                if (!data) continue;
                foreach (var feature in data.rendererFeatures)
                    if (feature is ScreenSpaceAmbientOcclusion)
                    {
                        RememberFeature(feature);
                        feature.SetActive(on);
                        found = true;
                    }
            }
            return found;
        }

        // ---------- keep the assets on disk untouched ----------
        // In a player build changes to assets live only in memory. In the editor's Play mode they would be written back
        // to PC_RPAsset / PC_Renderer, so the original values are restored when Play mode ends.

        static UniversalRenderPipelineAsset remembered;
        static float originalScale, originalShadow;
        static int originalMsaa, originalCascades;
        static readonly Dictionary<ScriptableRendererFeature, bool> originalFeatures = new();

        static void Remember(UniversalRenderPipelineAsset asset)
        {
            if (!Application.isEditor || remembered == asset) return;
            remembered = asset;
            originalScale = asset.renderScale;
            originalMsaa = asset.msaaSampleCount;
            originalShadow = asset.shadowDistance;
            originalCascades = asset.shadowCascadeCount;
            Application.quitting -= Restore;
            Application.quitting += Restore;
        }

        static void RememberFeature(ScriptableRendererFeature feature)
        {
            if (Application.isEditor && !originalFeatures.ContainsKey(feature)) originalFeatures[feature] = feature.isActive;
        }

        static void Restore()
        {
            if (remembered)
            {
                remembered.renderScale = originalScale;
                remembered.msaaSampleCount = originalMsaa;
                remembered.shadowDistance = originalShadow;
                remembered.shadowCascadeCount = originalCascades;
            }
            foreach (var (feature, active) in originalFeatures)
                if (feature) feature.SetActive(active);
            remembered = null;
            originalFeatures.Clear();
        }
    }
}
