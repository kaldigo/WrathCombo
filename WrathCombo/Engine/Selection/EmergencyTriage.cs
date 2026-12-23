using System;
using System.Collections.Generic;

namespace WrathCombo.Engine.Selection;

// Current and pending health decide who needs help. Only sustained observed
// losses can project a patient through a configured emergency threshold.
internal sealed class EmergencyTriage
{
    private sealed class History
    {
        public readonly HealthTrend Trend = new();
        public long At;
        public float Last;
        public long PreviousLoss, LatestLoss;
    }

    private readonly Dictionary<ulong, History> party = new();
    internal void Reset() => party.Clear();

    internal void Observe(ulong id, float health, long now)
    {
        if (health <= 0 || health > 100 || !float.IsFinite(health)) { party.Remove(id); return; }
        if (!party.TryGetValue(id, out var h))
        {
            if (party.Count >= 16) party.Clear();
            party[id] = h = new();
        }
        if (now - h.At is < 0 or > 1500 || health > h.Last + 4)
        {
            h.Trend.Reset();
            h.PreviousLoss = h.LatestLoss = 0;
        }
        else if (health < h.Last)
            (h.PreviousLoss, h.LatestLoss) = (h.LatestLoss, now);
        h.Trend.Observe(health, now, force: true);
        h.Last = health;
        h.At = now;
    }

    internal static float Horizon(float gcd, float remaining, float cast, float animationLock) =>
        Math.Clamp(Math.Max(Math.Max(remaining, cast), animationLock) + (gcd > 0 ? gcd : 2.5f) + .6f, 1, 4);

    internal float Project(ulong id, float hp, float horizon, long now)
    {
        if (horizon > 0 && party.TryGetValue(id, out var h) &&
            h.PreviousLoss > 0 && now - h.PreviousLoss <= 3000 && now - h.LatestLoss <= 1250 &&
            hp <= h.Last + 4)
            return h.Trend.Project(hp, horizon, now);
        return hp;
    }

    internal TargetDecision Choose(TargetSelectionInput input, TargetDecision selected, long now,
        float horizon, Func<ulong, bool> buster)
    {
        if (!input.Policy.Automatic) return selected;
        int best = 0;
        float lowest = float.MaxValue;
        var result = selected;
        foreach (var candidate in input.Candidates)
        {
            bool chosen = candidate.Id == selected.Recipient;
            if (!candidate.Eligible || !chosen && !candidate.Party ||
                !float.IsFinite(candidate.Health) || candidate.Health <= 0) continue;
            if (System.Numerics.Vector3.Distance(input.Caster, candidate.Position) >
                input.Action.Range + input.CasterRadius + candidate.Radius) continue;
            float hp = candidate.Health * 100;
            float projected = Project(candidate.Id, hp, horizon, now);
            bool lethal = projected <= 0;
            bool urgent = projected <= 35 || hp < 80 && buster(candidate.Id);
            if (!urgent) continue;
            bool deliberate = chosen && selected.Source != TargetSource.Automatic;
            int rank = lethal ? (deliberate ? 4 : 3) : deliberate ? 2 : 1;
            if (rank < best || rank == best && projected >= lowest) continue;
            best = rank;
            lowest = projected;
            result = new TargetDecision(candidate.Id, [candidate.Id], deliberate ? selected.Source : TargetSource.Automatic,
                lethal ? "Projected lethal damage before next heal" : "Urgent party recovery")
                { EmergencyHealth = projected };
        }
        return result;
    }
}
