using FishNet.Object;
using UnityEngine;

namespace Net
{
    // Yard generator: brings the PowerGrid back. Its indicator blinks when the director hints at it.
    public sealed class NetGenerator : Interactable
    {
        public Light indicator;
        public Renderer lamp;
        public Material litMaterial, darkMaterial;

        float blinkUntil;

        public override string Prompt => PowerGrid.Powered ? "Генератор работает" : "E — завести генератор";
        public override bool CanUse(PlayerNet player) => !PowerGrid.Powered && PowerGrid.Instance;

        protected override void Use(PlayerNet player) => PowerGrid.Instance.ServerSet(true);

        public void ServerHint(float seconds)
        {
            if (IsServerInitialized) Blink(seconds);
        }

        [ObserversRpc]
        void Blink(float seconds) => blinkUntil = Time.time + Mathf.Clamp(seconds, 0, 30);

        void Update()
        {
            bool on = Time.time < blinkUntil ? Mathf.Repeat(Time.time, .5f) < .25f : PowerGrid.Powered;
            if (indicator) indicator.enabled = on;
            if (lamp) lamp.sharedMaterial = on ? litMaterial : darkMaterial;
        }
    }
}
