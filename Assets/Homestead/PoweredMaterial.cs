using Net;
using UnityEngine;

namespace Homestead
{
    // Keeps a renderer's material in step with the house mains (window glow, bulbs) without being a PowerGrid entry.
    public sealed class PoweredMaterial : MonoBehaviour
    {
        public Material litMaterial, darkMaterial;
        Renderer target;

        void OnEnable()
        {
            target = GetComponent<Renderer>();
            PowerGrid.Changed += Apply;
            Apply();
        }

        void OnDisable() => PowerGrid.Changed -= Apply;

        void Apply()
        {
            if (target) target.sharedMaterial = PowerGrid.Powered ? litMaterial : darkMaterial;
        }
    }
}
