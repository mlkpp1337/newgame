using UnityEngine;
using UnityEngine.SceneManagement;

namespace TvReplay
{
    // Anchors under the "Anchors" root (Homestead). NetTest has no such root yet, so fixed local stand-ins are returned
    // there instead; no GameObjects are created, so other systems looking for "Anchors" are not misled.
    public static class TvAnchors
    {
        public const string Root = "Anchors", Screen = "Anchor_TvScreen", Camera = "Anchor_LivingCam";
        public const float ScreenWidth = .96f, ScreenHeight = .54f;

        // TV by the table at (5, 1, 3.5), facing the spawn area; security camera high in a corner looking at that area.
        static readonly Pose NetTestScreen = new(new Vector3(5, 1, 3.5f), Quaternion.LookRotation(Vector3.back));
        static readonly Pose NetTestCamera = new(new Vector3(8, 2.7f, 3.5f),
            Quaternion.LookRotation(new Vector3(-1.5f, .9f, -7) - new Vector3(8, 2.7f, 3.5f)));

        public static bool IsStandIn => !GameObject.Find(Root) && SceneManager.GetActiveScene().name == "NetTest";

        public static bool TryGet(string name, out Pose pose)
        {
            var root = GameObject.Find(Root);
            var anchor = root ? root.transform.Find(name) : null;
            if (anchor)
            {
                pose = new Pose(anchor.position, anchor.rotation);
                return true;
            }
            pose = name == Screen ? NetTestScreen : NetTestCamera;
            return !root && SceneManager.GetActiveScene().name == "NetTest" && (name == Screen || name == Camera);
        }
    }
}
