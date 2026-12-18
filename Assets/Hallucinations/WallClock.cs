using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hallucinations
{
    // Living-room wall clock, built on every client from primitives at Anchor_WallClock (dial radius 0.18 m).
    // Shows the real local time; the second hand jumps once a second with a quiet tick.
    // ClockStop (private) freezes the second hand of that client only, then it carries on at the true time.
    public sealed class WallClock : MonoBehaviour
    {
        const float Radius = .18f;

        Transform hourHand, minuteHand, secondHand;
        AudioSource tick;
        int shownSecond = -1, frozenSecond;
        float frozenUntil;

        public bool Frozen => Time.time < frozenUntil;

        public static WallClock Build(Pose pose, Material lit)
        {
            var root = new GameObject("Wall Clock");
            root.transform.SetPositionAndRotation(pose.position, pose.rotation);
            var face = Paint(lit, new Color(.86f, .82f, .72f));
            var wood = Paint(lit, new Color(.24f, .15f, .09f));
            var ink = Paint(lit, new Color(.06f, .06f, .06f));
            var red = Paint(lit, new Color(.6f, .08f, .06f));

            // The anchor's forward points out of the wall: local +Z is towards the viewer.
            Disc(root.transform, Radius + .025f, .03f, .015f, wood);
            Disc(root.transform, Radius, .01f, .032f, face);
            for (int h = 0; h < 12; h++)
            {
                var mark = Box(root.transform, h % 3 == 0 ? new Vector3(.012f, .03f, .004f) : new Vector3(.006f, .018f, .004f), ink);
                float a = h * 30;
                mark.localRotation = Quaternion.Euler(0, 0, a);
                mark.localPosition = mark.localRotation * new Vector3(0, Radius - .025f, 0) + new Vector3(0, 0, .039f);
            }
            var clock = root.AddComponent<WallClock>();
            clock.hourHand = Hand(root.transform, .015f, .09f, .02f, .041f, ink);
            clock.minuteHand = Hand(root.transform, .009f, .14f, .02f, .045f, ink);
            clock.secondHand = Hand(root.transform, .004f, .155f, .04f, .049f, red);
            Box(root.transform, new Vector3(.018f, .018f, .006f), ink).localPosition = new Vector3(0, 0, .052f);

            clock.tick = root.AddComponent<AudioSource>();
            clock.tick.clip = TickClip();
            clock.tick.playOnAwake = false;
            clock.tick.spatialBlend = 1;
            clock.tick.rolloffMode = AudioRolloffMode.Logarithmic;
            clock.tick.minDistance = .4f;
            clock.tick.maxDistance = 8;
            clock.tick.dopplerLevel = 0;
            clock.tick.volume = .22f;
            return clock;
        }

        public void Freeze(float seconds)
        {
            frozenSecond = shownSecond < 0 ? DateTime.Now.Second : shownSecond;
            frozenUntil = Time.time + seconds;
        }

        void Update()
        {
            var now = DateTime.Now;
            bool frozen = Frozen;
            int s = frozen ? frozenSecond : now.Second;
            if (!frozen && s != shownSecond)
            {
                if (shownSecond >= 0 && tick) tick.Play();
                shownSecond = s;
            }
            // Clockwise as seen from the room: rotating about +Z takes 12 o'clock (+Y) towards 3 o'clock (-X).
            secondHand.localRotation = Quaternion.Euler(0, 0, s * 6);
            minuteHand.localRotation = Quaternion.Euler(0, 0, (now.Minute + now.Second / 60f) * 6);
            hourHand.localRotation = Quaternion.Euler(0, 0, (now.Hour % 12 + now.Minute / 60f) * 30);
        }

        static Material Paint(Material lit, Color color)
        {
            var m = new Material(lit) {name = "Clock " + color};
            m.SetColor("_BaseColor", color);
            return m;
        }

        static void Disc(Transform parent, float radius, float depth, float z, Material material)
        {
            var go = Primitive(PrimitiveType.Cylinder, parent, material);
            // The cylinder's axis is Y; turn it onto Z.
            go.transform.localRotation = Quaternion.Euler(90, 0, 0);
            go.transform.localScale = new Vector3(radius * 2, depth / 2, radius * 2);
            go.transform.localPosition = new Vector3(0, 0, z);
        }

        static Transform Box(Transform parent, Vector3 size, Material material)
        {
            var go = Primitive(PrimitiveType.Cube, parent, material);
            go.transform.localScale = size;
            return go.transform;
        }

        // Pivot at the dial centre; the blade points to 12 o'clock with a short tail behind the centre.
        static Transform Hand(Transform parent, float width, float length, float tail, float z, Material material)
        {
            var pivot = new GameObject("Hand").transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = new Vector3(0, 0, z);
            var blade = Box(pivot, new Vector3(width, length + tail, .003f), material);
            blade.localPosition = new Vector3(0, (length - tail) / 2, 0);
            return pivot;
        }

        static GameObject Primitive(PrimitiveType type, Transform parent, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        static AudioClip tickClip;

        static AudioClip TickClip()
        {
            if (tickClip) return tickClip;
            const int Rate = 32000;
            var b = new float[(int)(.04f * Rate)];
            var r = new System.Random(7);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                b[i] = .6f * (float)(r.NextDouble() * 2 - 1) * Mathf.Exp(-t / .0012f) + .5f * Mathf.Sin(2 * Mathf.PI * 3100 * t) * Mathf.Exp(-t / .004f);
            }
            tickClip = AudioClip.Create("Clock Tick", b.Length, 1, Rate, false);
            tickClip.SetData(b, 0);
            return tickClip;
        }
    }
}
