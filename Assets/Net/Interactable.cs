using System;
using FishNet.Connection;
using FishNet.Object;
using UnityEngine;

namespace Net
{
    // Base for anything a player presses E on. Clients only ask; the server checks reach and decides.
    public abstract class Interactable : NetworkBehaviour
    {
        // Client focus range is Interactor.reach; the server allows slack for latency.
        public const float ServerReach = 3.4f;
        const float Cooldown = .2f;

        public static event Action<Interactable, PlayerNet, bool> ServerResolved;
        public static string LastRejection = "";

        public abstract string Prompt {get;}
        public virtual bool CanUse(PlayerNet player) => true;
        protected abstract void Use(PlayerNet player);

        float nextUse;

        public void RequestUse()
        {
            if (IsClientInitialized) ServerUse();
        }

        [ServerRpc(RequireOwnership = false)]
        void ServerUse(NetworkConnection sender = null)
        {
            var player = sender != null && sender.FirstObject ? sender.FirstObject.GetComponent<PlayerNet>() : null;
            float reach = player ? ReachFrom(player.Eye) : float.PositiveInfinity;
            string reason = !player ? "no player" : Time.time < nextUse ? "cooldown" : reach > ServerReach ? $"reach {reach:0.00} m from {player.transform.position}"
                : !CanUse(player) ? "not usable" : null;
            bool accepted = reason == null;
            if (!accepted) LastRejection = name + ": " + reason;
            if (accepted)
            {
                nextUse = Time.time + Cooldown;
                Use(player);
            }
            ServerResolved?.Invoke(this, player, accepted);
        }

        public float ReachFrom(Vector3 point)
        {
            float best = float.PositiveInfinity;
            foreach (var c in GetComponentsInChildren<Collider>())
                if (c.enabled) best = Mathf.Min(best, Vector3.Distance(point, c.ClosestPoint(point)));
            return float.IsPositiveInfinity(best) ? Vector3.Distance(point, transform.position) : best;
        }
    }
}
