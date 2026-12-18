using System;
using UnityEngine;

namespace GameAudio
{
    public enum Surface {Wood, Stone, Gravel, Metal, Grass, Litter, Dirt}

    // What a foot lands on. All naming rules live here: house materials are about to be renamed, so the keyword table
    // is the one place to extend.
    public static class FootstepSurfaces
    {
        public const int SurfaceCount = 7;

        // Material (or terrain layer) name → surface. First match wins, case-insensitive substring; the generic wood words
        // come last so that "VanFloor" or "StoneFloor" are not taken for boards. Anything unknown sounds like wood.
        public static readonly (string keyword, Surface surface)[] Keywords =
        {
            ("gravel", Surface.Gravel),
            ("stone", Surface.Stone), ("tile", Surface.Stone), ("brick", Surface.Stone), ("rock", Surface.Stone),
            ("asphalt", Surface.Stone), ("concrete", Surface.Stone), ("slab", Surface.Stone),
            ("metal", Surface.Metal), ("van", Surface.Metal), ("steel", Surface.Metal), ("iron", Surface.Metal),
            ("rust", Surface.Metal),
            ("grass", Surface.Grass), ("meadow", Surface.Grass), ("lawn", Surface.Grass),
            ("needle", Surface.Litter), ("leaves", Surface.Litter), ("litter", Surface.Litter), ("moss", Surface.Litter),
            ("forest", Surface.Litter),
            ("dirt", Surface.Dirt), ("soil", Surface.Dirt), ("mud", Surface.Dirt), ("earth", Surface.Dirt),
            ("ground", Surface.Dirt), ("path", Surface.Dirt),
            ("wood", Surface.Wood), ("floor", Surface.Wood), ("deck", Surface.Wood), ("plank", Surface.Wood),
            ("board", Surface.Wood), ("trim", Surface.Wood),
        };

        // Homestead terrain layers by index: 0 meadow, 1 forest floor, 2 dirt (path, verges, ravine), 3 rock.
        public static readonly Surface[] TerrainLayers = {Surface.Grass, Surface.Litter, Surface.Dirt, Surface.Stone};

        public const Surface Unknown = Surface.Wood;

        public static Surface FromName(string name)
        {
            if (string.IsNullOrEmpty(name)) return Unknown;
            foreach (var (keyword, surface) in Keywords)
                if (name.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0) return surface;
            return Unknown;
        }

        // Surface of terrain layer `index`: by index for the first four, then by the layer's name.
        public static Surface FromTerrainLayer(int index, string layerName) =>
            index >= 0 && index < TerrainLayers.Length ? TerrainLayers[index] : FromName(layerName);

        // The two strongest layers of an alphamap sample and their share of the pair (shares sum to 1).
        // second is -1 when only one layer has weight.
        public static void TopTwo(ReadOnlySpan<float> weights, out int first, out int second, out float firstShare)
        {
            first = second = -1;
            for (int i = 0; i < weights.Length; i++)
            {
                if (weights[i] <= 0) continue;
                if (first < 0 || weights[i] > weights[first]) {second = first; first = i;}
                else if (second < 0 || weights[i] > weights[second]) second = i;
            }
            if (first < 0) {first = 0; firstShare = 1; return;}
            float a = weights[first], b = second >= 0 ? weights[second] : 0;
            firstShare = a / (a + b);
        }

        // Stride between steps: crouching .45 m, walking .7 m, running .9 m (running judged by horizontal speed).
        public const float CrouchStride = .45f, WalkStride = .7f, RunStride = .9f, RunSpeed = 5.5f;

        public static float Stride(bool crouched, float speed) =>
            crouched ? CrouchStride : speed >= RunSpeed ? RunStride : WalkStride;
    }
}
