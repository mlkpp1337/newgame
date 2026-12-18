using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Homestead
{
    // Procedural, tileable textures for the homestead, written as TGA (ImageConversion is disabled in this project)
    // and imported with repeat wrapping. Every texture is generated from a fixed seed, so rebuilds are identical.
    public static class TextureKit
    {
        public const string Folder = "Assets/Homestead/Textures";

        // ---------- noise ----------

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0xFFFFFF;
            }
        }

        // Periodic value noise: `period` cells across the tile, so the texture wraps seamlessly.
        static float Value(float x, float y, int period, int seed)
        {
            int x0 = (int)Mathf.Floor(x), y0 = (int)Mathf.Floor(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3 - 2 * fx);
            fy = fy * fy * (3 - 2 * fy);
            int Wrap(int v) => ((v % period) + period) % period;
            float a = Hash(Wrap(x0), Wrap(y0), seed), b = Hash(Wrap(x0 + 1), Wrap(y0), seed);
            float c = Hash(Wrap(x0), Wrap(y0 + 1), seed), d = Hash(Wrap(x0 + 1), Wrap(y0 + 1), seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        // Fractal noise over a unit tile (u, v in 0..1), base frequency in cells per tile.
        public static float Fbm(float u, float v, int cells, int octaves, int seed, float stretchX = 1)
        {
            float sum = 0, amp = .5f, norm = 0;
            int fx = Mathf.Max(1, Mathf.RoundToInt(cells / stretchX)), fy = cells;
            for (int o = 0; o < octaves; o++)
            {
                sum += amp * Value(u * fx, v * fy, fx, seed + o * 31) ;
                norm += amp;
                amp *= .5f;
                fx *= 2;
                fy *= 2;
            }
            return sum / norm;
        }

        // ---------- files ----------

        public static void WriteTga(string path, Color[] pixels, int size)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using var w = new BinaryWriter(File.Create(path));
            w.Write((byte)0); w.Write((byte)0); w.Write((byte)2);
            w.Write((short)0); w.Write((short)0); w.Write((byte)0);
            w.Write((short)0); w.Write((short)0); w.Write((short)size); w.Write((short)(pixels.Length / size));
            w.Write((byte)32); w.Write((byte)8);
            foreach (var c in pixels)
            {
                w.Write((byte)Mathf.Clamp(Mathf.RoundToInt(c.b * 255), 0, 255));
                w.Write((byte)Mathf.Clamp(Mathf.RoundToInt(c.g * 255), 0, 255));
                w.Write((byte)Mathf.Clamp(Mathf.RoundToInt(c.r * 255), 0, 255));
                w.Write((byte)Mathf.Clamp(Mathf.RoundToInt(c.a * 255), 0, 255));
            }
        }

        static Texture2D Import(string path, bool normal, bool linear, int maxSize, TextureWrapMode wrap = TextureWrapMode.Repeat)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = !normal && !linear;
            importer.wrapMode = wrap;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 4;
            importer.maxTextureSize = maxSize;
            importer.alphaIsTransparency = !normal;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // Generates (or reuses) a colour map and, when `height` is given, a normal map from it.
        public static (Texture2D color, Texture2D normal) Make(string name, int size, Func<float, float, (Color color, float height)> sample,
            float bump = 4, bool regenerate = false)
        {
            string colorPath = $"{Folder}/{name}_color.tga", normalPath = $"{Folder}/{name}_normal.tga";
            bool wantNormal = bump > 0;
            if (!regenerate && File.Exists(colorPath) && (!wantNormal || File.Exists(normalPath)))
                return (AssetDatabase.LoadAssetAtPath<Texture2D>(colorPath), wantNormal ? AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath) : null);
            var colors = new Color[size * size];
            var heights = new float[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var (c, h) = sample((x + .5f) / size, (y + .5f) / size);
                colors[y * size + x] = c;
                heights[y * size + x] = h;
            }
            WriteTga(colorPath, colors, size);
            var color = Import(colorPath, false, false, size);
            if (!wantNormal) return (color, null);
            var normals = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float H(int dx, int dy) => heights[((y + dy + size) % size) * size + (x + dx + size) % size];
                float sx = (H(1, 0) - H(-1, 0)) * bump, sy = (H(0, 1) - H(0, -1)) * bump;
                var n = new Vector3(-sx, -sy, 1).normalized;
                normals[y * size + x] = new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f, 1);
            }
            WriteTga(normalPath, normals, size);
            return (color, Import(normalPath, true, true, size));
        }

        public static Texture2D Sprite(string name, int size, Func<float, float, Color> sample)
        {
            string path = $"{Folder}/{name}.tga";
            if (!File.Exists(path))
            {
                var colors = new Color[size * size];
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    colors[y * size + x] = sample((x + .5f) / size, (y + .5f) / size);
                WriteTga(path, colors, size);
            }
            return Import(path, false, false, size, TextureWrapMode.Clamp);
        }

        static Color Mix(Color a, Color b, float t) => Color.Lerp(a, b, Mathf.Clamp01(t));
        static Color Hex(string hex) => ColorUtility.TryParseHtmlString("#" + hex, out var c) ? c : Color.magenta;

        // ---------- materials of the homestead ----------

        public static (Texture2D, Texture2D) Grass() => Make("grass", 1024, (u, v) =>
        {
            float big = Fbm(u, v, 4, 4, 11), fine = Fbm(u, v, 64, 3, 12), blades = Fbm(u, v, 160, 2, 13, 3);
            var c = Mix(Hex("2B3518"), Hex("4A4F22"), big * 1.4f - .3f);
            c = Mix(c, Hex("5A4A2A"), (Fbm(u, v, 6, 3, 14) - .62f) * 4);
            c *= .78f + .38f * fine + .18f * blades;
            return (c, fine * .6f + blades * .4f);
        }, 2);

        public static (Texture2D, Texture2D) Dirt() => Make("dirt", 512, (u, v) =>
        {
            float big = Fbm(u, v, 4, 4, 21), fine = Fbm(u, v, 48, 3, 22), pebbles = Mathf.Pow(Fbm(u, v, 96, 2, 23), 6) * 6;
            var c = Mix(Hex("3A2A1C"), Hex("5C4630"), big * 1.3f - .2f) * (.8f + .3f * fine);
            c = Mix(c, Hex("7A6A58"), pebbles);
            return (c, fine * .7f + pebbles * .5f);
        }, 3);

        public static (Texture2D, Texture2D) Asphalt() => Make("asphalt", 512, (u, v) =>
        {
            float big = Fbm(u, v, 3, 4, 31), grain = Hash((int)(u * 512), (int)(v * 512), 32);
            var c = Mix(Hex("17171A"), Hex("2A2A2E"), big) * (.85f + .3f * grain);
            return (c, grain * .5f + big * .5f);
        }, 2);

        // Horizontal weathered boards, 10 per tile (texture spans 2 m: 0.2 m boards).
        public static (Texture2D, Texture2D) Planks() => Make("planks", 1024, (u, v) =>
        {
            const int boards = 10;
            float row = v * boards;
            int index = (int)row;
            float across = row - index;
            float shift = Hash(index, 0, 41);
            float grain = Fbm(Mathf.Repeat(u + shift, 1), v, 3, 5, 42 + index % 3, 12);
            float knots = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.7f, .8f, Fbm(Mathf.Repeat(u + shift, 1), v, 14, 2, 43))) * .6f;
            var c = Mix(Hex("2E1E14"), Hex("5A3E28"), Hash(index, 1, 44) * .8f + grain * .6f - .2f);
            c = Mix(c, Hex("6E6458"), Fbm(u, v, 5, 3, 45) * .9f - .5f);
            c *= 1 - knots * .5f;
            float edge = Mathf.Min(across, 1 - across);
            float gap = Mathf.SmoothStep(0, 1, edge / .06f);
            c *= .45f + .55f * gap;
            return (c, gap * .8f + grain * .2f - knots * .1f);
        }, 6);

        // Staggered slate shingles, 8 rows per tile.
        public static (Texture2D, Texture2D) Shingles() => Make("shingles", 1024, (u, v) =>
        {
            const int rows = 8, cols = 6;
            float r = v * rows;
            int row = (int)r;
            float across = r - row;
            float uc = Mathf.Repeat(u * cols + (row % 2) * .5f, cols);
            int col = (int)uc;
            float along = uc - col;
            float tone = Hash(col, row, 51);
            var c = Mix(Hex("1A191C"), Hex("3A3438"), tone * .9f) * (.8f + .3f * Fbm(u, v, 40, 3, 52));
            c = Mix(c, Hex("3E4A30"), (Fbm(u, v, 8, 3, 53) - .6f) * 3);
            float sideGap = Mathf.SmoothStep(0, 1, Mathf.Min(along, 1 - along) / .04f);
            float bottom = Mathf.SmoothStep(0, 1, across / .08f);
            c *= .4f + .6f * sideGap * bottom;
            return (c, across * .6f + sideGap * bottom * .4f);
        }, 5);

        public static (Texture2D, Texture2D) Stone() => Make("stone", 512, (u, v) =>
        {
            const int rows = 6;
            float r = v * rows;
            int row = (int)r;
            float across = r - row;
            float uc = Mathf.Repeat(u * 4 + Hash(row, 0, 61) * .8f, 4);
            int col = (int)uc;
            float along = uc - col;
            var c = Mix(Hex("4A4440"), Hex("7A7066"), Hash(col, row, 62)) * (.75f + .35f * Fbm(u, v, 32, 3, 63));
            float mortar = Mathf.SmoothStep(0, 1, Mathf.Min(Mathf.Min(along, 1 - along) * 3, Mathf.Min(across, 1 - across)) / .07f);
            c = Mix(Hex("2A2622"), c, mortar);
            return (c, mortar * .7f + Fbm(u, v, 24, 3, 64) * .3f);
        }, 5);

        public static (Texture2D, Texture2D) Bark() => Make("bark", 512, (u, v) =>
        {
            float streak = Fbm(u, v, 3, 5, 71, .12f);
            var c = Mix(Hex("1E1712"), Hex("4A3A2E"), streak * 1.4f - .2f);
            return (c, streak);
        }, 6);

        public static (Texture2D, Texture2D) Needles() => Make("needles", 512, (u, v) =>
        {
            float n = Fbm(u, v, 24, 3, 81), big = Fbm(u, v, 4, 3, 82);
            var c = Mix(Hex("0E170E"), Hex("26361E"), n * 1.3f - .1f + big * .3f);
            return (c, n);
        }, 3);

        public static (Texture2D, Texture2D) Leaves() => Make("leaves", 512, (u, v) =>
        {
            float n = Fbm(u, v, 20, 3, 91), big = Fbm(u, v, 3, 3, 92);
            var c = Mix(Hex("1A2210"), Hex("4A4A1E"), n * 1.2f + big * .4f - .3f);
            return (c, n);
        }, 3);

        public static Texture2D Puff() => Sprite("puff", 128, (u, v) =>
        {
            float d = Vector2.Distance(new Vector2(u, v), new Vector2(.5f, .5f)) * 2;
            float a = Mathf.Clamp01(1 - d);
            a = a * a * (.7f + .3f * Fbm(u, v, 6, 3, 101));
            return new Color(1, 1, 1, a);
        });
    }
}
