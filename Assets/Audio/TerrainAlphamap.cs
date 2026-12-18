using System;
using System.Reflection;
using UnityEngine;

namespace GameAudio
{
    // Reads the alphamap under a point of a TerrainCollider through reflection. Packages/manifest.json currently leaves
    // the built-in Terrain and Terrain Physics modules out, and that file is not ours to change; with reflection this
    // code compiles either way and starts working as soon as those modules are enabled.
    public static class TerrainAlphamap
    {
        static bool resolved;
        static Type colliderType;
        static PropertyInfo dataProperty, resolution, layerCount, size, layers;
        static MethodInfo getAlphamaps;

        public static bool Available
        {
            get {Resolve(); return getAlphamaps != null;}
        }

        public static bool IsTerrain(Collider c)
        {
            Resolve();
            return c && colliderType != null && colliderType.IsInstanceOfType(c);
        }

        // Layer weights at `point` into `weights` (up to its length); layer names into `names` where given.
        // Returns the number of layers read, 0 if this is not a terrain or the modules are missing.
        public static int Sample(Collider c, Vector3 point, float[] weights, string[] names)
        {
            if (!IsTerrain(c) || getAlphamaps == null) return 0;
            var data = dataProperty.GetValue(c);
            if (data == null || (data is UnityEngine.Object o && !o)) return 0;
            int res = (int)resolution.GetValue(data);
            int count = Mathf.Min((int)layerCount.GetValue(data), weights.Length);
            var extent = (Vector3)size.GetValue(data);
            if (res <= 0 || count <= 0 || extent.x <= 0 || extent.z <= 0) return 0;
            Vector3 local = point - c.transform.position;
            int x = Mathf.Clamp(Mathf.FloorToInt(local.x / extent.x * res), 0, res - 1);
            int z = Mathf.Clamp(Mathf.FloorToInt(local.z / extent.z * res), 0, res - 1);
            var map = (float[,,])getAlphamaps.Invoke(data, new object[] {x, z, 1, 1});
            for (int i = 0; i < count; i++) weights[i] = map[0, 0, i];
            if (names != null)
            {
                var array = layers?.GetValue(data) as Array;
                for (int i = 0; i < Mathf.Min(count, names.Length); i++)
                {
                    var layer = array != null && i < array.Length ? array.GetValue(i) as UnityEngine.Object : null;
                    names[i] = layer ? layer.name : null;
                }
            }
            return count;
        }

        static void Resolve()
        {
            if (resolved) return;
            resolved = true;
            colliderType = Find("UnityEngine.TerrainCollider");
            var dataType = Find("UnityEngine.TerrainData");
            if (colliderType == null || dataType == null) return;
            dataProperty = colliderType.GetProperty("terrainData");
            resolution = dataType.GetProperty("alphamapResolution");
            layerCount = dataType.GetProperty("alphamapLayers");
            size = dataType.GetProperty("size");
            layers = dataType.GetProperty("terrainLayers");
            var method = dataType.GetMethod("GetAlphamaps", new[] {typeof(int), typeof(int), typeof(int), typeof(int)});
            if (dataProperty != null && resolution != null && layerCount != null && size != null) getAlphamaps = method;
        }

        static Type Find(string fullName)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = assembly.GetType(fullName, false);
                if (t != null) return t;
            }
            return null;
        }
    }
}
