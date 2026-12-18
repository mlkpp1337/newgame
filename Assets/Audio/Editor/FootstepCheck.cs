using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace GameAudio.EditorChecks
{
    // Batch check of the footstep layer (no scene needed):
    //   Unity.exe -batchmode -projectPath . -executeMethod GameAudio.EditorChecks.FootstepCheck.Run -logFile Builds/FootstepCheck.log
    // Checks the surface table, layer mixing on a real Terrain, stride lengths and every synthesised step, and writes the
    // steps as WAV files to Builds/Footsteps for listening. Logs "FOOTSTEP CHECK PASS" and exits 0, or exits 1.
    public static class FootstepCheck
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
                Names();
                Mixing();
                Strides();
                TerrainProbe();
                MaterialProbe();
                Clips();
            }
            catch (Exception e)
            {
                failures.Add("exception " + e);
            }
            if (failures.Count == 0) Debug.Log($"FOOTSTEP CHECK PASS ({checks} checks)");
            else foreach (var f in failures) Debug.LogError("FOOTSTEP CHECK FAIL " + f);
            EditorApplication.Exit(failures.Count == 0 ? 0 : 1);
        }

        static void Names()
        {
            (string, Surface)[] cases =
            {
                ("FloorBoards", Surface.Wood), ("Deck", Surface.Wood), ("FenceWood", Surface.Wood), ("Planks (Instance)", Surface.Wood),
                ("Stone", Surface.Stone), ("BathTile", Surface.Stone), ("Brick", Surface.Stone), ("Asphalt", Surface.Stone),
                ("Gravel", Surface.Gravel), ("VanPaint", Surface.Metal), ("Metal_Floor", Surface.Metal), ("Steel", Surface.Metal),
                ("Grass", Surface.Grass), ("Needles", Surface.Litter), ("Dirt", Surface.Dirt), ("Ground", Surface.Dirt),
                ("Rug", Surface.Wood), ("", Surface.Wood), (null, Surface.Wood), ("StoneFloor", Surface.Stone),
                ("VanFloor", Surface.Metal), ("Shingles", Surface.Wood), ("Panel", Surface.Wood),
            };
            foreach (var (name, expected) in cases)
            {
                var got = FootstepSurfaces.FromName(name);
                Check(got == expected, $"name '{name}' → {got}, expected {expected}");
            }
            Check(FootstepSurfaces.FromTerrainLayer(0, "whatever") == Surface.Grass, "terrain layer 0 is meadow");
            Check(FootstepSurfaces.FromTerrainLayer(1, null) == Surface.Litter, "terrain layer 1 is forest floor");
            Check(FootstepSurfaces.FromTerrainLayer(2, null) == Surface.Dirt, "terrain layer 2 is dirt");
            Check(FootstepSurfaces.FromTerrainLayer(3, null) == Surface.Stone, "terrain layer 3 is rock");
            Check(FootstepSurfaces.FromTerrainLayer(4, "Gravel") == Surface.Gravel, "extra terrain layer by name");
        }

        static void Mixing()
        {
            FootstepSurfaces.TopTwo(new[] {.1f, .6f, .3f, 0}, out int a, out int b, out float share);
            Check(a == 1 && b == 2 && Mathf.Abs(share - .6f / .9f) < 1e-4f, $"top two of .1/.6/.3 → {a},{b} share {share}");
            FootstepSurfaces.TopTwo(new[] {0, 0, 1f, 0}, out a, out b, out share);
            Check(a == 2 && b == -1 && share == 1, "single layer");
            FootstepSurfaces.TopTwo(new[] {.5f, .5f}, out a, out b, out share);
            Check(a != b && Mathf.Abs(share - .5f) < 1e-4f, "even split");
            FootstepSurfaces.TopTwo(new[] {0f, 0f}, out a, out b, out share);
            Check(a == 0 && share == 1, "empty alphamap falls back to layer 0");
        }

        static void Strides()
        {
            Check(FootstepSurfaces.Stride(false, 4) == .7f, "walk .7 m");
            Check(FootstepSurfaces.Stride(false, 7) == .9f, "run .9 m");
            Check(FootstepSurfaces.Stride(true, 2) == .45f, "crouch .45 m");
            Check(FootstepSurfaces.Stride(true, 7) == .45f, "crouch wins over speed");
        }

        // Terrain types are reached by reflection: the Terrain modules are not in Packages/manifest.json right now.
        static Type FindType(string fullName)
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = a.GetType(fullName, false);
                if (t != null) return t;
            }
            return null;
        }

        static void TerrainProbe()
        {
            Type dataType = FindType("UnityEngine.TerrainData"), layerType = FindType("UnityEngine.TerrainLayer"), terrainType = FindType("UnityEngine.Terrain");
            if (dataType == null || layerType == null || terrainType == null || !TerrainAlphamap.Available)
            {
                Debug.LogWarning("FOOTSTEP terrain test SKIPPED: the Terrain / Terrain Physics modules are not enabled in this project");
                return;
            }
            var data = Activator.CreateInstance(dataType);
            dataType.GetProperty("heightmapResolution").SetValue(data, 33);
            dataType.GetProperty("alphamapResolution").SetValue(data, 16);
            dataType.GetProperty("size").SetValue(data, new Vector3(32, 4, 32));
            string[] names = {"Meadow", "ForestFloor", "Soil", "Rock", "Gravel"};
            var layers = Array.CreateInstance(layerType, names.Length);
            for (int i = 0; i < names.Length; i++)
            {
                var layer = (UnityEngine.Object)Activator.CreateInstance(layerType);
                layer.name = names[i];
                layers.SetValue(layer, i);
            }
            dataType.GetProperty("terrainLayers").SetValue(data, layers);
            var map = new float[16, 16, 5];
            for (int z = 0; z < 16; z++)
                for (int x = 0; x < 16; x++)
                {
                    if (x < 8) map[z, x, 0] = 1;                     // west half: meadow only
                    else if (z < 8) {map[z, x, 1] = .55f; map[z, x, 2] = .35f; map[z, x, 3] = .1f;} // needles over soil
                    else map[z, x, 4] = 1;                           // north-east: extra layer named Gravel
                }
            dataType.GetMethod("SetAlphamaps", new[] {typeof(int), typeof(int), typeof(float[,,])}).Invoke(data, new object[] {0, 0, map});
            var go = (GameObject)terrainType.GetMethod("CreateTerrainGameObject").Invoke(null, new[] {data});
            go.transform.position = new Vector3(100, 0, 100);
            Physics.SyncTransforms();
            try
            {
                Probe(new Vector3(104, 0, 110), Surface.Grass, Surface.Grass, 1, "terrain meadow");
                Probe(new Vector3(124, 0, 104), Surface.Litter, Surface.Dirt, .55f / .9f, "terrain needles over soil");
                Probe(new Vector3(124, 0, 124), Surface.Gravel, Surface.Gravel, 1, "terrain extra layer by name");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        static void Probe(Vector3 at, Surface first, Surface second, float share, string what)
        {
            bool hit = Physics.Raycast(at + Vector3.up * 5, Vector3.down, out var h, 20);
            Check(hit, what + ": ray hit");
            if (!hit) return;
            FootstepRig.Probe(h, out var a, out var b, out float s);
            Check(a == first && b == second && Mathf.Abs(s - share) < .01f, $"{what}: {a}+{b} share {s:0.00}, expected {first}+{second} {share:0.00}");
        }

        static void MaterialProbe()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(-100, -.5f, -100);
            floor.transform.localScale = new Vector3(4, 1, 4);
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) {name = "FloorBoards"};
            floor.GetComponent<Renderer>().sharedMaterial = mat;
            var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plate.transform.position = new Vector3(-90, -.5f, -100);
            plate.GetComponent<Renderer>().sharedMaterial = new Material(mat) {name = "VanFloor (Instance)"};
            Physics.SyncTransforms();
            try
            {
                Probe(new Vector3(-100, 0, -100), Surface.Wood, Surface.Wood, 1, "floorboards material");
                Probe(new Vector3(-90, 0, -100), Surface.Metal, Surface.Metal, 1, "van material");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(floor);
                UnityEngine.Object.DestroyImmediate(plate);
            }
        }

        static void Clips()
        {
            string folder = Path.Combine(Directory.GetCurrentDirectory(), "Builds", "Footsteps");
            Directory.CreateDirectory(folder);
            foreach (Surface s in Enum.GetValues(typeof(Surface)))
            {
                var all = new List<float>();
                for (int v = 0; v < Synth.FootstepVariants; v++)
                {
                    var clip = Synth.Footstep(s, v);
                    var data = new float[clip.samples];
                    clip.GetData(data, 0);
                    float peak = 0, energy = 0;
                    bool finite = true;
                    foreach (float x in data)
                    {
                        if (!float.IsFinite(x)) finite = false;
                        peak = Mathf.Max(peak, Mathf.Abs(x));
                        energy += x * x;
                    }
                    Check(finite, $"{s} {v} has NaN");
                    Check(peak > .3f && peak <= 1, $"{s} {v} peak {peak:0.00}");
                    Check(clip.length < .5f, $"{s} {v} too long {clip.length:0.00}");
                    // The tail fades out (no click at the end).
                    Check(Mathf.Abs(data[data.Length - 1]) < .01f, $"{s} {v} ends abruptly");
                    Check(Synth.Footstep(s, v) == clip, $"{s} {v} cached");
                    all.AddRange(data);
                    all.AddRange(new float[Synth.Rate / 3]);
                }
                WriteWav(Path.Combine(folder, $"step-{s}.wav"), all);
            }
            Check(Synth.Footstep(Surface.Wood, 0) != Synth.Footstep(Surface.Wood, 1), "variants differ");
            Debug.Log("FOOTSTEP wav files in " + folder);
        }

        static void WriteWav(string path, List<float> samples)
        {
            using var w = new BinaryWriter(File.Create(path));
            int bytes = samples.Count * 2;
            w.Write("RIFF".ToCharArray()); w.Write(36 + bytes); w.Write("WAVE".ToCharArray());
            w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(Synth.Rate); w.Write(Synth.Rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write("data".ToCharArray()); w.Write(bytes);
            foreach (float s in samples) w.Write((short)Mathf.RoundToInt(Mathf.Clamp(s, -1, 1) * 32000));
        }
    }
}
