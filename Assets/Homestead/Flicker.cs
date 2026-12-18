using UnityEngine;

namespace Homestead
{
    // Fire and lantern flicker: smooth noise on intensity, optional emissive renderer following it.
    public sealed class Flicker : MonoBehaviour
    {
        public float amount = .25f, speed = 7;
        public Renderer glow;
        Light lamp;
        float baseIntensity, seed;
        MaterialPropertyBlock block;
        Color baseEmission;

        void Awake()
        {
            lamp = GetComponent<Light>();
            baseIntensity = lamp ? lamp.intensity : 1;
            seed = Random.value * 100;
            if (glow)
            {
                block = new MaterialPropertyBlock();
                baseEmission = glow.sharedMaterial.GetColor("_EmissionColor");
            }
        }

        void Update()
        {
            float t = Time.time * speed + seed;
            float k = 1 + amount * (Mathf.PerlinNoise(t, seed) * 2 - 1) + amount * .4f * (Mathf.PerlinNoise(t * 2.7f, seed + 3) * 2 - 1);
            if (lamp) lamp.intensity = baseIntensity * k;
            if (glow)
            {
                block.SetColor("_EmissionColor", baseEmission * k);
                glow.SetPropertyBlock(block);
            }
        }
    }
}
