using WrathCombo.API.Enum;

namespace WrathCombo.Services.IPC;

// The mode of an executed/pressed rotation takes precedence over passive icon
// refreshes. Refreshing the other button must not flip the overlay back and forth.
internal sealed class PositionalSelection
{
    private long modeUntil;
    private bool modeArea;
    private long observedAt;
    private bool observed;
    private ulong player;
    private uint job;
    private ulong target;

    internal void Reset() { modeUntil = 0; observed = false; }

    internal bool Observe(long now, ulong self, uint currentJob, ulong recipient, bool area, bool active, long holdMs)
    {
        if (player != self || job != currentJob) modeUntil = 0;
        bool sameContext = player == self && job == currentJob && target == recipient;
        if (!active && now < modeUntil && (!sameContext || area != modeArea)) return false;
        if (!active && now >= modeUntil && area) return false;
        if (!sameContext) modeUntil = 0;
        if (active) { modeArea = area; modeUntil = now + holdMs; }
        (player, job, target, observedAt, observed) = (self, currentJob, recipient, now, true);
        return true;
    }

    internal bool Fresh(long now, ulong self, uint currentJob, ulong recipient) => observed &&
        player == self && job == currentJob && target == recipient && now - observedAt is >= 0 and < 500;

    internal static PositionalDirection Direction(uint job, uint action) => (job, action) switch
    {
        (20, 66) => PositionalDirection.Rear, // Demolish
        (20, 56 or 36947) => PositionalDirection.Flank, // Snap Punch / Pouncing Coeurl
        (22, 88 or 25772 or 3556) => PositionalDirection.Rear, // Chaos/Chaotic Spring, Wheeling
        (22, 3554) => PositionalDirection.Flank, // Fang and Claw (Drakesbane has no positional)
        (30, 2255) => PositionalDirection.Rear, // Aeolian Edge
        (30, 3563) => PositionalDirection.Flank, // Armor Crush
        (34, 7481) => PositionalDirection.Rear, // Gekko
        (34, 7482) => PositionalDirection.Flank, // Kasha
        (39, 24383 or 36971) => PositionalDirection.Rear, // Gallows / Executioner's Gallows
        (39, 24382 or 36970) => PositionalDirection.Flank, // Gibbet / Executioner's Gibbet
        (41, 34612 or 34613 or 34622) => PositionalDirection.Rear, // Hind finishers / Swiftskin's Coil
        (41, 34610 or 34611 or 34621) => PositionalDirection.Flank, // Flank finishers / Hunter's Coil
        _ => PositionalDirection.None,
    };
}

// A repeated icon preview is evidence of freshness, not a new turn.
internal sealed class PositionalWindow
{
    private (ulong Player, uint Job, ulong Target, uint Action) key;
    private long deadline, lastPreview, consumedUntil;
    private uint consumed;
    private uint? sequence;

    internal void Reset()
    {
        key = default;
        deadline = lastPreview = consumedUntil = 0;
        consumed = 0;
        sequence = null;
    }

    internal bool Confirm(uint action, uint source, long now)
    {
        if (source != 0 && sequence == source) return false;
        sequence = source;
        consumed = action;
        consumedUntil = now + 500;
        key = default;
        deadline = 0;
        return true;
    }

    internal bool Select(long now, ulong self, uint job, ulong target, uint action, long window)
    {
        if (action == consumed && now < consumedUntil) return false;
        var next = (self, job, target, action);
        if (next != key || now - lastPreview >= 500)
        {
            key = next;
            deadline = now + window;
        }
        lastPreview = now;
        return now < deadline;
    }

    internal int Remaining(long now) => (int)System.Math.Clamp(deadline - now, 0, 500);
}
