namespace WrathCombo.Engine.Selection;

internal sealed record SelectionDecision(uint Action, uint PlannedGcd, ulong Recipient, uint Preparation, string Reason, long ObservedAt, long Generation, long PreventionEvent = 0, uint CompletionAction = 0,
    System.Numerics.Vector3? GroundPosition = null, ulong? EvaluatedEnemy = null, bool ManualDamage = false, bool EncounterHeal = false,
    PreventionPurpose Purpose = PreventionPurpose.All, long ExecuteAfter = 0, long FollowupAfter = 0,
    PreventionPurpose FollowupPurpose = PreventionPurpose.All)
{
    internal SelectionDecision PlaceGround(ulong recipient, System.Numerics.Vector3 position, long now, string reason) =>
        this with { Recipient = recipient, GroundPosition = position, ObservedAt = now, Reason = reason };
}

// Only submitted actions enter this list. An attempted press is local to the native hook.
internal sealed class PreparationSequence
{
    private readonly System.Collections.Generic.List<(SelectionDecision Decision, ushort Source)> pending = new(4);
    private SelectionDecision? accepted;
    internal SelectionDecision? Current(long now, long generation) =>
        accepted is { } d && d.Generation == generation && now - d.ObservedAt is >= 0 and < 10000 ? d : null;

    // Synchronous callers can retract their most recent proposal. The native
    // hook uses Submit directly after it knows the outcome.
    internal void Press(SelectionDecision decision) =>
        Submit(decision, decision.Action, decision.ObservedAt, decision.Generation, 0, true, false);
    internal void CancelPress()
    {
        if (pending.Count != 0) pending.RemoveAt(pending.Count - 1);
    }

    // A reservation is not a send. Keep the one native slot separate from
    // requests already on the wire, which may still receive effects.
    internal sealed record Reservation(uint Input, uint Slot, uint Action, long At, long Generation,
        SelectionDecision? Decision, bool? Area);
    internal Reservation? Queued { get; private set; }
    internal void ExpireQueue(long now, long generation)
    {
        if (Queued is { } q && (q.Generation != generation || now - q.At is < 0 or >= 3000))
            Queued = null;
    }
    internal bool HasPendingPrevention => Queued?.Decision?.PreventionEvent > 0 ||
        pending.Exists(p => p.Decision.PreventionEvent != 0);

    private static bool Tracks(SelectionDecision? d) =>
        d != null && (d.Preparation != 0 || d.CompletionAction != 0 || d.PreventionEvent != 0);

    internal Reservation? Replay(uint slot, uint action, long now, long generation,
        SelectionDecision? preview, bool? area)
    {
        if (Queued is not { } q || q.Slot != slot || q.Generation != generation ||
            now - q.At is < 0 or >= 3000) return null;
        // Unchanged preparation keeps the original patient, even if the UI
        // now suggests that same preparation for a different follow-up.
        if (q.Action == action) return q;

        // Only a fresh decision for this input after reservation can describe
        // a substitution. Never transfer the displaced action's recipient.
        bool fresh = preview != null && preview.Action == action && preview.Generation == generation &&
            preview.ObservedAt >= q.At && now - preview.ObservedAt is >= 0 and < 500;
        return q with { Action = action, Decision = fresh && (Tracks(preview) || q.Decision != null) ? preview : null,
            Area = area };
    }

    internal bool QueueSent(Reservation? replay, uint action, ushort source, long now, long generation)
    {
        if (action == 0) return false; // A rejected retry may leave the slot intact.
        var slot = Queued;
        Queued = null;
        if (slot == null || replay == null || replay.Slot != slot.Slot || replay.At != slot.At ||
            replay.Input != slot.Input || replay.Action != action || replay.Generation != generation ||
            now - replay.At is < 0 or >= 3000) return false;
        Submit(replay.Decision, action, now, generation, source, true, false);
        return true;
    }

    internal void Submit(SelectionDecision? decision, uint dispatched, long now, long generation, ushort source,
        bool sent, bool newlyQueued, uint input = 0, uint slot = 0, bool? area = null)
    {
        if (decision != null && (decision.Action != dispatched || decision.Generation != generation ||
            now - decision.ObservedAt is < 0 or >= 3000 || !Tracks(decision))) decision = null;
        if (newlyQueued)
        {
            Queued = new(input, slot, dispatched, now, generation, decision, area);
            return;
        }
        if (!sent || decision == null) return;
        if (pending.Count == 8) pending.RemoveAt(0);
        pending.Add((decision with { ObservedAt = now }, source));
    }

    internal SelectionDecision? Confirm(uint action, long now, long generation, bool consumesPreparation,
        bool recipientConfirmed = true, ushort source = 0, ulong self = 0, System.Collections.Generic.IReadOnlyCollection<ulong>? recipients = null)
    {
        int match = -1;
        for (int i = pending.Count - 1; i >= 0; i--)
        {
            var item = pending[i];
            if (item.Decision.Generation != generation || now - item.Decision.ObservedAt is < 0 or >= 3000)
            {
                pending.RemoveAt(i);
                if (match > i) match--;
                continue;
            }
            if (item.Decision.Action != action) continue;
            if (source != 0 && item.Source == source) { match = i; break; }
            if (item.Source == 0 || source == 0) match = i;
        }
        var proposal = match >= 0 ? pending[match].Decision : null;
        if (match >= 0) pending.RemoveAt(match);
        accepted = Current(now, generation);
        var expected = proposal ?? (accepted?.PlannedGcd == action ? accepted : null);
        if (!recipientConfirmed || expected is not null && expected.GroundPosition is null && expected.Preparation != action &&
            expected.Recipient != self && recipients != null && !System.Linq.Enumerable.Contains(recipients, expected.Recipient))
        {
            if (accepted?.PlannedGcd == action) accepted = null;
            return null;
        }
        if (proposal is { } p && action == p.Preparation)
            accepted = p with { ObservedAt = now, ExecuteAfter = p.FollowupAfter,
                Purpose = p.FollowupPurpose == PreventionPurpose.All ? p.Purpose : p.FollowupPurpose };
        else if (proposal is { Preparation: 0, CompletionAction: not 0 } step && action == step.PlannedGcd)
            accepted = Completion(step, now);
        else if (accepted is { } current && action == current.PlannedGcd)
            accepted = current.CompletionAction == 0 ? null : Completion(current, now);
        else if (consumesPreparation) accepted = null;
        return proposal;
    }

    internal void Interrupt(uint action)
    {
        if (Queued?.Action == action) Queued = null;
        for (int i = pending.Count - 1; i >= 0; --i)
            if (pending[i].Decision.Action == action) { pending.RemoveAt(i); break; }
    }

    private static SelectionDecision Completion(SelectionDecision decision, long now) => decision with
    { Action = decision.CompletionAction, PlannedGcd = decision.CompletionAction, Preparation = 0, CompletionAction = 0,
        ObservedAt = now, Reason = "Complete confirmed preparation on the retained recipient" };
    internal void CancelAccepted() => accepted = null;
    internal void Reset() { pending.Clear(); Queued = null; accepted = null; }
}
