using System.Collections.Generic;

namespace WrathCombo.Engine;

internal enum CombatRequest { Offense, Defense, Support, Mechanic }

// A queue reservation is not an execution. Only our own action effect grants follow-through.
internal sealed class PvPRequestState
{
    private (uint Job, ulong Character, uint Territory) context;
    private readonly record struct Pending(CombatRequest? Kind, uint Action, long At, ushort Source, bool Queued, bool? Area);
    private readonly List<Pending> pending = new(4);
    private readonly Dictionary<CombatRequest, (uint Start, long At)> accepted = new();
    internal void Reset() { context = default; pending.Clear(); accepted.Clear(); }
    internal bool Context(uint job, ulong character, bool ready, uint territory = 0)
    {
        bool changed = context != (job, character, territory) || !ready;
        if (changed) Reset();
        if (ready) context = (job, character, territory);
        return changed;
    }

    internal void Observe(CombatRequest kind, uint action, long now) =>
        Submit(kind, action, now, 0, true, false, null);

    internal void Submit(CombatRequest? kind, uint action, long now, ushort source, bool sent, bool queued, bool? area)
    {
        if (queued) pending.RemoveAll(static p => p.Queued);
        if (context.Job == 0 || !sent && !queued || kind == null && area == null ||
            action is 0 or >= 1_000_000) return;
        if (pending.Count == 8) pending.RemoveAt(0);
        pending.Add(new(kind, action, now, source, queued && !sent, area));
    }

    internal void QueueSent(uint action, ushort source, long now)
    {
        for (int i = pending.Count - 1; i >= 0; --i)
        {
            var p = pending[i];
            if (!p.Queued) continue;
            if (p.Action != action || now - p.At is < 0 or > 3000) pending.RemoveAt(i);
            else pending[i] = p with { Source = source, Queued = false, At = now };
            return;
        }
    }

    internal void Interrupt(uint action)
    {
        for (int i = 0; i < pending.Count; ++i)
            if (pending[i].Action == action && !pending[i].Queued) { pending.RemoveAt(i); return; }
    }

    internal bool? Confirm(uint action, long now, ushort source = 0)
    {
        int match = -1;
        for (int i = 0; i < pending.Count; ++i)
        {
            var p = pending[i];
            if (now - p.At is < 0 or > 3000) { pending.RemoveAt(i--); continue; }
            if (p.Queued || p.Action != action) continue;
            if (source != 0 && p.Source == source) { match = i; break; }
            if (match < 0 && (source == 0 || p.Source == 0)) match = i;
        }
        bool? area = null;
        if (match >= 0)
        {
            var p = pending[match];
            pending.RemoveAt(match);
            area = p.Area;
            if (action == 29507)
            {
                // Both controls send Three Mudra. Only the confirmed owner may
                // choose how to spend the same charge.
                Complete(CombatRequest.Defense);
                Complete(CombatRequest.Mechanic);
            }
            if (p.Kind is { } kind && action is not (29054 or 29056 or 29711))
                accepted[kind] = (action, now);
        }

        // The job's own gauge, status or transformed action handles the rest.
        // Only keep permission for the next initiation while it is actually needed.
        foreach (var kind in Kinds)
            if (accepted.TryGetValue(kind, out var entry) && Ends(context.Job, entry.Start, action))
                Complete(kind);
        return area;
    }

    private static readonly CombatRequest[] Kinds = System.Enum.GetValues<CombatRequest>();
    private static bool Ends(uint job, uint start, uint action) => job switch
    {
        30 => start == 29507 ? action is 29508 or 29512 or 29510 or 29506 or 29504 or 29514 :
            action is 41451 or 41452 or 29515,
        31 => start == 29414 ? action is 29405 or 29406 or 29407 or 29408 : action is 29409 or 29415,
        33 => action is 29253 or 29254,
        37 => action is 29102 or 29104,
        35 => action is 41488 or 41491,
        42 => action is 39209 or 39782,
        22 => action is 29493 or 29492 or 41450,
        34 => action is 29530 or 29531 or 41455 or 29537,
        39 => action is 29546 or 29554,
        21 => action is 29084 or 41433 or 29078,
        24 => action is 29226 or 29230,
        27 => action is 29668 or 41482,
        _ => false,
    };

    internal bool Active(CombatRequest kind, long now) =>
        accepted.TryGetValue(kind, out var entry) && now >= entry.At &&
        now - entry.At < (entry.Start switch { 29507 => 6000, 29414 => 10000, 39204 => 12000, _ => 8000 });
    internal uint Start(CombatRequest kind, long now) => Active(kind, now) ? accepted[kind].Start : 0;
    internal void Complete(CombatRequest kind) => accepted.Remove(kind);
}
