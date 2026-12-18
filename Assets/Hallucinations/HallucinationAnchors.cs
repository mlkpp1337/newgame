using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Hallucinations
{
    // Anchors under the "Anchors" root (Homestead). In NetTest, which has no such root yet, fixed local stand-ins
    // are returned instead; no GameObjects are created, so other systems looking for "Anchors" are not misled.
    public static class HallucinationAnchors
    {
        public const string Root = "Anchors", WallClock = "Anchor_WallClock";
        public const int WindowCount = 8;

        public static string Window(int i) => "Anchor_Window_" + i;

        static readonly Dictionary<string, Pose> NetTestStandIns = BuildStandIns();

        static Dictionary<string, Pose> BuildStandIns()
        {
            var map = new Dictionary<string, Pose>
            {
                // On the west face of the plaster wall by the lamp switch, facing into the room.
                [WallClock] = new(new Vector3(8.09f, 1.9f, -11), Quaternion.LookRotation(Vector3.left)),
            };
            // Along z = 11.5, on the ground, facing the doorway wall.
            float[] xs = {-14, -10, -6, -2, 2, 6, 12, 16};
            for (int i = 0; i < WindowCount; i++)
                map[Window(i + 1)] = new Pose(new Vector3(xs[i], 0, 11.5f), Quaternion.LookRotation(Vector3.forward));
            return map;
        }

        public static bool TryGet(string name, out Pose pose)
        {
            var root = GameObject.Find(Root);
            var anchor = root ? root.transform.Find(name) : null;
            if (anchor)
            {
                pose = new Pose(anchor.position, anchor.rotation);
                return true;
            }
            pose = default;
            return !root && SceneManager.GetActiveScene().name == "NetTest" && NetTestStandIns.TryGetValue(name, out pose);
        }

        public static List<(string name, Pose pose)> Windows()
        {
            var list = new List<(string, Pose)>();
            for (int i = 1; i <= WindowCount; i++)
                if (TryGet(Window(i), out var p)) list.Add((Window(i), p));
            return list;
        }
    }
}
