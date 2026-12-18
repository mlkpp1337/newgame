using Net;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hallucinations
{
    // A tall dark silhouette outside a window, seen by one client only (it exists only in that client's scene).
    // It stands until it has been noticed (watched for 0.6 s or approached within 4 m) or 25 s pass,
    // then disappears at the first moment it is not seen: never in plain sight.
    public sealed class WindowFigure : MonoBehaviour
    {
        public const float Height = 2.25f, Radius = .35f;
        // Safety net if the player keeps staring for minutes.
        const float HardLimit = 120;

        Visibility.Gaze gaze;
        string anchor;

        public static WindowFigure Spawn(Pose pose, string anchorName, Material dark)
        {
            var root = new GameObject("Hallucination Figure");
            root.transform.SetPositionAndRotation(pose.position, Quaternion.Euler(0, pose.rotation.eulerAngles.y, 0));
            // Ignore Raycast: interaction rays and our own sight lines pass through it.
            root.layer = 2;
            Part(root.transform, PrimitiveType.Capsule, new Vector3(0, 1.0f, 0), new Vector3(.52f, .98f, .36f), dark);
            Part(root.transform, PrimitiveType.Sphere, new Vector3(0, 2.08f, .02f), new Vector3(.27f, .32f, .29f), dark);
            // Long arms hanging a little forward: the outline reads as wrong even from afar.
            Part(root.transform, PrimitiveType.Capsule, new Vector3(-.34f, 1.12f, .05f), new Vector3(.11f, .52f, .11f), dark, 4);
            Part(root.transform, PrimitiveType.Capsule, new Vector3(.34f, 1.12f, .05f), new Vector3(.11f, .52f, .11f), dark, -4);
            var trigger = root.AddComponent<CapsuleCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0, Height / 2, 0);
            trigger.height = Height;
            trigger.radius = Radius;
            var figure = root.AddComponent<WindowFigure>();
            figure.anchor = anchorName;
            return figure;
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 at, Vector3 scale, Material material, float roll = 0)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.name = type.ToString();
            go.layer = 2;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localRotation = Quaternion.Euler(0, 0, roll);
            go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.On;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        void Update()
        {
            var local = PlayerNet.Local;
            if (!local || !local.View)
            {
                Destroy(gameObject);
                return;
            }
            bool seen = HallucinationRig.Sees(local.View, transform.position, Height, Radius);
            Vector3 d = local.transform.position - transform.position;
            d.y = 0;
            gaze = Visibility.Step(gaze, Time.deltaTime, seen, d.magnitude);
            if (Visibility.ShouldVanish(gaze, seen) || gaze.Alive > HardLimit)
            {
                Debug.Log($"HALLU figure at {anchor} gone unseen after {gaze.Alive:0.0} s ({(gaze.Noticed ? "noticed" : "timed out")})");
                Destroy(gameObject);
            }
        }
    }
}
