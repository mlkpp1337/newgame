using System;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace Net
{
    // House mains. While off, every listed light, every switch lamp and appliance light stays dark.
    // The server owns the state; late joiners get it through the SyncVar.
    public sealed class PowerGrid : NetworkBehaviour
    {
        public static PowerGrid Instance {get; private set;}
        public static bool Powered => !Instance || Instance.powered.Value;
        // Every copy, after the state changed: lights re-evaluate themselves.
        public static event Action Changed;
        // Server only.
        public static event Action<bool> ServerChanged;

        public Light[] lights = Array.Empty<Light>();
        [Tooltip("Active only while powered, e.g. glowing bulbs of a string light.")]
        public GameObject[] poweredOnly = Array.Empty<GameObject>();
        [Tooltip("Active only while the power is out, e.g. the same bulbs unlit.")]
        public GameObject[] unpoweredOnly = Array.Empty<GameObject>();

        readonly SyncVar<bool> powered = new(true);

        void Awake()
        {
            Instance = this;
            powered.OnChange += (_, next, asServer) =>
            {
                if (asServer) ServerChanged?.Invoke(next);
                Apply();
            };
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            Apply();
        }

        public void ServerSet(bool on)
        {
            if (IsServerInitialized && powered.Value != on) powered.Value = on;
        }

        void Apply()
        {
            foreach (var l in lights)
                if (l) l.enabled = Powered;
            foreach (var g in poweredOnly)
                if (g) g.SetActive(Powered);
            foreach (var g in unpoweredOnly)
                if (g) g.SetActive(!Powered);
            Changed?.Invoke();
        }
    }
}
