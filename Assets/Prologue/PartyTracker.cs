using System.Collections.Generic;
using System.Linq;
using Net;
using UnityEngine;

namespace Prologue
{
    // Server-side view of the group: activity, zones, isolation. Never depends on one particular player.
    public sealed class PartyTracker
    {
        const float SampleEvery = .5f, ActiveMove = .4f;

        readonly Dictionary<PlayerNet, Vector3> lastSample = new();
        readonly Dictionary<PlayerNet, float> lastScared = new();
        float nextSample, lastActivity;

        public IReadOnlyList<PlayerNet> Players => PlayerNet.All.Where(p => p && p.IsSpawned).ToList();

        public void Reset(float now)
        {
            lastSample.Clear();
            lastActivity = now;
        }

        public void MarkActive(float now) => lastActivity = now;
        public float IdleFor(float now) => now - lastActivity;

        public void Sample(float now)
        {
            if (now < nextSample) return;
            nextSample = now + SampleEvery;
            foreach (var p in Players)
            {
                Vector3 at = p.transform.position;
                if (lastSample.TryGetValue(p, out var before) && Vector3.Distance(before, at) > ActiveMove) lastActivity = now;
                lastSample[p] = at;
            }
            foreach (var gone in lastSample.Keys.Where(p => !p || !p.IsSpawned).ToList()) lastSample.Remove(gone);
        }

        public int CountIn(PrologueZone zone) => zone ? Players.Count(p => zone.Contains(p.transform.position)) : 0;

        public PlayerNet PickScareTarget(float now, float cooldown)
        {
            var players = Players;
            if (players.Count == 0) return null;
            var positions = players.Select(p => p.transform.position).ToList();
            var scared = players.Select(p => lastScared.TryGetValue(p, out var t) ? t : float.NegativeInfinity).ToList();
            var target = players[PickIsolated(positions, scared, now, cooldown)];
            lastScared[target] = now;
            return target;
        }

        // Pure: index of the most isolated player (largest distance to the nearest other one), skipping
        // anyone scared within cooldown unless everyone was; ties go to whoever was scared longest ago.
        public static int PickIsolated(IReadOnlyList<Vector3> positions, IReadOnlyList<float> lastScared, float now, float cooldown)
        {
            int count = positions.Count;
            bool anyFresh = false;
            for (int i = 0; i < count; i++) anyFresh |= now - lastScared[i] >= cooldown;
            int best = -1;
            float bestGap = -1, bestScared = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                if (anyFresh && now - lastScared[i] < cooldown) continue;
                float gap = float.PositiveInfinity;
                for (int j = 0; j < count; j++)
                    if (j != i) gap = Mathf.Min(gap, Vector3.Distance(positions[i], positions[j]));
                bool better = gap > bestGap + .01f || (Mathf.Abs(gap - bestGap) <= .01f && lastScared[i] < bestScared);
                if (best < 0 || better) {best = i; bestGap = gap; bestScared = lastScared[i];}
            }
            return best;
        }
    }
}
