using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace Net
{
    // Hinged door or lid. The server owns the target angle, speed and lock; every copy (server and clients)
    // swings the leaf itself with a kinematic Rigidbody, so server physics props get pushed by it.
    // A leaf stops instead of passing through a player standing in its sweep.
    public sealed class NetDoor : Interactable
    {
        public const float NormalSpeed = 180, SlamSpeed = 720, PlayerMargin = .05f;
        public static readonly List<NetDoor> All = new();

        public string label = "дверь";
        [Tooltip("Pivot with a kinematic Rigidbody; the leaf collider is its child.")]
        public Rigidbody hinge;
        public BoxCollider leaf;
        public float openAngle = 100;
        [Tooltip("0 swings away from whoever opens it; +1 or -1 always opens to that angle sign.")]
        public int oneWay;
        public bool startLocked;
        [Tooltip("Off for yard gates: they stay shut when every house door bursts open.")]
        public bool burstable = true;
        [Tooltip("Optional light that is on while the leaf is open, e.g. inside a fridge.")]
        public Light openLight;

        readonly SyncVar<float> target = new();
        readonly SyncVar<float> speed = new(NormalSpeed);
        readonly SyncVar<bool> locked = new();

        public float Angle {get; private set;}
        public float TargetAngle => target.Value;
        public bool Locked => locked.Value;
        public bool IsOpen => Mathf.Abs(target.Value) > 1;
        public bool Blocked {get; private set;}

        public override string Prompt => locked.Value ? "Заперто" : IsOpen ? $"E — закрыть {label}" : $"E — открыть {label}";
        public override bool CanUse(PlayerNet player) => !locked.Value;

        Quaternion rest;
        Vector3 leafCenter, leafHalf;
        float leafSide;
        static readonly Collider[] overlap = new Collider[8];

        void Awake()
        {
            rest = hinge.transform.localRotation;
            leafCenter = hinge.transform.InverseTransformPoint(leaf.transform.TransformPoint(leaf.center));
            leafHalf = Vector3.Scale(leaf.size, leaf.transform.lossyScale) * .5f;
            leafSide = Mathf.Sign(leafCenter.x);
            if (openLight) openLight.enabled = false;
        }

        void OnEnable()
        {
            All.Add(this);
            PowerGrid.Changed += ApplyLight;
        }

        void OnDisable()
        {
            All.Remove(this);
            PowerGrid.Changed -= ApplyLight;
        }

        void ApplyLight()
        {
            if (openLight) openLight.enabled = Mathf.Abs(Angle) > 4 && PowerGrid.Powered;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            locked.Value = startLocked;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            if (!IsServerInitialized) Pose(target.Value, true);
        }

        protected override void Use(PlayerNet player)
        {
            if (IsOpen) ServerSetOpen(false);
            else ServerSetOpen(true, player.Eye);
        }

        // Server API for gameplay and the prologue director.
        public void ServerSetOpen(bool open, Vector3? awayFrom = null, float swingSpeed = NormalSpeed)
        {
            if (!IsServerInitialized) return;
            speed.Value = swingSpeed;
            target.Value = open ? SignFor(awayFrom) * openAngle : 0;
        }

        public void ServerSetLocked(bool value)
        {
            if (IsServerInitialized) locked.Value = value;
        }

        public static void ServerBurstOpenAll()
        {
            foreach (var door in All)
            {
                if (!door.IsServerInitialized || !door.burstable) continue;
                door.locked.Value = false;
                door.ServerSetOpen(true, null, SlamSpeed);
            }
        }

        // Gates (non-burstable doors) unlock; until the key and bolt cutters exist, the chase opens them.
        public static void ServerUnlockGates()
        {
            foreach (var door in All)
                if (door.IsServerInitialized && !door.burstable) door.locked.Value = false;
        }

        // Back to the scene's start: closed, original locks.
        public static void ServerResetAll()
        {
            foreach (var door in All)
            {
                if (!door.IsServerInitialized) continue;
                door.locked.Value = door.startLocked;
                door.ServerSetOpen(false);
            }
        }

        // Angle sign that swings the leaf tip away from a point (hinge space: leaf lies along ±X, rotation about Y).
        float SignFor(Vector3? awayFrom)
        {
            if (oneWay != 0) return Mathf.Sign(oneWay);
            if (awayFrom == null) return 1;
            var pivot = hinge.transform;
            Vector3 local = Quaternion.Inverse(rest) * (pivot.parent.InverseTransformPoint(awayFrom.Value) - pivot.localPosition);
            float side = local.z >= 0 ? 1 : -1;
            return side * leafSide;
        }

        Quaternion WorldRotation(float angle) => hinge.transform.parent.rotation * rest * Quaternion.Euler(0, angle, 0);

        // World box of the leaf at a given angle.
        public void LeafPose(float angle, out Vector3 center, out Vector3 halfExtents, out Quaternion rotation)
        {
            rotation = WorldRotation(angle);
            center = hinge.position + rotation * leafCenter;
            halfExtents = leafHalf;
        }

        public bool WouldHitPlayer(float angle) => HitsPlayer(angle);

        bool HitsPlayer(float angle)
        {
            LeafPose(angle, out var center, out var half, out var rotation);
            // Inflated past the CharacterController skin: a controller depenetrates from a leaf that merely
            // touches it, so an exact box would shove the player out of the doorway instead of stopping.
            int count = Physics.OverlapBoxNonAlloc(center, half + Vector3.one * PlayerMargin, overlap, rotation, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (overlap[i] is CharacterController) return true;
            return false;
        }

        void Pose(float angle, bool snap)
        {
            Angle = angle;
            var rotation = WorldRotation(angle);
            if (snap) {hinge.transform.rotation = rotation; hinge.rotation = rotation;}
            else hinge.MoveRotation(rotation);
            ApplyLight();
        }

        void FixedUpdate()
        {
            if (!IsSpawned) return;
            float goal = target.Value;
            if (Mathf.Approximately(Angle, goal)) {Blocked = false; return;}
            float next = Mathf.MoveTowards(Angle, goal, speed.Value * Time.fixedDeltaTime);
            Blocked = HitsPlayer(next);
            if (!Blocked) Pose(next, false);
        }
    }
}
