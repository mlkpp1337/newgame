using UnityEngine;

namespace Homestead
{
    // Aircraft warning light on the lookout tower.
    public sealed class Blink : MonoBehaviour
    {
        public float period = 1.6f, onFraction = .45f;
        public Renderer bulb;
        public Material litMaterial, darkMaterial;
        Light lamp;

        void Awake() => lamp = GetComponent<Light>();

        void Update()
        {
            bool on = Mathf.Repeat(Time.time, period) < period * onFraction;
            if (lamp) lamp.enabled = on;
            if (bulb) bulb.sharedMaterial = on ? litMaterial : darkMaterial;
        }
    }
}
