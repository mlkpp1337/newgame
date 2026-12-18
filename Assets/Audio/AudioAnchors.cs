using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GameAudio
{
    // Scene anchors the audio layer hangs its sources on (children of the "Anchors" root, see the Homestead brief).
    // In NetTest, where that root does not exist yet, fixed local stand-ins are used instead; no objects are created,
    // so other systems that make their own temporary anchors are not affected.
    public static class AudioAnchors
    {
        public const string Root = "Anchors";
        public const string Music = "Anchor_Music", Fireplace = "Anchor_Fireplace", Generator = "Anchor_Generator",
            Porch = "Anchor_Porch", Road = "Anchor_Road", TvScreen = "Anchor_TvScreen";
        public const int ForestCount = 6;

        static readonly Dictionary<string, Vector3> NetTestStandIns = new()
        {
            [Music] = new Vector3(5.5f, 1, -2),
            [Fireplace] = new Vector3(-6, .5f, -10),
            [Generator] = new Vector3(5, .5f, 16),
            [Porch] = new Vector3(10, 1, 12.6f),
            [Road] = new Vector3(11.5f, .5f, 19.5f),
            [TvScreen] = new Vector3(5, 1, 3.5f),
            ["Anchor_Forest_1"] = new Vector3(-18, 1, 18),
            ["Anchor_Forest_2"] = new Vector3(0, 1, 19.5f),
            ["Anchor_Forest_3"] = new Vector3(19, 1, 4),
            ["Anchor_Forest_4"] = new Vector3(18, 1, -18),
            ["Anchor_Forest_5"] = new Vector3(-19, 1, 0),
            ["Anchor_Forest_6"] = new Vector3(-12, 1, -19),
        };

        public static string Forest(int i) => "Anchor_Forest_" + i;

        public static bool TryGet(string name, out Vector3 position)
        {
            var root = GameObject.Find(Root);
            var anchor = root ? root.transform.Find(name) : null;
            if (anchor)
            {
                position = anchor.position;
                return true;
            }
            position = default;
            return !root && SceneManager.GetActiveScene().name == "NetTest" && NetTestStandIns.TryGetValue(name, out position);
        }

        public static List<Vector3> Forests()
        {
            var list = new List<Vector3>();
            for (int i = 1; i <= ForestCount; i++)
                if (TryGet(Forest(i), out var p)) list.Add(p);
            return list;
        }

        // Nearest known anchor to a point (fallback for cues without a position).
        public static bool Nearest(Vector3 to, out Vector3 position)
        {
            position = default;
            float best = float.PositiveInfinity;
            var names = new List<string> {Music, Fireplace, Generator, Porch, Road};
            for (int i = 1; i <= ForestCount; i++) names.Add(Forest(i));
            foreach (var n in names)
            {
                if (!TryGet(n, out var p)) continue;
                float d = (p - to).sqrMagnitude;
                if (d < best) {best = d; position = p;}
            }
            return !float.IsPositiveInfinity(best);
        }
    }
}
