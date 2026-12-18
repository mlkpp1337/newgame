using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Hallucinations.EditorChecks
{
    // Temporary check of Visibility maths. Batch:
    //   Unity.exe -batchmode -projectPath . -executeMethod Hallucinations.EditorChecks.VisibilityCheck.Run -logFile Builds/VisibilityCheck.log
    // Prints "VISIBILITY PASS" or "VISIBILITY FAIL ..." and exits with 0 or 1.
    public static class VisibilityCheck
    {
        public static void Run()
        {
            var failures = new List<string>();
            void Expect(bool condition, string what)
            {
                Debug.Log((condition ? "ok   " : "FAIL ") + what);
                if (!condition) failures.Add(what);
            }

            // Camera at the origin, eye height, looking along +Z, 74° vertical FOV, 16:9.
            var eye = new Vector3(0, 1.5f, 0);
            var frustum = Visibility.Frustum(eye, Quaternion.identity, 74, 16f / 9, .05f, 300);
            Bounds At(float x, float z) => Visibility.FigureBounds(new Vector3(x, 0, z), 2.2f, .35f);

            Expect(Visibility.InFrustum(frustum, At(0, 10)), "figure 10 m ahead is in view");
            Expect(!Visibility.InFrustum(frustum, At(0, -10)), "figure 10 m behind is out of view");
            Expect(!Visibility.InFrustum(frustum, At(40, 5)), "figure far to the right is out of view");
            // 16:9 at 74° vertical is about 106° horizontal: 45° to the right is inside, 65° is outside.
            Expect(Visibility.InFrustum(frustum, At(10, 10)), "figure 45° to the right is in view");
            Expect(!Visibility.InFrustum(frustum, At(21, 10)), "figure 65° to the right is out of view");
            Expect(!Visibility.InFrustum(frustum, At(0, 400)), "figure beyond the far plane is out of view");

            // Turning the camera 180° swaps the answers.
            var back = Visibility.Frustum(eye, Quaternion.Euler(0, 180, 0), 74, 16f / 9, .05f, 300);
            Expect(!Visibility.InFrustum(back, At(0, 10)), "after turning around, the figure ahead is out of view");
            Expect(Visibility.InFrustum(back, At(0, -10)), "after turning around, the figure behind is in view");

            // Compare with a real Camera so the hand-built frustum matches Unity's.
            var go = new GameObject("VisibilityCheckCamera");
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 74;
            cam.aspect = 16f / 9;
            cam.nearClipPlane = .05f;
            cam.farClipPlane = 300;
            go.transform.SetPositionAndRotation(eye, Quaternion.Euler(0, 35, 0));
            var real = GeometryUtility.CalculateFrustumPlanes(cam);
            var mine = Visibility.Frustum(eye, Quaternion.Euler(0, 35, 0), 74, 16f / 9, .05f, 300);
            int mismatches = 0;
            for (int x = -30; x <= 30; x += 3)
                for (int z = -30; z <= 30; z += 3)
                    if (Visibility.InFrustum(real, At(x, z)) != Visibility.InFrustum(mine, At(x, z))) mismatches++;
            Object.DestroyImmediate(go);
            Expect(mismatches == 0, $"hand-built frustum agrees with Camera on a 21x21 grid ({mismatches} mismatches)");

            Expect(Visibility.Seen(true, false), "in view and clear = seen");
            Expect(!Visibility.Seen(true, true), "in view but behind a wall = not seen");
            Expect(!Visibility.Seen(false, false), "out of view = not seen");

            // Gaze: a glance shorter than 0.6 s does not count.
            var g = new Visibility.Gaze();
            for (int i = 0; i < 5; i++) g = Visibility.Step(g, .1f, true, 10);
            g = Visibility.Step(g, .1f, false, 10);
            Expect(!g.Noticed && !Visibility.ShouldVanish(g, false), $"0.5 s glance is not noticed ({g})");

            // Watched 0.7 s: noticed, but stays while still in view, leaves on the first unseen frame.
            g = new Visibility.Gaze();
            for (int i = 0; i < 7; i++) g = Visibility.Step(g, .1f, true, 10);
            Expect(g.Noticed && !Visibility.ShouldVanish(g, true), $"watched 0.7 s: noticed and stays while seen ({g})");
            g = Visibility.Step(g, .1f, false, 10);
            Expect(Visibility.ShouldVanish(g, false), $"then vanishes once out of view ({g})");

            // Walking up closer than 4 m counts as noticing even without looking.
            g = Visibility.Step(new Visibility.Gaze(), .1f, false, 3.5f);
            Expect(g.Noticed && Visibility.ShouldVanish(g, false), $"approached within 4 m: noticed ({g})");

            // Never looked at: due after 25 s, but not while seen.
            g = new Visibility.Gaze();
            for (int i = 0; i < 249; i++) g = Visibility.Step(g, .1f, false, 20);
            Expect(!g.Due, $"24.9 s unseen: still standing ({g})");
            g = Visibility.Step(g, .2f, true, 20);
            Expect(g.Due && !Visibility.ShouldVanish(g, true), $"25 s reached while seen: waits ({g})");
            g = Visibility.Step(g, .1f, false, 20);
            Expect(Visibility.ShouldVanish(g, false), $"25 s and unseen: vanishes ({g})");

            Debug.Log(failures.Count == 0 ? "VISIBILITY PASS" : "VISIBILITY FAIL " + string.Join("; ", failures));
            EditorApplication.Exit(failures.Count == 0 ? 0 : 1);
        }
    }
}
