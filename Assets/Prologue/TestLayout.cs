using UnityEngine;

namespace Prologue
{
    // Prologue marks of the network test scene, shared by its generator and its smoke test.
    // The house is everything south of the doorway wall (z < 12), the yard is north of it.
    public static class TestLayout
    {
        public static readonly Vector3 HouseCenter = Vector3.zero;
        public static readonly Vector3 SuitcaseDrop = new(11, .25f, 13.3f);
        public static readonly Vector3 GeneratorAt = new(5, 0, 16);
        public static readonly Vector3 RescueAt = new(17, .05f, 18.5f);
        public static readonly Vector3[] ReturnAt = {new(-6, .05f, 9), new(6, .05f, -14), new(14, .05f, 6)};
        public const float LeashRadius = 23;
    }
}
