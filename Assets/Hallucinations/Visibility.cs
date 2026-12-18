using UnityEngine;

namespace Hallucinations
{
    // Pure "can the player see it" maths for hallucinations: no scene, physics or camera objects involved,
    // so it can be checked on its own (Editor/VisibilityCheck). Occlusion is decided by the caller (Physics.Linecast)
    // and passed in as a bool.
    public static class Visibility
    {
        // Frustum planes for a camera described by its pose and lens.
        public static Plane[] Frustum(Vector3 position, Quaternion rotation, float verticalFov, float aspect, float near, float far)
        {
            var projection = Matrix4x4.Perspective(verticalFov, aspect, near, far);
            // Camera space looks down -Z: flip Z of the world-to-local transform, as Camera.worldToCameraMatrix does.
            var view = Matrix4x4.Scale(new Vector3(1, 1, -1)) * Matrix4x4.TRS(position, rotation, Vector3.one).inverse;
            return GeometryUtility.CalculateFrustumPlanes(projection * view);
        }

        public static bool InFrustum(Plane[] frustum, Bounds bounds) => GeometryUtility.TestPlanesAABB(frustum, bounds);

        // Upright figure standing on its feet point.
        public static Bounds FigureBounds(Vector3 feet, float height, float radius) =>
            new(feet + Vector3.up * height / 2, new Vector3(radius * 2, height, radius * 2));

        // Seen = inside the view and not hidden behind geometry.
        public static bool Seen(bool inFrustum, bool occluded) => inFrustum && !occluded;

        // Lifetime of a hallucination that must never vanish in plain sight.
        public struct Gaze
        {
            public float Alive;    // seconds since it appeared
            public float Watched;  // seconds it has been seen without a break
            public bool Noticed;   // looked at long enough, or approached
            public bool Due;       // allowed to leave: noticed or out of time

            public override string ToString() => $"alive {Alive:0.0} watched {Watched:0.0} noticed {Noticed} due {Due}";
        }

        public const float NoticeAfter = .6f, NoticeDistance = 4, MaxLife = 25;

        public static Gaze Step(Gaze g, float dt, bool seen, float distance,
            float noticeAfter = NoticeAfter, float noticeDistance = NoticeDistance, float maxLife = MaxLife)
        {
            g.Alive += dt;
            g.Watched = seen ? g.Watched + dt : 0;
            if (g.Watched > noticeAfter || distance < noticeDistance) g.Noticed = true;
            g.Due = g.Noticed || g.Alive >= maxLife;
            return g;
        }

        // It leaves only at a moment nobody is looking.
        public static bool ShouldVanish(Gaze g, bool seen) => g.Due && !seen;
    }
}
