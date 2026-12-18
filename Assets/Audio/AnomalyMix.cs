using UnityEngine;

namespace GameAudio
{
    // How the ambience sounds for a given anomaly (0..1) and time of day: pure numbers, no scene access, so the
    // editor check can test them. AnomalyAudio computes a Mix every frame and publishes it to Levels, which AudioRig
    // multiplies into its forest beds, forest calls, radio and TV.
    public static class AnomalyMix
    {
        public struct Mix
        {
            public float Drone;         // anomaly drone volume (before the sfx slider)
            public float Forest;        // multiplier on every forest sound: 1 → ~.3 with the anomaly
            public float Wind, Crickets, Birds, Calls; // time of day (owl/night bird calls in Calls)
            public float Interference;  // radio and TV interference 0..1
            public float WrongEvery;    // mean seconds between "wrong" sounds behind the listener, +inf = none
        }

        public const float ForestFloor = .3f, DroneMax = .55f, WrongFrom = .2f, WrongSlowest = 60, WrongFastest = 12;

        // Published for AudioRig (AnomalyAudio writes them; their defaults are the plain dusk mix without anomaly).
        public static class Levels
        {
            public static float Forest = 1, Wind = 1, Crickets = 1, Birds = 0, Calls = 1, Interference = 0;
        }

        // Smooth 0..1 weight of the anomaly: nothing below .05, full at 1.
        public static float Weight(float anomaly) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.05f, 1, anomaly));

        public static Mix For(float anomaly, AtmosState state)
        {
            anomaly = Mathf.Clamp01(anomaly);
            float w = Weight(anomaly);
            var m = new Mix
            {
                Drone = DroneMax * w,
                Forest = Mathf.Lerp(1, ForestFloor, w),
                Interference = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.15f, .9f, anomaly)),
                WrongEvery = anomaly < WrongFrom ? float.PositiveInfinity
                    : Mathf.Lerp(WrongSlowest, WrongFastest, Mathf.InverseLerp(WrongFrom, 1, anomaly)),
            };
            switch (state)
            {
                case AtmosState.Day:   m.Wind = 1;   m.Crickets = .1f; m.Birds = 1;   m.Calls = 0;   break;
                case AtmosState.Night: m.Wind = .55f; m.Crickets = 1.5f; m.Birds = 0; m.Calls = 1.3f; break;
                default:               m.Wind = 1;   m.Crickets = 1;   m.Birds = .25f; m.Calls = 1;  break;
            }
            return m;
        }

        public static void Publish(Mix m)
        {
            Levels.Forest = m.Forest;
            Levels.Wind = m.Wind;
            Levels.Crickets = m.Crickets;
            Levels.Birds = m.Birds;
            Levels.Calls = m.Calls;
            Levels.Interference = m.Interference;
        }

        // A point behind the listener: `angle` degrees off straight back (negative = left), `distance` metres away
        // on the horizontal plane.
        public static Vector3 Behind(Vector3 listener, Vector3 forward, float angle, float distance)
        {
            forward.y = 0;
            if (forward.sqrMagnitude < 1e-6f) forward = Vector3.forward;
            var back = Quaternion.AngleAxis(angle, Vector3.up) * -forward.normalized;
            return listener + back * distance;
        }
    }
}
