using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WrathCombo.Engine.Selection;

internal readonly record struct CastWarning(ulong Caster, uint Action, ulong Target, long Started, long Ended, Vector3 Position);
internal readonly record struct AttributedDamage(float Damage, int SharedBy, uint EffectAction, int Observations);
internal sealed class CastDamageAttribution
{
    private sealed class Cast(CastWarning warning, long instance)
    {
        internal CastWarning Warning = warning;
        internal long Instance = instance;
    }
    private sealed class Pattern
    {
        internal int Count, SharedBy;
        internal long Instance, PreviousInstance, At;
        internal float Current, Peak;
        internal bool Helper;
    }
    private readonly Dictionary<ulong, Cast> active = new();
    private readonly List<Cast> recent = [];
    private readonly Dictionary<(ulong Caster, uint Warning, ulong Recipient, uint EffectType, uint Effect), Pattern> patterns = new();
    private readonly Dictionary<(ulong Caster, uint Warning), (long Latest, long Previous)> completed = new();
    private long instance;
    internal string LastReason { get; private set; } = "";
    internal int CandidateCount { get; private set; }
    internal void Reset() { active.Clear(); recent.Clear(); patterns.Clear(); completed.Clear(); }
    private void Complete(Cast cast)
    {
        var key = (cast.Warning.Caster, cast.Warning.Action);
        var history = completed.GetValueOrDefault(key);
        if (history.Latest >= cast.Instance) return;
        if (completed.Count >= 128 && !completed.ContainsKey(key)) completed.Clear();
        completed[key] = (cast.Instance, history.Latest);
    }
    internal void Frame(IReadOnlyList<CastWarning> warnings, long now)
    {
        warnings = warnings.Take(64).ToArray();
        foreach (var prior in active.Values.Where(c => !warnings.Any(w => w.Caster == c.Warning.Caster && w.Action == c.Warning.Action)).ToArray())
        {
            active.Remove(prior.Warning.Caster);
            // A vanished cast well before its expected completion was interrupted.
            if (now >= prior.Warning.Ended - 150) { recent.Add(prior); Complete(prior); }
        }
        foreach (var warning in warnings.Take(64))
        {
            if (active.TryGetValue(warning.Caster, out var old) && old.Warning.Action == warning.Action &&
                (Math.Abs(warning.Started - old.Warning.Started) <= 250 || warning.Ended - now <= 50 && now - old.Warning.Ended is >= 0 and <= 1200))
                old.Warning = warning with { Started = old.Warning.Started,
                    Ended = warning.Ended - now <= 50 ? old.Warning.Ended : warning.Ended };
            else
            {
                if (old != null && now >= old.Warning.Ended - 150) { recent.Add(old); Complete(old); }
                active[warning.Caster] = new(warning, ++instance);
            }
        }
        foreach (var cast in active.Values.Where(c => now >= c.Warning.Ended)) Complete(cast);
        recent.RemoveAll(c => now - c.Warning.Ended > 1200 || now < c.Warning.Started);
        if (recent.Count > 64) recent.RemoveRange(0, recent.Count - 64);
        foreach (var key in patterns.Where(p => now - p.Value.At is < 0 or > 120000).Select(p => p.Key).ToArray()) patterns.Remove(key);
    }
    internal CastWarning? Observe(ulong source, uint sourceType, bool helper, Vector3 position, uint effect,
        ulong recipient, float damage, int sharedBy, long now)
    {
        LastReason = "Not a cast damage action"; CandidateCount = 0;
        if (effect <= 8 || damage <= 0) return null; // Auto-attacks are not cast mappings.
        var candidates = active.Values.Concat(recent).Where(c => now - c.Warning.Ended is >= -100 and <= 1200 &&
            (c.Warning.Caster == source || helper && sourceType != 0 && Vector3.Distance(c.Warning.Position, position) <= 10))
            .DistinctBy(c => c.Instance).ToArray();
        // Exact source/action remains the native sample path. Never manufacture
        // a parent association when several plausible casts finished together.
        CandidateCount = candidates.Length;
        if (candidates.Any(c => c.Warning.Caster == source && c.Warning.Action == effect)) { LastReason = "Exact native caster/action sample"; return null; }
        if (candidates.Length != 1) { LastReason = candidates.Length == 0 ? "No eligible completed warning" : "Ambiguous completed warnings"; return null; }
        var cast = candidates[0];
        Complete(cast);
        var key = (cast.Warning.Caster, cast.Warning.Action, recipient, sourceType, effect);
        if (!patterns.TryGetValue(key, out var pattern))
        {
            if (patterns.Count >= 128) patterns.Remove(patterns.MinBy(p => p.Value.At).Key);
            patterns[key] = pattern = new() { Helper = cast.Warning.Caster != source };
        }
        if (pattern.Instance != cast.Instance)
        {
            if (pattern.Instance > cast.Instance) return null;
            pattern.PreviousInstance = pattern.Instance; pattern.Instance = cast.Instance; pattern.Count++; pattern.Current = 0;
        }
        pattern.Current += damage;
        if (pattern.Current >= pattern.Peak) { pattern.Peak = pattern.Current; pattern.SharedBy = sharedBy; }
        pattern.At = now;
        LastReason = Predict(cast.Warning.Caster, cast.Warning.Action, recipient, now).Count > 0
            ? "Repeated consecutive association validated" : "Waiting for a second consecutive association";
        return cast.Warning;
    }
    internal IReadOnlyList<AttributedDamage> Predict(ulong caster, uint warning, ulong recipient, long now) =>
        patterns.Where(p => p.Key.Caster == caster && p.Key.Warning == warning && p.Key.Recipient == recipient &&
            now - p.Value.At is >= 0 and <= 120000 && p.Value.Count >= 2 &&
            completed.TryGetValue((caster, warning), out var history) && p.Value.Instance == history.Latest && p.Value.PreviousInstance == history.Previous)
            .Select(p => new AttributedDamage(p.Value.Peak, p.Value.SharedBy, p.Key.Effect, p.Value.Count)).ToArray();
}
