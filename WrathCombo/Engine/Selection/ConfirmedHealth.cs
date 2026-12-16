using System;
using System.Collections.Generic;
using System.Linq;

namespace WrathCombo.Engine.Selection;

// Server effects lead the displayed/native HP field. Keep a bounded journal and
// retire matching prefixes when the native value catches up, even without opcodes.
internal sealed class ConfirmedHealth
{
    private sealed class State(uint native, uint maximum)
    {
        internal uint Native = native, Base = native, Maximum = maximum;
        internal long AuthorityAt;
        internal readonly List<(uint Sequence, int Effect, long Delta, long At)> Pending = [];
    }
    private readonly Dictionary<ulong, State> actors = new();
    private readonly Dictionary<(uint Sequence, ulong Recipient, int Effect), long> seen = new();
    internal void Reset() { actors.Clear(); seen.Clear(); }
    private static uint Apply(uint hp, long delta, uint maximum) => (uint)Math.Clamp((long)hp + delta, 0, maximum);
    internal uint Read(ulong recipient, uint native, uint maximum, long now)
    {
        if (!actors.TryGetValue(recipient, out var state) || state.Maximum != maximum)
        {
            if (actors.Count >= 16) actors.Clear();
            actors[recipient] = state = new(native, maximum);
        }
        if (native != state.Native)
        {
            uint projected = state.Base;
            int matched = projected == native ? 0 : -1;
            for (int i = 0; i < state.Pending.Count; i++)
            {
                projected = Apply(projected, state.Pending[i].Delta, maximum);
                if (projected == native) matched = i + 1;
            }
            if (matched >= 0) state.Pending.RemoveRange(0, matched);
            else state.Pending.Clear(); // Unattributed HP movement: trust native, do not double count.
            state.Base = native; state.Native = native; state.AuthorityAt = 0;
        }
        if (state.Pending.Any(p => now - p.At is < 0 or >= 1500) ||
            state.AuthorityAt != 0 && now - state.AuthorityAt is < 0 or >= 1500)
        {
            state.Pending.Clear(); state.Base = native; state.AuthorityAt = 0;
        }
        uint result = state.Base;
        foreach (var effect in state.Pending) result = Apply(result, effect.Delta, maximum);
        return result;
    }
    internal bool Observe(uint sequence, int effect, ulong recipient, long delta, uint native, uint maximum, long now)
    {
        var key = (sequence, recipient, effect);
        if (recipient == 0 || delta == 0 || seen.ContainsKey(key)) return false;
        bool tracked = actors.TryGetValue(recipient, out var initial) && initial.Maximum == maximum;
        bool reflected = false;
        if (actors.TryGetValue(recipient, out var previous) && previous.Native != native)
        {
            uint prior = previous.Base;
            reflected = Apply(prior, delta, maximum) == native;
            foreach (var pending in previous.Pending)
            {
                prior = Apply(prior, pending.Delta, maximum);
                reflected |= Apply(prior, delta, maximum) == native;
            }
        }
        Read(recipient, native, maximum, now);
        if (seen.Count >= 2048) seen.Clear();
        seen[key] = now;
        var state = actors[recipient];
        if (tracked && !reflected)
        {
            if (state.Pending.Count >= 64) { state.Pending.Clear(); state.Base = native; }
            state.Pending.Add((sequence, effect, delta, now));
        }
        foreach (var old in seen.Where(p => now - p.Value is < 0 or >= 3000).Select(p => p.Key).ToArray()) seen.Remove(old);
        return true;
    }
    internal void Acknowledge(uint sequence, ulong recipient, uint health, uint native, uint maximum, long now)
    {
        Read(recipient, native, maximum, now);
        var state = actors[recipient];
        int index = state.Pending.FindLastIndex(p => p.Sequence == sequence);
        if (index < 0) return; // Already reconciled/expired; an old result must not rewind newer native HP.
        state.Pending.RemoveRange(0, index + 1);
        // EffectResult is authoritative even if the rendered HP has not caught up.
        state.Base = Math.Min(health, maximum); state.Native = native; state.AuthorityAt = now;
    }
    internal bool Set(uint sequence, int effect, ulong recipient, uint health, uint native, uint maximum, long now)
    {
        var key = (sequence, recipient, effect);
        if (seen.ContainsKey(key)) return false;
        Read(recipient, native, maximum, now);
        if (seen.Count >= 2048) seen.Clear();
        seen[key] = now;
        var state = actors[recipient];
        state.Pending.Clear(); state.Base = Math.Min(health, maximum); state.Native = native; state.AuthorityAt = now;
        return true;
    }
}
