using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace Net
{
    public enum GrabState : byte {Free, Held, Flying}

    // Physical prop. Whoever simulates it owns it: the holder while held and while its throw is in the air,
    // the server once it settles. NetworkTransform (client-authoritative, Rigidbody configuration) makes
    // every non-simulating copy kinematic.
    [RequireComponent(typeof(Rigidbody))]
    public sealed class Grabbable : Interactable
    {
        public const float MaxMass = 35, ThrowLimit = 20, NudgeLimit = 15;
        const float SettleSpeed = .06f, SettleSpin = .12f, SettleHold = .4f, MaxFlight = 6, MaxSettleDrift = 3;

        public static readonly List<Grabbable> All = new();
        public static int NudgesSent, NudgesApplied, NudgesRejected;
        public static string LastNudgeRejection = "";

        public string label = "предмет";

        readonly SyncVar<GrabState> state = new();
        readonly SyncVar<PlayerNet> holder = new();

        public Rigidbody Body {get; private set;}
        public GrabState State => state.Value;
        public PlayerNet Holder => holder.Value;
        public bool Heavy => Body.mass > ThrowLimit;
        public bool Liftable => Body.mass <= MaxMass;
        // Owner side: let go but the server has not confirmed yet; stops Carrier from re-attaching.
        public bool ReleasedLocally {get; private set;}

        public override string Prompt => !Liftable ? "Слишком тяжело"
            : state.Value != GrabState.Free ? "Занято"
            : Heavy ? $"E — поднять {label} (тяжело)" : $"E — взять {label}";

        Collider[] colliders;
        CharacterController ignored;
        float flightStart, calmSince, nextNudge;
        bool settleSent;

        void Awake()
        {
            Body = GetComponent<Rigidbody>();
            colliders = GetComponentsInChildren<Collider>();
            state.OnChange += (_, next, asServer) => {if (!asServer && next == GrabState.Held) ReleasedLocally = false;};
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public override void OnStartServer()
        {
            base.OnStartServer();
            ServerManager.Objects.OnPreDestroyClientObjects += OwnerLeaving;
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            if (ServerManager) ServerManager.Objects.OnPreDestroyClientObjects -= OwnerLeaving;
        }

        public override bool CanUse(PlayerNet player) =>
            Liftable && state.Value == GrabState.Free && !All.Exists(g => g.holder.Value == player);

        protected override void Use(PlayerNet player)
        {
            GiveOwnership(player.Owner);
            holder.Value = player;
            state.Value = GrabState.Held;
        }

        // Owner: the holder let go; keep simulating the flight until it comes to rest.
        public void OwnerReleased()
        {
            if (!IsOwner) return;
            ReleasedLocally = true;
            flightStart = Time.time;
            calmSince = -1;
            settleSent = false;
            ReleaseRpc();
        }

        [ServerRpc]
        void ReleaseRpc()
        {
            if (state.Value != GrabState.Held) return;
            holder.Value = null;
            state.Value = GrabState.Flying;
        }

        [ServerRpc]
        void SettleRpc(Vector3 position, Quaternion rotation, Vector3 velocity, Vector3 spin)
        {
            if (state.Value != GrabState.Flying) return;
            bool valid = Finite(position) && Finite(velocity) && Finite(spin)
                && float.IsFinite(rotation.x + rotation.y + rotation.z + rotation.w)
                && Vector3.Distance(position, transform.position) < MaxSettleDrift;
            Free(valid ? position : transform.position, valid ? rotation : transform.rotation,
                valid ? Vector3.ClampMagnitude(velocity, 2) : Vector3.zero, valid ? spin : Vector3.zero);
        }

        void OwnerLeaving(NetworkConnection connection)
        {
            if (Owner == connection) Free(transform.position, transform.rotation, Vector3.zero, Vector3.zero);
        }

        // Server: take simulation back from the client.
        void Free(Vector3 position, Quaternion rotation, Vector3 velocity, Vector3 spin)
        {
            RemoveOwnership();
            holder.Value = null;
            state.Value = GrabState.Free;
            Body.isKinematic = false;
            Body.useGravity = true;
            Body.position = position;
            Body.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
            Body.linearVelocity = velocity;
            Body.angularVelocity = spin;
        }

        static bool Finite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);

        public override void OnOwnershipClient(NetworkConnection prevOwner)
        {
            base.OnOwnershipClient(prevOwner);
            if (IsOwner) return;
            Body.useGravity = true;
            IgnoreHolder(null);
        }

        public void IgnoreHolder(CharacterController body)
        {
            if (ignored)
                foreach (var c in colliders) Physics.IgnoreCollision(ignored, c, false);
            ignored = body;
            if (ignored)
                foreach (var c in colliders) Physics.IgnoreCollision(ignored, c, true);
        }

        void Update()
        {
            if (!IsOwner || state.Value != GrabState.Flying || settleSent) return;
            bool calm = Body.linearVelocity.magnitude < SettleSpeed && Body.angularVelocity.magnitude < SettleSpin;
            if (calm && calmSince < 0) calmSince = Time.time;
            if (!calm) calmSince = -1;
            if ((calm && Time.time - calmSince >= SettleHold) || Body.IsSleeping() || Time.time - flightStart > MaxFlight)
            {
                settleSent = true;
                IgnoreHolder(null);
                SettleRpc(Body.position, Body.rotation, Body.linearVelocity, Body.angularVelocity);
            }
        }

        // Owner of a walking body bumped this prop; the server applies the shove if it simulates the prop.
        public void RequestNudge(Vector3 push, Vector3 point)
        {
            if (IsOwner || state.Value != GrabState.Free || Body.mass > NudgeLimit || Time.time < nextNudge) return;
            nextNudge = Time.time + .15f;
            NudgesSent++;
            NudgeRpc(push, point);
        }

        [ServerRpc(RequireOwnership = false)]
        void NudgeRpc(Vector3 push, Vector3 point, NetworkConnection sender = null)
        {
            var player = sender != null && sender.FirstObject ? sender.FirstObject.GetComponent<PlayerNet>() : null;
            string reason = !player ? "no player" : state.Value != GrabState.Free ? "state " + state.Value
                : Body.isKinematic ? "kinematic on server" : !Finite(push) || !Finite(point) ? "not finite"
                : Vector3.Distance(point, player.transform.position) > 2.5f ? $"player {Vector3.Distance(point, player.transform.position):0.0} m away"
                : ReachFrom(point) > .5f ? $"contact {ReachFrom(point):0.00} m off the prop" : null;
            if (reason != null) {NudgesRejected++; LastNudgeRejection = name + ": " + reason; return;}
            NudgesApplied++;
            // Push at centre-of-mass height: a shin-height shove slides the prop instead of tipping it over the walker.
            point.y = Body.worldCenterOfMass.y;
            Body.AddForceAtPosition(Vector3.ClampMagnitude(push, 8) * (Body.mass * .5f), point, ForceMode.Impulse);
        }
    }
}
