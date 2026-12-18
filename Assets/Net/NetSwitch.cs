using FishNet.Object.Synchronizing;
using UnityEngine;

namespace Net
{
    // Wall switch driving one lamp. State is a SyncVar, so late joiners see the current light.
    public sealed class NetSwitch : Interactable
    {
        public Light lamp;
        public Renderer bulb;
        public Material litMaterial, darkMaterial;

        readonly SyncVar<bool> on = new();
        public bool On => on.Value;
        public override string Prompt => on.Value ? "E — выключить свет" : "E — включить свет";

        void Awake()
        {
            on.OnChange += (_, next, _) => Apply(next);
            Apply(false);
        }

        void OnEnable() => PowerGrid.Changed += Reapply;
        void OnDisable() => PowerGrid.Changed -= Reapply;
        void Reapply() => Apply(on.Value);

        protected override void Use(PlayerNet player) => on.Value = !on.Value;

        void Apply(bool value)
        {
            value &= PowerGrid.Powered;
            if (lamp) lamp.enabled = value;
            if (bulb) bulb.sharedMaterial = value ? litMaterial : darkMaterial;
        }
    }
}
