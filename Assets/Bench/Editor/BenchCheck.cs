using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Bench.EditorChecks
{
    // Batch check of the benchmark statistics and the presets:
    //   Unity.exe -batchmode -projectPath . -executeMethod Bench.EditorChecks.BenchCheck.Run -logFile Builds/BenchCheck.log
    // Logs "BENCH CHECK PASS" and exits 0, or exits 1. Leaves PC_RPAsset / PC_Renderer exactly as they were.
    public static class BenchCheck
    {
        static readonly List<string> failures = new();
        static int checks;

        static void Check(bool ok, string what)
        {
            checks++;
            if (!ok) failures.Add(what);
        }

        public static void Run()
        {
            failures.Clear();
            checks = 0;
            try
            {
                Stats();
                Presets();
                AssetRoundTrip();
            }
            catch (Exception e)
            {
                failures.Add("exception " + e);
            }
            if (failures.Count == 0) Debug.Log($"BENCH CHECK PASS ({checks} checks)");
            else foreach (var f in failures) Debug.LogError("BENCH CHECK FAIL " + f);
            EditorApplication.Exit(failures.Count == 0 ? 0 : 1);
        }

        static void Stats()
        {
            // 1000 frames of 10 ms with 10 frames of 50 ms and one of 100 ms.
            var frames = Enumerable.Repeat(10f, 989).Concat(Enumerable.Repeat(50f, 10)).Concat(new[] {100f}).ToList();
            var s = BenchStats.Compute(frames);
            double total = 989 * 10 + 500 + 100;
            Check(s.Frames == 1000, "frame count");
            Check(Math.Abs(s.AverageFps - 1000 * 1000 / total) < .01, $"average fps {s.AverageFps}");
            Check(Math.Abs(s.Low1Fps - 1000 / ((9 * 50 + 100) / 10.0)) < .01, $"1% low {s.Low1Fps}");
            Check(Math.Abs(s.Low01Fps - 10) < .01, $"0.1% low {s.Low01Fps} (the 100 ms frame)");
            Check(Math.Abs(s.MaxFrameMs - 100) < .01, "max frame");
            Check(Math.Abs(s.Seconds - total / 1000) < 1e-6, "seconds");
            var flat = BenchStats.Compute(Enumerable.Repeat(16.6667f, 60).ToList());
            Check(Math.Abs(flat.AverageFps - 60) < .01 && Math.Abs(flat.Low1Fps - 60) < .01, "steady 60 fps");
            Check(BenchStats.Compute(new List<float>()).Frames == 0, "empty run");
        }

        static void Presets()
        {
            float last = 0;
            foreach (GraphicsPreset p in Enum.GetValues(typeof(GraphicsPreset)))
            {
                var v = GraphicsSettingsStore.For(p);
                Check(v.Cascades >= 1 && v.Cascades <= 4, $"{p} cascades");
                Check(v.Msaa == 1 || v.Msaa == 2 || v.Msaa == 4 || v.Msaa == 8, $"{p} msaa");
                Check(v.RenderScale > .1f && v.RenderScale <= 2, $"{p} render scale");
                Check(v.ShadowDistance >= last, $"{p} shadow distance not below the lower preset");
                last = v.ShadowDistance;
            }
            float[] detail = {60, 80, 100, 120}, density = {.5f, .75f, 1, 1};
            for (int i = 0; i < 4; i++)
            {
                var v = GraphicsSettingsStore.For((GraphicsPreset)i);
                Check(v.DetailDistance == detail[i] && v.DetailDensity == density[i], $"{(GraphicsPreset)i} detail distance/density as in the brief");
            }
            Check(GraphicsSettingsStore.TryParse("ULTRA", out var u) && u == GraphicsPreset.Ultra, "parse ultra");
            Check(!GraphicsSettingsStore.TryParse("epic", out _) && !GraphicsSettingsStore.TryParse("7", out _), "reject unknown preset");
        }

        // Apply every preset to the real URP asset, then put the original values back and confirm nothing changed.
        static void AssetRoundTrip()
        {
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            Check(asset, "current pipeline is URP");
            if (!asset) return;
            float scale = asset.renderScale, shadow = asset.shadowDistance;
            int msaa = asset.msaaSampleCount, cascades = asset.shadowCascadeCount;
            float lodBias = QualitySettings.lodBias;
            var ssao = asset.rendererDataList.ToArray().Where(d => d).SelectMany(d => d.rendererFeatures).OfType<ScreenSpaceAmbientOcclusion>().ToList();
            var ssaoWas = ssao.Select(f => f.isActive).ToList();
            Check(ssao.Count > 0, "SSAO feature found in the renderer");
            try
            {
                foreach (GraphicsPreset p in Enum.GetValues(typeof(GraphicsPreset)))
                {
                    string report = GraphicsSettingsStore.Apply(p);
                    var v = GraphicsSettingsStore.For(p);
                    Check(Mathf.Approximately(asset.renderScale, v.RenderScale) && asset.msaaSampleCount == v.Msaa &&
                          Mathf.Approximately(asset.shadowDistance, v.ShadowDistance) && asset.shadowCascadeCount == v.Cascades,
                        $"{p} applied to the URP asset ({report})");
                    Check(ssao.All(f => f.isActive == v.Ssao), $"{p} SSAO {(v.Ssao ? "on" : "off")}");
                    Check(Mathf.Approximately(QualitySettings.lodBias, v.LodBias), $"{p} lod bias");
                    Debug.Log("BENCH CHECK " + report);
                }
            }
            finally
            {
                asset.renderScale = scale;
                asset.msaaSampleCount = msaa;
                asset.shadowDistance = shadow;
                asset.shadowCascadeCount = cascades;
                for (int i = 0; i < ssao.Count; i++) ssao[i].SetActive(ssaoWas[i]);
                QualitySettings.lodBias = lodBias;
            }
        }
    }
}
